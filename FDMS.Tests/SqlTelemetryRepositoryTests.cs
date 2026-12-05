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

        // A server name that never resolves. The repository forces its own connect timeout, so
        // the short timeout has to be passed to the constructor instead of set in the string
        private const string UNREACHABLE_CONNECTION_STRING =
            "Server=tcp:nonexistent.fdms.invalid,1433;" +
            "Initial Catalog=FDMS;" +
            "User ID=bad;Password=bad;" +
            "Encrypt=True;TrustServerCertificate=True;";

        // One second per attempt, so three failed attempts finish quickly
        private const int UNREACHABLE_CONNECT_TIMEOUT_SECONDS = 1;

        private const string GFORCE_TABLE = "GForceParameters";
        private const string ATTITUDE_TABLE = "AttitudeParameters";
        private const int MAX_TAIL_NUMBER_LENGTH = 10;

        // Packet text BuildPacketText makes from MakeRecord(), after the tail and sequence.
        // The exporter writes the same nine values in the same layout, so the export tests
        // reuse it to prove the exported line matches the .dat files.
        private const string REBUILT_RECORD_TEXT =
            "2026-12-03, 12:00:00, 0.100000, 0.200000, 0.300000, " +
            "100.000000, 1124.106079, 0.022695, 0.001006";

        private const string CREATE_DATABASE_SQL = """
            IF NOT EXISTS (SELECT name
                           FROM sys.databases
                           WHERE name = 'FDMS_Tests')
                CREATE DATABASE FDMS_Tests;
            """;

        /* The test database is built from the same script a real deployment runs, copied next to
           the test assembly by FDMS.Tests.csproj. Keeping the schema in one place means these
           tests fail if Database\01_create_tables.sql stops matching the code. */
        private const string CREATE_TABLES_SCRIPT_PATH = @"Database\01_create_tables.sql";

        /* Writes a G-Force row with no matching Attitude row, so the Show filter test can prove
           a G-Force only search finds it while a Both search does not. */
        private const string INSERT_GFORCE_ONLY_SQL = """
            IF NOT EXISTS (SELECT 1
                           FROM dbo.Aircraft
                           WHERE TailNumber = @TailNumber)
                INSERT INTO dbo.Aircraft
                    (TailNumber,
                     FirstSeen,
                     LastSeen)
                VALUES
                    (@TailNumber,
                     @TelemetryTime,
                     @TelemetryTime);

            INSERT INTO dbo.GForceParameters
                (TailNumber,
                 PacketSequence,
                 TelemetryTime,
                 AccelX,
                 AccelY,
                 AccelZ,
                 Weight,
                 StoredAt)
            VALUES
                (@TailNumber,
                 1,
                 @TelemetryTime,
                 1.0,
                 2.0,
                 3.0,
                 100.0,
                 @TelemetryTime);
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
        // METHOD      : ReadCreateTablesScriptAsync
        // DESCRIPTION : Reads the deployment schema script that the build copies next to the test
        //               assembly. A clear failure here is better than a confusing "invalid object
        //               name" from every database test.
        // PARAMETERS  : none
        // RETURNS     : Task<string> : the contents of Database\01_create_tables.sql
        private static async Task<string> ReadCreateTablesScriptAsync()
        {
            string scriptPath = Path.Combine(AppContext.BaseDirectory, CREATE_TABLES_SCRIPT_PATH);

            Assert.IsTrue(
                File.Exists(scriptPath),
                "Schema script not found at " + scriptPath +
                ". FDMS.Tests.csproj must copy Database\\01_create_tables.sql to the output folder.");

            return await File.ReadAllTextAsync(scriptPath);
        }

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

                string createTablesSql = await ReadCreateTablesScriptAsync();

                using (SqlCommand command = new SqlCommand(createTablesSql, connection))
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

        // METHOD      : Export_WritesOneLinePerRowInDatLayout
        // DESCRIPTION : TC-25. Checks Export writes one line per row, in the .dat layout with the
        //               tail number first, six decimals per value and no header line.
        // PARAMETERS  : none
        // RETURNS     : void
        [TestMethod]
        public void Export_WritesOneLinePerRowInDatLayout()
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

                Assert.AreEqual(1, lines.Length, "The .dat layout has no header line.");
                Assert.AreEqual("C-CHEW" + ", " + REBUILT_RECORD_TEXT + ", ", lines[0]);
            }
            finally
            {
                File.Delete(filePath);
            }
        }

        // METHOD      : Export_EmptyList_WritesEmptyFile
        // DESCRIPTION : TC-25. Checks Export writes an empty file when there are no rows, because
        //               the .dat layout has no header line to write on its own.
        // PARAMETERS  : none
        // RETURNS     : void
        [TestMethod]
        public void Export_EmptyList_WritesEmptyFile()
        {
            string filePath = Path.GetTempFileName();

            try
            {
                List<TelemetryRow> rows = new List<TelemetryRow>();

                TelemetryExporter.Export(rows, filePath);

                string[] lines = File.ReadAllLines(filePath);

                Assert.AreEqual(0, lines.Length, "An empty search must export an empty file.");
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
            SqlTelemetryRepository repository = new SqlTelemetryRepository(
                UNREACHABLE_CONNECTION_STRING,
                UNREACHABLE_CONNECT_TIMEOUT_SECONDS);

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

        // METHOD      : SearchAsync_ShowGForce_ReturnsGForceValuesWithAttitudeZeroed
        // DESCRIPTION : Checks the Show filter: asking for G-Force returns the acceleration and
        //               weight values and leaves the attitude values at zero, because the search
        //               screen hides those columns.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SearchAsync_ShowGForce_ReturnsGForceValuesWithAttitudeZeroed()
        {
            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);

            DateTime telemetryTime = new DateTime(2026, 11, 20, 8, 0, 0);

            await repository.SaveTelemetryAsync("TC26GF", 1, MakeRecordAt(telemetryTime));

            SearchCriteria criteria = new SearchCriteria(
                "TC26GF",
                telemetryTime,
                telemetryTime,
                SearchDataTypes.GFORCE);

            List<TelemetryRow> results = await repository.SearchAsync(criteria);

            Assert.AreEqual(1, results.Count);
            Assert.AreEqual(1.0, results[0].AccelX, 0.0001, "G-Force values must still be returned.");
            Assert.AreEqual(100.0, results[0].Weight, 0.0001, "G-Force values must still be returned.");
            Assert.AreEqual(0.0, results[0].Altitude, 0.0001, "Attitude must be zero when it was not asked for.");
            Assert.AreEqual(0.0, results[0].Pitch, 0.0001, "Attitude must be zero when it was not asked for.");
            Assert.AreEqual(0.0, results[0].Bank, 0.0001, "Attitude must be zero when it was not asked for.");
        }

        // METHOD      : SearchAsync_ShowAttitude_ReturnsAttitudeValuesWithGForceZeroed
        // DESCRIPTION : Checks the Show filter the other way round: asking for Attitude returns
        //               altitude, pitch and bank and leaves the G-Force values at zero.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SearchAsync_ShowAttitude_ReturnsAttitudeValuesWithGForceZeroed()
        {
            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);

            DateTime telemetryTime = new DateTime(2026, 11, 21, 8, 0, 0);

            await repository.SaveTelemetryAsync("TC27ATT", 1, MakeRecordAt(telemetryTime));

            SearchCriteria criteria = new SearchCriteria(
                "TC27ATT",
                telemetryTime,
                telemetryTime,
                SearchDataTypes.ATTITUDE);

            List<TelemetryRow> results = await repository.SearchAsync(criteria);

            Assert.AreEqual(1, results.Count);
            Assert.AreEqual(500.0, results[0].Altitude, 0.0001, "Attitude values must still be returned.");
            Assert.AreEqual(1.0, results[0].Pitch, 0.0001, "Attitude values must still be returned.");
            Assert.AreEqual(0.0, results[0].AccelX, 0.0001, "G-Force must be zero when it was not asked for.");
            Assert.AreEqual(0.0, results[0].Weight, 0.0001, "G-Force must be zero when it was not asked for.");
        }

        // METHOD      : SearchAsync_ShowGForce_FindsRowWithNoMatchingAttitudeRow
        // DESCRIPTION : Checks the G-Force search does not join, so a packet whose Attitude row is
        //               missing is still found. "Both" needs both halves, so it finds nothing.
        // PARAMETERS  : none
        // RETURNS     : Task : completes when the test finishes
        [TestMethod]
        public async Task SearchAsync_ShowGForce_FindsRowWithNoMatchingAttitudeRow()
        {
            SqlTelemetryRepository repository = new SqlTelemetryRepository(TEST_CONNECTION_STRING);

            DateTime telemetryTime = new DateTime(2026, 11, 22, 8, 0, 0);

            await InsertGForceOnlyRowAsync("TC28ORPH", telemetryTime);

            SearchCriteria gforceCriteria = new SearchCriteria(
                "TC28ORPH",
                telemetryTime,
                telemetryTime,
                SearchDataTypes.GFORCE);

            List<TelemetryRow> gforceResults = await repository.SearchAsync(gforceCriteria);

            Assert.AreEqual(
                1,
                gforceResults.Count,
                "A G-Force only search must not need a matching Attitude row.");

            SearchCriteria bothCriteria = new SearchCriteria(
                "TC28ORPH",
                telemetryTime,
                telemetryTime,
                SearchDataTypes.BOTH);

            List<TelemetryRow> bothResults = await repository.SearchAsync(bothCriteria);

            Assert.AreEqual(
                0,
                bothResults.Count,
                "A Both search returns all nine values, so it needs both rows.");
        }

        // METHOD      : InsertGForceOnlyRowAsync
        // DESCRIPTION : Writes an Aircraft row and a GForceParameters row with no matching
        //               AttitudeParameters row. The repository always writes both halves in one
        //               transaction, so this half-saved state has to be set up directly.
        // PARAMETERS  : string tailNumber      : tail number to insert
        //               DateTime telemetryTime : telemetry time for the row
        // RETURNS     : Task : completes when the row is inserted
        private static async Task InsertGForceOnlyRowAsync(string tailNumber, DateTime telemetryTime)
        {
            using (SqlConnection connection = new SqlConnection(TEST_CONNECTION_STRING))
            {
                await connection.OpenAsync();

                using (SqlCommand command = new SqlCommand(INSERT_GFORCE_ONLY_SQL, connection))
                {
                    command.Parameters.Add(
                        new SqlParameter("@TailNumber", SqlDbType.VarChar, MAX_TAIL_NUMBER_LENGTH)
                        {
                            Value = tailNumber
                        });
                    command.Parameters.Add(
                        new SqlParameter("@TelemetryTime", SqlDbType.DateTime2) { Value = telemetryTime });

                    await command.ExecuteNonQueryAsync();
                }
            }
        }
    }
}
