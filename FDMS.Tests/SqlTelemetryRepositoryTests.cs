// FILE          : SqlTelemetryRepositoryTests.cs
// PROJECT       : SENG3020 - FDMS Term Project
// PROGRAMMER    : Ngoc Hai Nguyen
// FIRST VERSION : 2026-12-03
// DESCRIPTION   : Unit tests for SqlTelemetryRepository and TelemetryExporter. Database tests
//                 run against a LocalDB copy of the FDMS tables, so no Azure connection is needed.

using System.Data;
using FDMS.Common;
using FDMS.GroundTerminal.Core;
using FDMS.GroundTerminal.Data;
using Microsoft.Data.SqlClient;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FDMS.Tests
{
    // NAME    : SqlTelemetryRepositoryTests
    // PURPOSE : Checks saving good and bad packets (TC-16 to TC-19), search (TC-23) and export
    //           (TC-25). ClassInitialize creates the FDMS_Tests LocalDB database with the same
    //           tables as Azure; ClassCleanup drops it, so every run starts empty.
    [TestClass]
    public class SqlTelemetryRepositoryTests
    {
        private const string MASTER_CONNECTION_STRING =
            "Server=(localdb)\\MSSQLLocalDB;Integrated Security=true;Connect Timeout=30;";

        private const string TEST_CONNECTION_STRING =
            "Server=(localdb)\\MSSQLLocalDB;Database=FDMS_Tests;Integrated Security=true;Connect Timeout=30;";

        // A server name that never resolves, with a 1-second timeout so each attempt fails fast
        private const string UNREACHABLE_CONNECTION_STRING =
            "Server=tcp:nonexistent.fdms.invalid,1433;" +
            "Initial Catalog=FDMS;" +
            "User ID=bad;Password=bad;" +
            "Encrypt=True;TrustServerCertificate=True;" +
            "Connect Timeout=1;";

        private const string GFORCE_TABLE = "GForceParameters";
        private const string ATTITUDE_TABLE = "AttitudeParameters";
        private const int MAX_TAIL_NUMBER_LENGTH = 10;

        private const string EXPORT_HEADER_LINE =
            "TailNumber\tPacketSequence\tTelemetryTime\tAccelX\tAccelY\tAccelZ\t" +
            "Weight\tAltitude\tPitch\tBank\tStoredAt";

        // Packet text BuildPacketText makes from MakeRecord(), after the tail and sequence
        private const string REBUILT_RECORD_TEXT =
            "2026-12-03, 12:00:00, 0.100000, 0.200000, 0.300000, " +
            "100.000000, 1124.106079, 0.022695, 0.001006";

        private const string CREATE_DATABASE_SQL = """
            IF NOT EXISTS (SELECT name
                           FROM sys.databases
                           WHERE name = 'FDMS_Tests')
                CREATE DATABASE FDMS_Tests;
            """;

        private const string CREATE_TABLES_SQL = """
            IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Aircraft')
            CREATE TABLE dbo.Aircraft
            (
                TailNumber varchar(10) NOT NULL CONSTRAINT PK_Aircraft PRIMARY KEY,
                FirstSeen  datetime2   NOT NULL,
                LastSeen   datetime2   NOT NULL
            );

            IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'GForceParameters')
            CREATE TABLE dbo.GForceParameters
            (
                GForceId       int IDENTITY NOT NULL CONSTRAINT PK_GForceParameters PRIMARY KEY,
                TailNumber     varchar(10)  NOT NULL
                    CONSTRAINT FK_GForce_Aircraft REFERENCES dbo.Aircraft (TailNumber),
                PacketSequence bigint       NOT NULL,
                TelemetryTime  datetime2    NOT NULL,
                AccelX         float        NOT NULL,
                AccelY         float        NOT NULL,
                AccelZ         float        NOT NULL,
                Weight         float        NOT NULL,
                StoredAt       datetime2    NOT NULL,
                CONSTRAINT UQ_GForce UNIQUE (TailNumber, PacketSequence, StoredAt)
            );

            IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AttitudeParameters')
            CREATE TABLE dbo.AttitudeParameters
            (
                AttitudeId     int IDENTITY NOT NULL CONSTRAINT PK_AttitudeParameters PRIMARY KEY,
                TailNumber     varchar(10)  NOT NULL
                    CONSTRAINT FK_Attitude_Aircraft REFERENCES dbo.Aircraft (TailNumber),
                PacketSequence bigint       NOT NULL,
                TelemetryTime  datetime2    NOT NULL,
                Altitude       float        NOT NULL,
                Pitch          float        NOT NULL,
                Bank           float        NOT NULL,
                StoredAt       datetime2    NOT NULL,
                CONSTRAINT UQ_Attitude UNIQUE (TailNumber, PacketSequence, StoredAt)
            );

            IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ErrorPackets')
            CREATE TABLE dbo.ErrorPackets
            (
                ErrorId        int IDENTITY  NOT NULL CONSTRAINT PK_ErrorPackets PRIMARY KEY,
                RawPacket      nvarchar(max) NOT NULL,
                SourceEndpoint nvarchar(500) NOT NULL,
                Reason         nvarchar(max) NOT NULL,
                StoredAt       datetime2     NOT NULL
            );
            """;

        // Seeds an Attitude row that the rollback test's G-Force insert will collide with
        private const string SEED_ROLLBACK_SQL = """
            IF NOT EXISTS (SELECT 1
                           FROM dbo.Aircraft
                           WHERE TailNumber = 'TC2ROLL')
                INSERT INTO dbo.Aircraft
                    (TailNumber,
                     FirstSeen,
                     LastSeen)
                VALUES
                    ('TC2ROLL',
                     @StoredAt,
                     @StoredAt);

            IF NOT EXISTS (SELECT 1
                           FROM dbo.AttitudeParameters
                           WHERE TailNumber = 'TC2ROLL' AND
                                 PacketSequence = 1 AND
                                 StoredAt = @StoredAt)
                INSERT INTO dbo.AttitudeParameters
                    (TailNumber,
                     PacketSequence,
                     TelemetryTime,
                     Altitude,
                     Pitch,
                     Bank,
                     StoredAt)
                VALUES
                    ('TC2ROLL',
                     1,
                     @StoredAt,
                     0,
                     0,
                     0,
                     @StoredAt);
            """;

        private const string DROP_DATABASE_SQL = """
            IF EXISTS (SELECT name
                       FROM sys.databases
                       WHERE name = 'FDMS_Tests')
            BEGIN
                ALTER DATABASE FDMS_Tests SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE FDMS_Tests;
            END
            """;

        private const string COUNT_GFORCE_ROWS_SQL = """
            SELECT COUNT(*)
            FROM dbo.GForceParameters AS gfp
            WHERE gfp.TailNumber = @TailNumber AND
                  gfp.StoredAt BETWEEN @FromTime AND @ToTime;
            """;

        private const string COUNT_ATTITUDE_ROWS_SQL = """
            SELECT COUNT(*)
            FROM dbo.AttitudeParameters AS att
            WHERE att.TailNumber = @TailNumber AND
                  att.StoredAt BETWEEN @FromTime AND @ToTime;
            """;

        private const string SELECT_ERROR_PACKET_SQL = """
            SELECT err.RawPacket,
                   err.Reason
            FROM dbo.ErrorPackets AS err
            WHERE err.SourceEndpoint = @SourceEndpoint AND
                  err.StoredAt BETWEEN @FromTime AND @ToTime;
            """;

        private const string COUNT_ERROR_PACKETS_SQL = """
            SELECT COUNT(*)
            FROM dbo.ErrorPackets AS err
            WHERE err.RawPacket = @RawPacket AND
                  err.StoredAt BETWEEN @FromTime AND @ToTime;
            """;

        private const string SELECT_LATEST_STORED_AT_SQL = """
            SELECT TOP 1 gfp.StoredAt
            FROM dbo.GForceParameters AS gfp
            WHERE gfp.TailNumber = 'TC5TIME'
            ORDER BY gfp.StoredAt DESC;
            """;

        // Fixed StoredAt used only by the rollback test so it can pre-seed a conflicting row
        private static readonly DateTime ROLLBACK_STORED_AT = new DateTime(2026, 1, 1, 0, 0, 0);

        // METHOD      : ClassInitialize
        // DESCRIPTION : Creates the FDMS_Tests database, its tables and the rollback test's
        //               seed row before any test runs.
        // PARAMETERS  : TestContext context : MSTest context (not used)
        // RETURNS     : Task : completes when the database is ready
        [ClassInitialize]
        public static async Task ClassInitialize(TestContext context)
        {
            using (SqlConnection masterConnection = new SqlConnection(MASTER_CONNECTION_STRING))
            {
                await masterConnection.OpenAsync();

                using (SqlCommand command = new SqlCommand(CREATE_DATABASE_SQL, masterConnection))
                {
                    await command.ExecuteNonQueryAsync();
                }
            }

            using (SqlConnection connection = new SqlConnection(TEST_CONNECTION_STRING))
            {
                await connection.OpenAsync();

                using (SqlCommand command = new SqlCommand(CREATE_TABLES_SQL, connection))
                {
                    await command.ExecuteNonQueryAsync();
                }

                using (SqlCommand command = new SqlCommand(SEED_ROLLBACK_SQL, connection))
                {
                    command.Parameters.Add(
                        new SqlParameter("@StoredAt", SqlDbType.DateTime2) { Value = ROLLBACK_STORED_AT });

                    await command.ExecuteNonQueryAsync();
                }
            }
        }

        // METHOD      : ClassCleanup
        // DESCRIPTION : Drops the FDMS_Tests database after all tests finish.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the database is dropped
        [ClassCleanup]
        public static async Task ClassCleanup()
        {
            using (SqlConnection masterConnection = new SqlConnection(MASTER_CONNECTION_STRING))
            {
                await masterConnection.OpenAsync();

                using (SqlCommand command = new SqlCommand(DROP_DATABASE_SQL, masterConnection))
                {
                    await command.ExecuteNonQueryAsync();
                }
            }
        }

        // METHOD      : MakeRecord
        // DESCRIPTION : Builds the telemetry record most tests save (values from the project spec).
        // PARAMETERS  : none
        // RETURNS     : TelemetryRecord : a record for 2026-12-03 12:00:00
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

        // METHOD      : MakeRecordAt
        // DESCRIPTION : Builds a simple telemetry record with the given telemetry time.
        // PARAMETERS  : DateTime telemetryTime : date and time to put in the record
        // RETURNS     : TelemetryRecord : the record
        private static TelemetryRecord MakeRecordAt(DateTime telemetryTime)
        {
            return new TelemetryRecord(
                DateOnly.FromDateTime(telemetryTime),
                TimeOnly.FromDateTime(telemetryTime),
                1.0,
                2.0,
                3.0,
                100.0,
                500.0,
                1.0,
                2.0);
        }

        // METHOD      : CountRowsAsync
        // DESCRIPTION : Counts rows for one tail number saved in a StoredAt range. The table must
        //               be GFORCE_TABLE or ATTITUDE_TABLE, so no SQL is built from strings.
        // PARAMETERS  : string table        : GFORCE_TABLE or ATTITUDE_TABLE
        //               string tailNumber   : tail number to count
        //               DateTime fromTime   : earliest StoredAt to count
        //               DateTime toTime     : latest StoredAt to count
        // RETURNS     : Task<int> : the number of matching rows
        private static async Task<int> CountRowsAsync(
            string table,
            string tailNumber,
            DateTime fromTime,
            DateTime toTime)
        {
            string countSql = string.Empty;

            if (table == GFORCE_TABLE)
            {
                countSql = COUNT_GFORCE_ROWS_SQL;
            }
            else if (table == ATTITUDE_TABLE)
            {
                countSql = COUNT_ATTITUDE_ROWS_SQL;
            }
            else
            {
                throw new ArgumentException("Unknown table: " + table, nameof(table));
            }

            int rowCount = 0;

            using (SqlConnection connection = new SqlConnection(TEST_CONNECTION_STRING))
            {
                await connection.OpenAsync();

                using (SqlCommand command = new SqlCommand(countSql, connection))
                {
                    command.Parameters.Add(
                        new SqlParameter("@TailNumber", SqlDbType.VarChar, MAX_TAIL_NUMBER_LENGTH)
                        {
                            Value = tailNumber
                        });
                    command.Parameters.Add(
                        new SqlParameter("@FromTime", SqlDbType.DateTime2) { Value = fromTime });
                    command.Parameters.Add(
                        new SqlParameter("@ToTime", SqlDbType.DateTime2) { Value = toTime });

                    object? result = await command.ExecuteScalarAsync();

                    rowCount = Convert.ToInt32(result);
                }
            }

            return rowCount;
        }

        // METHOD      : Export_WritesHeaderAndRows
        // DESCRIPTION : TC-25. Checks Export writes the header line and one line per row.
        // PARAMETERS  : none
        // RETURNS     : void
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
                Assert.AreEqual(EXPORT_HEADER_LINE, lines[0]);
                Assert.IsTrue(lines[1].StartsWith("C-CHEW\t1\t2026-12-03 12:00:00\t"));
            }
            finally
            {
                File.Delete(filePath);
            }
        }

        // METHOD      : Export_EmptyList_WritesOnlyHeader
        // DESCRIPTION : TC-25. Checks Export writes only the header when there are no rows.
        // PARAMETERS  : none
        // RETURNS     : void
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
                Assert.AreEqual(EXPORT_HEADER_LINE, lines[0]);
            }
            finally
            {
                File.Delete(filePath);
            }
        }

        // METHOD      : SaveTelemetryAsync_SavesOneGForceRowAndOneAttitudeRow
        // DESCRIPTION : TC-16. Checks a good packet makes exactly one G-Force and one Attitude row.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SaveTelemetryAsync_SavesOneGForceRowAndOneAttitudeRow()
        {
            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);

            DateTime before = DateTime.Now.AddSeconds(-1);

            await repository.SaveTelemetryAsync("TC1SAVE", 1, MakeRecord());

            DateTime after = DateTime.Now.AddSeconds(1);

            int gforceCount = await CountRowsAsync(GFORCE_TABLE, "TC1SAVE", before, after);
            int attitudeCount = await CountRowsAsync(ATTITUDE_TABLE, "TC1SAVE", before, after);

            Assert.AreEqual(1, gforceCount);
            Assert.AreEqual(1, attitudeCount);
        }

        // METHOD      : SaveTelemetryAsync_SecondInsertFails_NothingSaved
        // DESCRIPTION : TC-17. Checks the transaction rolls back the G-Force insert when the
        //               Attitude insert fails, and that the permanent error is not retried.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SaveTelemetryAsync_SecondInsertFails_NothingSaved()
        {
            // ROLLBACK_STORED_AT collides with the Attitude row seeded in ClassInitialize
            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);
            repository.StoredAtOverride = ROLLBACK_STORED_AT;

            bool sqlExceptionThrown = false;
            bool databaseUnavailableThrown = false;

            try
            {
                await repository.SaveTelemetryAsync("TC2ROLL", 1, MakeRecord());
            }
            catch (SqlException)
            {
                sqlExceptionThrown = true;
            }
            catch (DatabaseUnavailableException)
            {
                databaseUnavailableThrown = true;
            }

            /* A constraint violation is permanent, so it must not be reported as "database
               unavailable" (that would make the processor retry it forever) */
            Assert.IsTrue(
                sqlExceptionThrown,
                "Expected the constraint violation SqlException to be thrown as-is.");
            Assert.IsFalse(
                databaseUnavailableThrown,
                "A constraint violation must not become DatabaseUnavailableException.");

            // The transaction must have rolled back: no G-Force row for this StoredAt
            int gforceCount = await CountRowsAsync(
                GFORCE_TABLE,
                "TC2ROLL",
                ROLLBACK_STORED_AT.AddSeconds(-1),
                ROLLBACK_STORED_AT.AddSeconds(1));

            Assert.AreEqual(0, gforceCount);
        }

        // METHOD      : SaveErrorPacketAsync_SavesBadPacketExactlyAsReceived
        // DESCRIPTION : TC-18. Checks a bad packet is saved with its raw text exactly as received.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SaveErrorPacketAsync_SavesBadPacketExactlyAsReceived()
        {
            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);

            string rawPacket = "TC3ERR;1;bad data;0";
            string sourceEndpoint = "127.0.0.1:5000";
            string reason = "Telemetry data could not be read";

            DateTime before = DateTime.Now.AddSeconds(-1);

            await repository.SaveErrorPacketAsync(rawPacket, sourceEndpoint, reason);

            DateTime after = DateTime.Now.AddSeconds(1);

            // Read back the saved error packet
            string? savedRawPacket = null;
            string? savedReason = null;

            using (SqlConnection connection = new SqlConnection(TEST_CONNECTION_STRING))
            {
                await connection.OpenAsync();

                using (SqlCommand command = new SqlCommand(SELECT_ERROR_PACKET_SQL, connection))
                {
                    command.Parameters.Add(
                        new SqlParameter("@SourceEndpoint", SqlDbType.NVarChar, 500) { Value = sourceEndpoint });
                    command.Parameters.Add(
                        new SqlParameter("@FromTime", SqlDbType.DateTime2) { Value = before });
                    command.Parameters.Add(
                        new SqlParameter("@ToTime", SqlDbType.DateTime2) { Value = after });

                    using (SqlDataReader reader = await command.ExecuteReaderAsync())
                    {
                        if (await reader.ReadAsync())
                        {
                            savedRawPacket = (string)reader["RawPacket"];
                            savedReason = (string)reader["Reason"];
                        }
                    }
                }
            }

            Assert.IsNotNull(savedRawPacket);
            Assert.AreEqual(rawPacket, savedRawPacket);
            Assert.AreEqual(reason, savedReason);
        }

        // METHOD      : SaveTelemetryAsync_TailNumberTooLong_GoesToErrorPackets
        // DESCRIPTION : Checks a tail number longer than 10 characters goes to ErrorPackets
        //               and never into the data tables.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SaveTelemetryAsync_TailNumberTooLong_GoesToErrorPackets()
        {
            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);

            string longTailNumber = "TOOLONGTAIL1"; // 12 characters
            string expectedPacketText = longTailNumber + ";1;" + REBUILT_RECORD_TEXT;

            DateTime before = DateTime.Now.AddSeconds(-1);

            await repository.SaveTelemetryAsync(longTailNumber, 1, MakeRecord());

            DateTime after = DateTime.Now.AddSeconds(1);

            // The tail column holds only 10 characters, so check for the first 10
            int gforceCount = await CountRowsAsync(
                GFORCE_TABLE,
                longTailNumber.Substring(0, MAX_TAIL_NUMBER_LENGTH),
                before,
                after);

            // One ErrorPackets row holding the packet text rebuilt from the parsed values
            int errorCount = 0;

            using (SqlConnection connection = new SqlConnection(TEST_CONNECTION_STRING))
            {
                await connection.OpenAsync();

                using (SqlCommand command = new SqlCommand(COUNT_ERROR_PACKETS_SQL, connection))
                {
                    command.Parameters.Add(
                        new SqlParameter("@RawPacket", SqlDbType.NVarChar, -1) { Value = expectedPacketText });
                    command.Parameters.Add(
                        new SqlParameter("@FromTime", SqlDbType.DateTime2) { Value = before });
                    command.Parameters.Add(
                        new SqlParameter("@ToTime", SqlDbType.DateTime2) { Value = after });

                    object? result = await command.ExecuteScalarAsync();

                    errorCount = Convert.ToInt32(result);
                }
            }

            Assert.AreEqual(0, gforceCount, "Long tail number must not appear in GForceParameters.");
            Assert.AreEqual(1, errorCount, "Long tail number must produce one ErrorPackets row.");
        }

        // METHOD      : SaveTelemetryAsync_StoredAtUsesLocalTime
        // DESCRIPTION : Checks StoredAt is local time (DateTime.Now), not UTC, because Azure
        //               runs on UTC.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SaveTelemetryAsync_StoredAtUsesLocalTime()
        {
            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);

            DateTime localBefore = DateTime.Now.AddSeconds(-2);

            await repository.SaveTelemetryAsync("TC5TIME", 1, MakeRecord());

            DateTime localAfter = DateTime.Now.AddSeconds(2);

            // Read back the StoredAt that was just saved
            DateTime? storedAt = null;

            using (SqlConnection connection = new SqlConnection(TEST_CONNECTION_STRING))
            {
                await connection.OpenAsync();

                using (SqlCommand command = new SqlCommand(SELECT_LATEST_STORED_AT_SQL, connection))
                {
                    object? result = await command.ExecuteScalarAsync();

                    if (result != null && result != DBNull.Value)
                    {
                        storedAt = (DateTime)result;
                    }
                }
            }

            Assert.IsNotNull(storedAt, "StoredAt should have been saved.");

            Assert.IsTrue(
                storedAt >= localBefore && storedAt <= localAfter,
                "StoredAt is outside the expected local time window.");

            // Outside UTC time zones, StoredAt must not match the UTC window
            if (TimeZoneInfo.Local.BaseUtcOffset != TimeSpan.Zero)
            {
                DateTime utcBefore = DateTime.UtcNow.AddSeconds(-2);
                DateTime utcAfter = DateTime.UtcNow.AddSeconds(2);

                Assert.IsFalse(
                    storedAt >= utcBefore && storedAt <= utcAfter,
                    "StoredAt matches UTC time — DateTime.UtcNow may have been used instead of DateTime.Now.");
            }
        }

        // METHOD      : SaveTelemetryAsync_RetryAfterLostCommit_DoesNotDuplicateRows
        // DESCRIPTION : TC-19. Checks a retried packet whose earlier save committed (but whose
        //               reply was lost) is not saved twice.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SaveTelemetryAsync_RetryAfterLostCommit_DoesNotDuplicateRows()
        {
            DateTime firstStoredAt = new DateTime(2026, 2, 2, 8, 30, 0);

            // Simulate the earlier attempt that committed before the connection dropped
            SqlTelemetryRepository earlierAttempt = new SqlTelemetryRepository(TEST_CONNECTION_STRING);
            earlierAttempt.StoredAtOverride = firstStoredAt;
            await earlierAttempt.SaveTelemetryAsync("TC8DUP", 1, MakeRecord());

            // The repository remembers the StoredAt from the save that ended in DatabaseUnavailableException
            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);
            repository.SetPendingStoredAt("TC8DUP", 1, firstStoredAt);

            // The processor retries the same packet: it must succeed without inserting a second copy
            await repository.SaveTelemetryAsync("TC8DUP", 1, MakeRecord());

            int gforceCount = await CountRowsAsync(
                GFORCE_TABLE,
                "TC8DUP",
                firstStoredAt.AddSeconds(-1),
                firstStoredAt.AddSeconds(1));
            int attitudeCount = await CountRowsAsync(
                ATTITUDE_TABLE,
                "TC8DUP",
                firstStoredAt.AddSeconds(-1),
                firstStoredAt.AddSeconds(1));
            int allGforceCount = await CountRowsAsync(
                GFORCE_TABLE,
                "TC8DUP",
                DateTime.MinValue.AddYears(1),
                DateTime.MaxValue.AddYears(-1));

            Assert.AreEqual(1, gforceCount);
            Assert.AreEqual(1, attitudeCount);
            Assert.AreEqual(1, allGforceCount, "The retry must not insert a second row with a new StoredAt.");
        }

        // METHOD      : SaveTelemetryAsync_AfterResumedSave_NextSaveUsesNewStoredAt
        // DESCRIPTION : Checks a remembered StoredAt is forgotten once the save succeeds, so a
        //               later replay of the same packet is stored as a new row.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SaveTelemetryAsync_AfterResumedSave_NextSaveUsesNewStoredAt()
        {
            DateTime firstStoredAt = new DateTime(2026, 3, 3, 9, 0, 0);

            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);
            repository.SetPendingStoredAt("TC9RPLY", 1, firstStoredAt);

            // Resumed save: nothing was committed earlier, so it inserts with the remembered StoredAt
            await repository.SaveTelemetryAsync("TC9RPLY", 1, MakeRecord());

            DateTime before = DateTime.Now.AddSeconds(-1);

            // Same packet sent again later (e.g. the flight replayed): stored as a new row
            await repository.SaveTelemetryAsync("TC9RPLY", 1, MakeRecord());

            DateTime after = DateTime.Now.AddSeconds(1);

            int firstCount = await CountRowsAsync(
                GFORCE_TABLE,
                "TC9RPLY",
                firstStoredAt.AddSeconds(-1),
                firstStoredAt.AddSeconds(1));
            int replayCount = await CountRowsAsync(GFORCE_TABLE, "TC9RPLY", before, after);

            Assert.AreEqual(1, firstCount);
            Assert.AreEqual(1, replayCount);
        }

        // METHOD      : BuildPacketText_UsesPacketLayout
        // DESCRIPTION : Checks rebuilt packet text uses the packet layout with invariant formatting.
        // PARAMETERS  : none
        // RETURNS     : void
        [TestMethod]
        public void BuildPacketText_UsesPacketLayout()
        {
            string packetText = SqlTelemetryRepository.BuildPacketText("C-CHEW", 42, MakeRecord());

            Assert.AreEqual("C-CHEW;42;" + REBUILT_RECORD_TEXT, packetText);
        }

        // METHOD      : SaveTelemetryAsync_ConnectionError_RetriesAndThrowsDatabaseUnavailableException
        // DESCRIPTION : TC-19. Checks a connection error is retried and then reported as
        //               DatabaseUnavailableException.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SaveTelemetryAsync_ConnectionError_RetriesAndThrowsDatabaseUnavailableException()
        {
            SqlTelemetryRepository repository = new SqlTelemetryRepository(UNREACHABLE_CONNECTION_STRING);

            bool isUnavailableThrown = false;

            try
            {
                await repository.SaveTelemetryAsync("TC6RETR", 1, MakeRecord());
            }
            catch (DatabaseUnavailableException)
            {
                isUnavailableThrown = true;
            }

            Assert.IsTrue(
                isUnavailableThrown,
                "SaveTelemetryAsync must throw DatabaseUnavailableException after 3 failed attempts.");
        }

        // METHOD      : SearchAsync_ReturnsRowsMatchingCriteria
        // DESCRIPTION : TC-23. Checks search returns only rows for the tail number inside the
        //               time range, with the G-Force and Attitude values joined.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SearchAsync_ReturnsRowsMatchingCriteria()
        {
            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);

            TelemetryRecord firstRecord = new TelemetryRecord(
                new DateOnly(2026, 11, 1),
                new TimeOnly(10, 0, 0),
                1.0,
                2.0,
                3.0,
                100.0,
                500.0,
                1.0,
                2.0);

            TelemetryRecord secondRecord = new TelemetryRecord(
                new DateOnly(2026, 11, 1),
                new TimeOnly(10, 0, 1),
                4.0,
                5.0,
                6.0,
                200.0,
                600.0,
                3.0,
                4.0);

            TelemetryRecord outsideRecord = new TelemetryRecord(
                new DateOnly(2026, 11, 2),
                new TimeOnly(10, 0, 0),
                9.0,
                9.0,
                9.0,
                999.0,
                999.0,
                9.0,
                9.0);

            await repository.SaveTelemetryAsync("TC7SRCH", 1, firstRecord);
            await repository.SaveTelemetryAsync("TC7SRCH", 2, secondRecord);
            await repository.SaveTelemetryAsync("TC7SRCH", 3, outsideRecord);

            SearchCriteria criteria = new SearchCriteria(
                "TC7SRCH",
                new DateTime(2026, 11, 1, 9, 59, 59),
                new DateTime(2026, 11, 1, 10, 0, 2),
                string.Empty);

            List<TelemetryRow> results = await repository.SearchAsync(criteria);

            Assert.AreEqual(2, results.Count, "Only the two rows inside the time range should be returned.");

            Assert.AreEqual((uint)1, results[0].PacketSequence);
            Assert.AreEqual(1.0, results[0].AccelX, 0.0001);
            Assert.AreEqual(500.0, results[0].Altitude, 0.001);

            Assert.AreEqual((uint)2, results[1].PacketSequence);
            Assert.AreEqual(4.0, results[1].AccelX, 0.0001);
            Assert.AreEqual(600.0, results[1].Altitude, 0.001);
        }

        // METHOD      : SearchAsync_SameSecondRows_ReturnedInSavedOrder
        // DESCRIPTION : TC-23. Checks rows from the same telemetry second come back in the order
        //               they were saved, even when they were inserted in a different order.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SearchAsync_SameSecondRows_ReturnedInSavedOrder()
        {
            const uint PACKET_COUNT = 5;
            const int STORED_AT_STEP_MILLISECONDS = 10;

            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);

            DateTime firstStoredAt = new DateTime(2026, 4, 4, 10, 0, 0);
            DateTime telemetryTime = new DateTime(2026, 11, 5, 9, 40, 57);
            TelemetryRecord record = MakeRecordAt(telemetryTime);

            // Insert in reverse, giving each packet the StoredAt it would have had in order
            for (uint sequence = PACKET_COUNT; sequence >= 1; sequence--)
            {
                repository.StoredAtOverride =
                    firstStoredAt.AddMilliseconds(sequence * STORED_AT_STEP_MILLISECONDS);
                await repository.SaveTelemetryAsync("TC10ORD", sequence, record);
            }

            SearchCriteria criteria = new SearchCriteria("TC10ORD", telemetryTime, telemetryTime, string.Empty);

            List<TelemetryRow> results = await repository.SearchAsync(criteria);

            Assert.AreEqual((int)PACKET_COUNT, results.Count);

            for (int index = 0; index < results.Count; index++)
            {
                Assert.AreEqual(
                    (uint)(index + 1),
                    results[index].PacketSequence,
                    "Rows from the same second are out of order.");
            }
        }

        // METHOD      : SearchAsync_MoreThan100Matches_ReturnsOldest100
        // DESCRIPTION : TC-23. Checks a search returns at most SEARCH_RESULT_LIMIT rows, and that
        //               they are the oldest ones.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SearchAsync_MoreThan100Matches_ReturnsOldest100()
        {
            const int EXTRA_ROWS = 5;

            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);

            DateTime firstTime = new DateTime(2026, 11, 6, 8, 0, 0);
            int rowsToSave = SqlTelemetryRepository.SEARCH_RESULT_LIMIT + EXTRA_ROWS;

            for (int index = 0; index < rowsToSave; index++)
            {
                TelemetryRecord record = MakeRecordAt(firstTime.AddSeconds(index));

                await repository.SaveTelemetryAsync("TC11LIM", (uint)(index + 1), record);
            }

            SearchCriteria criteria = new SearchCriteria(
                "TC11LIM",
                firstTime,
                firstTime.AddSeconds(rowsToSave),
                string.Empty);

            List<TelemetryRow> results = await repository.SearchAsync(criteria);

            Assert.AreEqual(
                SqlTelemetryRepository.SEARCH_RESULT_LIMIT,
                results.Count,
                "Search must return at most 100 rows.");
            Assert.AreEqual((uint)1, results[0].PacketSequence, "The oldest row must come first.");
            Assert.AreEqual(
                (uint)SqlTelemetryRepository.SEARCH_RESULT_LIMIT,
                results[SqlTelemetryRepository.SEARCH_RESULT_LIMIT - 1].PacketSequence,
                "The last row must be the 100th oldest.");
        }
    }
}
