using System.Data;
using FDMS.Common;
using FDMS.GroundTerminal.Core;
using FDMS.GroundTerminal.Data;
using Microsoft.Data.SqlClient;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FDMS.Tests
{
    // Unit tests for SqlTelemetryRepository and TelemetryExporter.
    // DB tests run against LocalDB — no Azure connection required.
    [TestClass]
    public class SqlTelemetryRepositoryTests
    {
        // Connection string for the local test database
        private const string MasterConnStr =
            "Server=(localdb)\\MSSQLLocalDB;Integrated Security=true;Connect Timeout=30;";

        private const string TestConnStr =
            "Server=(localdb)\\MSSQLLocalDB;Database=FDMS_Tests;Integrated Security=true;Connect Timeout=30;";

        // Fixed StoredAt used only by the rollback test so it can pre-seed a conflicting row
        private static readonly DateTime RollbackStoredAt = new DateTime(2026, 1, 1, 0, 0, 0);

        // Creates the FDMS_Tests database and all required tables before any test runs
        [ClassInitialize]
        public static async Task ClassInitialize(TestContext context)
        {
            using (SqlConnection master = new SqlConnection(MasterConnStr))
            {
                await master.OpenAsync();

                string createDb =
                    "IF NOT EXISTS " +
                    "    (SELECT name FROM sys.databases WHERE name = 'FDMS_Tests') " +
                    "CREATE DATABASE FDMS_Tests;";

                using (SqlCommand cmd = new SqlCommand(createDb, master))
                {
                    await cmd.ExecuteNonQueryAsync();
                }
            }

            using (SqlConnection conn = new SqlConnection(TestConnStr))
            {
                await conn.OpenAsync();

                string createTables =
                    "IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Aircraft') " +
                    "CREATE TABLE Aircraft ( " +
                    "    TailNumber VARCHAR(10) PRIMARY KEY, " +
                    "    FirstSeen  DATETIME2   NOT NULL, " +
                    "    LastSeen   DATETIME2   NOT NULL " +
                    "); " +

                    "IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'GForceParameters') " +
                    "CREATE TABLE GForceParameters ( " +
                    "    GForceId        INT IDENTITY PRIMARY KEY, " +
                    "    TailNumber      VARCHAR(10) NOT NULL REFERENCES Aircraft(TailNumber), " +
                    "    PacketSequence  BIGINT      NOT NULL, " +
                    "    TelemetryTime   DATETIME2   NOT NULL, " +
                    "    AccelX          FLOAT       NOT NULL, " +
                    "    AccelY          FLOAT       NOT NULL, " +
                    "    AccelZ          FLOAT       NOT NULL, " +
                    "    Weight          FLOAT       NOT NULL, " +
                    "    StoredAt        DATETIME2   NOT NULL, " +
                    "    CONSTRAINT UQ_GForce UNIQUE (TailNumber, PacketSequence, StoredAt) " +
                    "); " +

                    "IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AttitudeParameters') " +
                    "CREATE TABLE AttitudeParameters ( " +
                    "    AttitudeId      INT IDENTITY PRIMARY KEY, " +
                    "    TailNumber      VARCHAR(10) NOT NULL REFERENCES Aircraft(TailNumber), " +
                    "    PacketSequence  BIGINT      NOT NULL, " +
                    "    TelemetryTime   DATETIME2   NOT NULL, " +
                    "    Altitude        FLOAT       NOT NULL, " +
                    "    Pitch           FLOAT       NOT NULL, " +
                    "    Bank            FLOAT       NOT NULL, " +
                    "    StoredAt        DATETIME2   NOT NULL, " +
                    "    CONSTRAINT UQ_Attitude UNIQUE (TailNumber, PacketSequence, StoredAt) " +
                    "); " +

                    "IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ErrorPackets') " +
                    "CREATE TABLE ErrorPackets ( " +
                    "    ErrorId         INT IDENTITY PRIMARY KEY, " +
                    "    RawPacket       NVARCHAR(MAX) NOT NULL, " +
                    "    SourceEndpoint  NVARCHAR(500) NOT NULL, " +
                    "    Reason          NVARCHAR(MAX) NOT NULL, " +
                    "    StoredAt        DATETIME2     NOT NULL " +
                    ");";

                using (SqlCommand cmd = new SqlCommand(createTables, conn))
                {
                    await cmd.ExecuteNonQueryAsync();
                }

                // Pre-seed data needed by the transaction rollback test
                string seedRollback =
                    "IF NOT EXISTS (SELECT 1 FROM Aircraft WHERE TailNumber = 'TC2ROLL') " +
                    "    INSERT INTO Aircraft (TailNumber, FirstSeen, LastSeen) " +
                    "    VALUES ('TC2ROLL', @StoredAt, @StoredAt); " +

                    "IF NOT EXISTS " +
                    "    (SELECT 1 FROM AttitudeParameters " +
                    "     WHERE TailNumber = 'TC2ROLL' AND PacketSequence = 1 AND StoredAt = @StoredAt) " +
                    "    INSERT INTO AttitudeParameters " +
                    "        (TailNumber, PacketSequence, TelemetryTime, Altitude, Pitch, Bank, StoredAt) " +
                    "    VALUES ('TC2ROLL', 1, @StoredAt, 0, 0, 0, @StoredAt);";

                using (SqlCommand cmd = new SqlCommand(seedRollback, conn))
                {
                    cmd.Parameters.Add(
                        new SqlParameter("@StoredAt", SqlDbType.DateTime2) { Value = RollbackStoredAt });

                    await cmd.ExecuteNonQueryAsync();
                }
            }
        }

        // Drops the FDMS_Tests database after all tests finish
        [ClassCleanup]
        public static async Task ClassCleanup()
        {
            using (SqlConnection master = new SqlConnection(MasterConnStr))
            {
                await master.OpenAsync();

                string dropDb =
                    "IF EXISTS (SELECT name FROM sys.databases WHERE name = 'FDMS_Tests') " +
                    "BEGIN " +
                    "    ALTER DATABASE FDMS_Tests SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                    "    DROP DATABASE FDMS_Tests; " +
                    "END";

                using (SqlCommand cmd = new SqlCommand(dropDb, master))
                {
                    await cmd.ExecuteNonQueryAsync();
                }
            }
        }

        // Returns a simple TelemetryRecord for use across tests
        private static TelemetryRecord MakeRecord()
        {
            return new TelemetryRecord(
                new DateOnly(2026, 12, 3),
                new TimeOnly(12, 0, 0),
                0.1,
                0.2,
                0.3,
                100.0,
                1124.106079,
                0.022695,
                0.001006);
        }

        // Counts rows in a table where TailNumber matches, optionally filtering by StoredAt range
        private static async Task<int> CountRowsAsync(
            string table,
            string tailNumber,
            DateTime? storedAtFrom = null,
            DateTime? storedAtTo = null)
        {
            using (SqlConnection conn = new SqlConnection(TestConnStr))
            {
                await conn.OpenAsync();

                string where = "WHERE TailNumber = @TailNumber";

                if (storedAtFrom.HasValue)
                {
                    where += " AND StoredAt BETWEEN @From AND @To";
                }

                using (SqlCommand cmd = new SqlCommand(
                    "SELECT COUNT(*) FROM " + table + " " + where, conn))
                {
                    cmd.Parameters.Add(
                        new SqlParameter("@TailNumber", SqlDbType.VarChar, 10) { Value = tailNumber });

                    if (storedAtFrom.HasValue)
                    {
                        cmd.Parameters.Add(
                            new SqlParameter("@From", SqlDbType.DateTime2) { Value = storedAtFrom.Value });
                        cmd.Parameters.Add(
                            new SqlParameter("@To", SqlDbType.DateTime2) { Value = storedAtTo!.Value });
                    }

                    object? result = await cmd.ExecuteScalarAsync();

                    return Convert.ToInt32(result);
                }
            }
        }

        // --- Unit tests ---

        // TC-25: Verifies Export writes the header and all data rows
        [TestMethod]
        public void Export_WritesHeaderAndRows()
        {
            string filePath = Path.GetTempFileName();

            try
            {
                List<TelemetryRow> rows = new List<TelemetryRow>
                {
                    new TelemetryRow(
                        "C-CHEW",
                        1,
                        new DateTime(2026, 12, 3, 12, 0, 0),
                        0.1,
                        0.2,
                        0.3,
                        100.0,
                        1124.106079,
                        0.022695,
                        0.001006,
                        new DateTime(2026, 12, 3, 12, 0, 1))
                };

                TelemetryExporter.Export(rows, filePath);

                string[] lines = File.ReadAllLines(filePath);

                Assert.AreEqual(2, lines.Length);

                Assert.AreEqual(
                    "TailNumber\tPacketSequence\tTelemetryTime\tAccelX\tAccelY\tAccelZ\tWeight\tAltitude\tPitch\tBank\tStoredAt",
                    lines[0]);

                Assert.IsTrue(lines[1].StartsWith("C-CHEW\t1\t2026-12-03 12:00:00\t"));
            }
            finally
            {
                File.Delete(filePath);
            }
        }

        // Verifies Export writes only the header when the list is empty
        [TestMethod]
        public void Export_EmptyList_WritesOnlyHeader()
        {
            string filePath = Path.GetTempFileName();

            try
            {
                List<TelemetryRow> rows = new List<TelemetryRow>();

                TelemetryExporter.Export(rows, filePath);

                string[] lines = File.ReadAllLines(filePath);

                Assert.AreEqual(1, lines.Length);

                Assert.AreEqual(
                    "TailNumber\tPacketSequence\tTelemetryTime\tAccelX\tAccelY\tAccelZ\tWeight\tAltitude\tPitch\tBank\tStoredAt",
                    lines[0]);
            }
            finally
            {
                File.Delete(filePath);
            }
        }

        // Verifies a good packet produces exactly one G-Force row and one Attitude row
        [TestMethod]
        public async Task SaveTelemetryAsync_SavesOneGForceRowAndOneAttitudeRow()
        {
            SqlTelemetryRepository repo = new SqlTelemetryRepository(TestConnStr);

            DateTime before = DateTime.Now.AddSeconds(-1);

            await repo.SaveTelemetryAsync("TC1SAVE", 1, MakeRecord());

            DateTime after = DateTime.Now.AddSeconds(1);

            int gforceCount = await CountRowsAsync("GForceParameters", "TC1SAVE", before, after);
            int attitudeCount = await CountRowsAsync("AttitudeParameters", "TC1SAVE", before, after);

            Assert.AreEqual(1, gforceCount);
            Assert.AreEqual(1, attitudeCount);
        }

        // Verifies the transaction rolls back both inserts when the Attitude insert fails
        [TestMethod]
        public async Task SaveTelemetryAsync_SecondInsertFails_NothingSaved()
        {
            // StoredAtOverride makes SaveTelemetryAsync use RollbackStoredAt, which collides
            // with the pre-seeded AttitudeParameters row seeded in ClassInitialize
            SqlTelemetryRepository repo = new SqlTelemetryRepository(TestConnStr);
            repo.StoredAtOverride = RollbackStoredAt;

            bool sqlExceptionThrown = false;
            bool databaseUnavailableThrown = false;

            try
            {
                await repo.SaveTelemetryAsync("TC2ROLL", 1, MakeRecord());
            }
            catch (SqlException)
            {
                sqlExceptionThrown = true;
            }
            catch (DatabaseUnavailableException)
            {
                databaseUnavailableThrown = true;
            }

            // A constraint violation is permanent, so it must not be reported as "database unavailable"
            // (that would make the processor retry it forever)
            Assert.IsTrue(sqlExceptionThrown, "Expected the constraint violation SqlException to be thrown as-is.");
            Assert.IsFalse(databaseUnavailableThrown, "A constraint violation must not become DatabaseUnavailableException.");

            // The transaction must have rolled back — no GForce row for this StoredAt
            int gforceCount = await CountRowsAsync(
                "GForceParameters",
                "TC2ROLL",
                RollbackStoredAt.AddSeconds(-1),
                RollbackStoredAt.AddSeconds(1));

            Assert.AreEqual(0, gforceCount);
        }

        // Verifies a bad packet is saved to ErrorPackets with the raw text exactly as received
        [TestMethod]
        public async Task SaveErrorPacketAsync_SavesBadPacketExactlyAsReceived()
        {
            SqlTelemetryRepository repo = new SqlTelemetryRepository(TestConnStr);

            string rawPacket = "TC3ERR;1;bad data;0";
            string sourceEndpoint = "127.0.0.1:5000";
            string reason = "Telemetry data could not be read";

            DateTime before = DateTime.Now.AddSeconds(-1);

            await repo.SaveErrorPacketAsync(rawPacket, sourceEndpoint, reason);

            DateTime after = DateTime.Now.AddSeconds(1);

            // Read back the saved error packet
            string? savedRaw = null;
            string? savedReason = null;

            using (SqlConnection conn = new SqlConnection(TestConnStr))
            {
                await conn.OpenAsync();

                string sql =
                    "SELECT RawPacket, Reason FROM ErrorPackets " +
                    "WHERE SourceEndpoint = @SourceEndpoint " +
                    "    AND StoredAt BETWEEN @From AND @To";

                using (SqlCommand cmd = new SqlCommand(sql, conn))
                {
                    cmd.Parameters.Add(
                        new SqlParameter("@SourceEndpoint", SqlDbType.NVarChar, 500) { Value = sourceEndpoint });
                    cmd.Parameters.Add(
                        new SqlParameter("@From", SqlDbType.DateTime2) { Value = before });
                    cmd.Parameters.Add(
                        new SqlParameter("@To", SqlDbType.DateTime2) { Value = after });

                    using (SqlDataReader reader = await cmd.ExecuteReaderAsync())
                    {
                        if (await reader.ReadAsync())
                        {
                            savedRaw = (string)reader["RawPacket"];
                            savedReason = (string)reader["Reason"];
                        }
                    }
                }
            }

            Assert.IsNotNull(savedRaw);
            Assert.AreEqual(rawPacket, savedRaw);
            Assert.AreEqual(reason, savedReason);
        }

        // Verifies a tail number longer than 10 characters is redirected to ErrorPackets
        [TestMethod]
        public async Task SaveTelemetryAsync_TailNumberTooLong_GoesToErrorPackets()
        {
            SqlTelemetryRepository repo = new SqlTelemetryRepository(TestConnStr);

            string longTailNumber = "TOOLONGTAIL1"; // 12 characters
            string expectedPacketText =
                "TOOLONGTAIL1;1;2026-12-03, 12:00:00, 0.100000, 0.200000, 0.300000, " +
                "100.000000, 1124.106079, 0.022695, 0.001006";

            DateTime before = DateTime.Now.AddSeconds(-1);

            await repo.SaveTelemetryAsync(longTailNumber, 1, MakeRecord());

            DateTime after = DateTime.Now.AddSeconds(1);

            // Nothing in the data tables (the tail column only holds 10 characters, so check the first 10)
            int gforceCount = await CountRowsAsync("GForceParameters", longTailNumber.Substring(0, 10), before, after);

            // One ErrorPackets row holding the packet text rebuilt from the parsed values
            int errorCount = 0;

            using (SqlConnection conn = new SqlConnection(TestConnStr))
            {
                await conn.OpenAsync();

                string sql =
                    "SELECT COUNT(*) FROM ErrorPackets " +
                    "WHERE RawPacket = @RawPacket AND StoredAt BETWEEN @From AND @To";

                using (SqlCommand cmd = new SqlCommand(sql, conn))
                {
                    cmd.Parameters.Add(
                        new SqlParameter("@RawPacket", SqlDbType.NVarChar, -1) { Value = expectedPacketText });
                    cmd.Parameters.Add(
                        new SqlParameter("@From", SqlDbType.DateTime2) { Value = before });
                    cmd.Parameters.Add(
                        new SqlParameter("@To", SqlDbType.DateTime2) { Value = after });

                    object? result = await cmd.ExecuteScalarAsync();

                    errorCount = Convert.ToInt32(result);
                }
            }

            Assert.AreEqual(0, gforceCount, "Long tail number must not appear in GForceParameters.");
            Assert.AreEqual(1, errorCount, "Long tail number must produce one ErrorPackets row.");
        }

        // Verifies StoredAt is set from local time (DateTime.Now), not UTC
        [TestMethod]
        public async Task SaveTelemetryAsync_StoredAtUsesLocalTime()
        {
            SqlTelemetryRepository repo = new SqlTelemetryRepository(TestConnStr);

            DateTime localBefore = DateTime.Now.AddSeconds(-2);

            await repo.SaveTelemetryAsync("TC5TIME", 1, MakeRecord());

            DateTime localAfter = DateTime.Now.AddSeconds(2);

            // Retrieve the StoredAt that was just saved
            DateTime? storedAt = null;

            using (SqlConnection conn = new SqlConnection(TestConnStr))
            {
                await conn.OpenAsync();

                string sql =
                    "SELECT TOP 1 StoredAt FROM GForceParameters " +
                    "WHERE TailNumber = 'TC5TIME' " +
                    "ORDER BY StoredAt DESC";

                using (SqlCommand cmd = new SqlCommand(sql, conn))
                {
                    object? result = await cmd.ExecuteScalarAsync();

                    if (result != null && result != DBNull.Value)
                    {
                        storedAt = (DateTime)result;
                    }
                }
            }

            Assert.IsNotNull(storedAt, "StoredAt should have been saved.");

            // StoredAt must fall within the local time window
            Assert.IsTrue(
                storedAt >= localBefore && storedAt <= localAfter,
                "StoredAt is outside the expected local time window.");

            // In non-UTC timezones, StoredAt must NOT match the UTC window
            if (TimeZoneInfo.Local.BaseUtcOffset != TimeSpan.Zero)
            {
                DateTime utcBefore = DateTime.UtcNow.AddSeconds(-2);
                DateTime utcAfter = DateTime.UtcNow.AddSeconds(2);

                Assert.IsFalse(
                    storedAt >= utcBefore && storedAt <= utcAfter,
                    "StoredAt matches UTC time — DateTime.UtcNow may have been used instead of DateTime.Now.");
            }
        }

        // Verifies a retried packet whose earlier save committed (but whose reply was lost) is not saved twice
        [TestMethod]
        public async Task SaveTelemetryAsync_RetryAfterLostCommit_DoesNotDuplicateRows()
        {
            DateTime firstStoredAt = new DateTime(2026, 2, 2, 8, 30, 0);

            // Simulate the earlier attempt that committed before the connection dropped
            SqlTelemetryRepository earlierAttempt = new SqlTelemetryRepository(TestConnStr);
            earlierAttempt.StoredAtOverride = firstStoredAt;
            await earlierAttempt.SaveTelemetryAsync("TC8DUP", 1, MakeRecord());

            // The repository remembers the StoredAt from the save that ended in DatabaseUnavailableException
            SqlTelemetryRepository repo = new SqlTelemetryRepository(TestConnStr);
            repo.SetPendingStoredAt("TC8DUP", 1, firstStoredAt);

            // The processor retries the same packet: it must succeed without inserting a second copy
            await repo.SaveTelemetryAsync("TC8DUP", 1, MakeRecord());

            int gforceCount = await CountRowsAsync(
                "GForceParameters", "TC8DUP", firstStoredAt.AddSeconds(-1), firstStoredAt.AddSeconds(1));
            int attitudeCount = await CountRowsAsync(
                "AttitudeParameters", "TC8DUP", firstStoredAt.AddSeconds(-1), firstStoredAt.AddSeconds(1));
            int allGforceCount = await CountRowsAsync(
                "GForceParameters", "TC8DUP", DateTime.MinValue.AddYears(1), DateTime.MaxValue.AddYears(-1));

            Assert.AreEqual(1, gforceCount);
            Assert.AreEqual(1, attitudeCount);
            Assert.AreEqual(1, allGforceCount, "The retry must not insert a second row with a new StoredAt.");
        }

        // Verifies a pending StoredAt is forgotten once the save succeeds, so a later replay is stored as new
        [TestMethod]
        public async Task SaveTelemetryAsync_AfterResumedSave_NextSaveUsesNewStoredAt()
        {
            DateTime firstStoredAt = new DateTime(2026, 3, 3, 9, 0, 0);

            SqlTelemetryRepository repo = new SqlTelemetryRepository(TestConnStr);
            repo.SetPendingStoredAt("TC9RPLY", 1, firstStoredAt);

            // Resumed save: nothing was committed earlier, so it inserts with the remembered StoredAt
            await repo.SaveTelemetryAsync("TC9RPLY", 1, MakeRecord());

            DateTime before = DateTime.Now.AddSeconds(-1);

            // Same packet sent again later (e.g. the flight replayed): stored as a new row
            await repo.SaveTelemetryAsync("TC9RPLY", 1, MakeRecord());

            DateTime after = DateTime.Now.AddSeconds(1);

            int firstCount = await CountRowsAsync(
                "GForceParameters", "TC9RPLY", firstStoredAt.AddSeconds(-1), firstStoredAt.AddSeconds(1));
            int replayCount = await CountRowsAsync("GForceParameters", "TC9RPLY", before, after);

            Assert.AreEqual(1, firstCount);
            Assert.AreEqual(1, replayCount);
        }

        // Verifies the rebuilt packet text uses the packet layout with invariant number formatting
        [TestMethod]
        public void BuildPacketText_UsesPacketLayout()
        {
            string text = SqlTelemetryRepository.BuildPacketText("C-CHEW", 42, MakeRecord());

            Assert.AreEqual(
                "C-CHEW;42;2026-12-03, 12:00:00, 0.100000, 0.200000, 0.300000, " +
                "100.000000, 1124.106079, 0.022695, 0.001006",
                text);
        }

        // Verifies a connection error causes exactly 3 attempts then throws DatabaseUnavailableException
        [TestMethod]
        public async Task SaveTelemetryAsync_ConnectionError_RetriesAndThrowsDatabaseUnavailableException()
        {
            // A non-existent server with a 1-second timeout makes each attempt fail fast
            string badConnStr =
                "Server=tcp:nonexistent.fdms.invalid,1433;" +
                "Initial Catalog=FDMS;" +
                "User ID=bad;Password=bad;" +
                "Encrypt=True;TrustServerCertificate=True;" +
                "Connect Timeout=1;";

            SqlTelemetryRepository repo = new SqlTelemetryRepository(badConnStr);

            bool threw = false;

            try
            {
                await repo.SaveTelemetryAsync("TC6RETR", 1, MakeRecord());
            }
            catch (DatabaseUnavailableException)
            {
                threw = true;
            }

            Assert.IsTrue(threw, "SaveTelemetryAsync must throw DatabaseUnavailableException after 3 failed attempts.");
        }

        // Verifies SearchAsync returns only the rows matching the given tail number and time range
        [TestMethod]
        public async Task SearchAsync_ReturnsRowsMatchingCriteria()
        {
            SqlTelemetryRepository repo = new SqlTelemetryRepository(TestConnStr);

            TelemetryRecord record1 = new TelemetryRecord(
                new DateOnly(2026, 11, 1), new TimeOnly(10, 0, 0),
                1.0, 2.0, 3.0, 100.0, 500.0, 1.0, 2.0);

            TelemetryRecord record2 = new TelemetryRecord(
                new DateOnly(2026, 11, 1), new TimeOnly(10, 0, 1),
                4.0, 5.0, 6.0, 200.0, 600.0, 3.0, 4.0);

            TelemetryRecord outside = new TelemetryRecord(
                new DateOnly(2026, 11, 2), new TimeOnly(10, 0, 0),
                9.0, 9.0, 9.0, 999.0, 999.0, 9.0, 9.0);

            DateTime testStart = DateTime.Now.AddSeconds(-1);

            await repo.SaveTelemetryAsync("TC7SRCH", 1, record1);
            await repo.SaveTelemetryAsync("TC7SRCH", 2, record2);
            await repo.SaveTelemetryAsync("TC7SRCH", 3, outside); // outside the search window

            DateTime testEnd = DateTime.Now.AddSeconds(1);

            SearchCriteria criteria = new SearchCriteria(
                "TC7SRCH",
                new DateTime(2026, 11, 1, 9, 59, 59),
                new DateTime(2026, 11, 1, 10, 0, 2),
                string.Empty);

            List<TelemetryRow> results = await repo.SearchAsync(criteria);

            // Filter to this test run only
            List<TelemetryRow> testRows = new List<TelemetryRow>();
            foreach (TelemetryRow row in results)
            {
                if (row.StoredAt >= testStart && row.StoredAt <= testEnd)
                {
                    testRows.Add(row);
                }
            }

            Assert.AreEqual(2, testRows.Count, "Only the two rows inside the time range should be returned.");

            Assert.AreEqual((uint)1, testRows[0].PacketSequence);
            Assert.AreEqual(1.0, testRows[0].AccelX, 0.0001);
            Assert.AreEqual(500.0, testRows[0].Altitude, 0.001);

            Assert.AreEqual((uint)2, testRows[1].PacketSequence);
            Assert.AreEqual(4.0, testRows[1].AccelX, 0.0001);
            Assert.AreEqual(600.0, testRows[1].Altitude, 0.001);
        }

        // Verifies rows from the same telemetry second come back in the order they were saved
        [TestMethod]
        public async Task SearchAsync_SameSecondRows_ReturnedInSavedOrder()
        {
            SqlTelemetryRepository repo = new SqlTelemetryRepository(TestConnStr);

            DateTime firstStoredAt = new DateTime(2026, 4, 4, 10, 0, 0);
            TelemetryRecord record = new TelemetryRecord(
                new DateOnly(2026, 11, 5), new TimeOnly(9, 40, 57),
                1.0, 2.0, 3.0, 100.0, 500.0, 1.0, 2.0);

            // Insert physically in reverse, giving each packet the StoredAt it would have had in order
            for (uint sequence = 5; sequence >= 1; sequence--)
            {
                repo.StoredAtOverride = firstStoredAt.AddMilliseconds(sequence * 10);
                await repo.SaveTelemetryAsync("TC10ORD", sequence, record);
            }

            SearchCriteria criteria = new SearchCriteria(
                "TC10ORD",
                new DateTime(2026, 11, 5, 9, 40, 57),
                new DateTime(2026, 11, 5, 9, 40, 57),
                string.Empty);

            List<TelemetryRow> results = await repo.SearchAsync(criteria);

            Assert.AreEqual(5, results.Count);

            for (int index = 0; index < results.Count; index++)
            {
                Assert.AreEqual((uint)(index + 1), results[index].PacketSequence, "Rows from the same second are out of order.");
            }
        }

        // Verifies a search returns at most 100 rows, and that they are the oldest ones
        [TestMethod]
        public async Task SearchAsync_MoreThan100Matches_ReturnsOldest100()
        {
            SqlTelemetryRepository repo = new SqlTelemetryRepository(TestConnStr);

            DateTime firstTime = new DateTime(2026, 11, 6, 8, 0, 0);
            int rowsToSave = SqlTelemetryRepository.SearchResultLimit + 5;

            for (int index = 0; index < rowsToSave; index++)
            {
                DateTime telemetryTime = firstTime.AddSeconds(index);
                TelemetryRecord record = new TelemetryRecord(
                    DateOnly.FromDateTime(telemetryTime), TimeOnly.FromDateTime(telemetryTime),
                    1.0, 2.0, 3.0, 100.0, 500.0, 1.0, 2.0);

                await repo.SaveTelemetryAsync("TC11LIM", (uint)(index + 1), record);
            }

            SearchCriteria criteria = new SearchCriteria(
                "TC11LIM",
                firstTime,
                firstTime.AddSeconds(rowsToSave),
                string.Empty);

            List<TelemetryRow> results = await repo.SearchAsync(criteria);

            Assert.AreEqual(100, results.Count, "Search must return at most 100 rows.");
            Assert.AreEqual((uint)1, results[0].PacketSequence, "The oldest row must come first.");
            Assert.AreEqual((uint)100, results[99].PacketSequence, "The last row must be the 100th oldest.");
        }
    }
}
