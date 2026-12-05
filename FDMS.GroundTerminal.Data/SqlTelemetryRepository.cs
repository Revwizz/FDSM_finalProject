// FILE          : SqlTelemetryRepository.cs
// PROJECT       : SENG3020 - FDMS Term Project
// PROGRAMMER    : Ngoc Hai Nguyen
// FIRST VERSION : 2026-12-03
// DESCRIPTION   : Azure SQL implementation of ITelemetryRepository. Saves good and bad
//                 telemetry packets, searches saved telemetry and lists known aircraft.

using System.Data;
using System.Globalization;
using FDMS.Common;
using FDMS.GroundTerminal.Core;
using Microsoft.Data.SqlClient;

namespace FDMS.GroundTerminal.Data
{
    // NAME    : SqlTelemetryRepository
    // PURPOSE : Stores telemetry in the FDMS Azure SQL database and reads it back. A good packet
    //           is saved as one Aircraft upsert plus one GForceParameters row and one
    //           AttitudeParameters row inside a single transaction; a bad packet is saved to
    //           ErrorPackets. Temporary connection problems are retried MAX_ATTEMPTS times and
    //           then reported as DatabaseUnavailableException, which TelemetryProcessor
    //           (FDMS.GroundTerminal.Core) uses to retry the packet later. Search results are
    //           returned as TelemetryRow objects for the UI and TelemetryExporter.
    public class SqlTelemetryRepository : ITelemetryRepository
    {
        // Most rows one search returns (matches MainViewModel.SEARCH_RESULT_LIMIT in the UI)
        public const int SEARCH_RESULT_LIMIT = 100;

        // Seconds to wait for a connection before giving up on one attempt. Azure SQL on the
        // serverless tier has to resume before it accepts logins, which can take most of a
        // minute, so this is deliberately longer than SqlClient's 15 second default.
        public const int DEFAULT_CONNECT_TIMEOUT_SECONDS = 60;

        private const int MAX_ATTEMPTS = 3;
        private const int MAX_TAIL_NUMBER_LENGTH = 10;
        private const int SOURCE_ENDPOINT_LENGTH = 500;

        // Size value that SqlClient uses for nvarchar(max)
        private const int SQL_MAX_LENGTH = -1;

        // SQL Server closes the connection for errors of this severity and above
        private const byte CONNECTION_BREAKING_SEVERITY = 20;

        // SQL Server error numbers for a duplicate key in a unique index or constraint
        private const int DUPLICATE_KEY_IN_UNIQUE_INDEX = 2601;
        private const int DUPLICATE_KEY_IN_UNIQUE_CONSTRAINT = 2627;

        private const string UNKNOWN_ENDPOINT = "unknown";
        private const string LONG_TAIL_NUMBER_REASON =
            "Tail number exceeds maximum length of 10 characters " +
            "(packet text rebuilt from parsed values; original text and sender not available)";

        // Formats used to rebuild packet text in the same layout as the .dat files
        private const string PACKET_DATE_FORMAT = "yyyy-MM-dd";
        private const string PACKET_TIME_FORMAT = "H:mm:ss";
        private const string PACKET_NUMBER_FORMAT = "F6";
        private const string PACKET_DATA_SEPARATOR = ", ";

        // SQL Server error numbers that mean the database is temporarily unreachable or busy
        private static readonly HashSet<int> TRANSIENT_ERROR_NUMBERS = new HashSet<int>
        {
            -2,     // Command timeout (e.g. table blocked by another session)
            -1,     // Connection could not be established
            2,      // Server not found or not accessible
            53,     // Network path not found
            64,     // Connection lost
            121,    // Semaphore timeout
            233,    // No process on the other end of the pipe
            1205,   // Chosen as deadlock victim
            1222,   // Lock request timeout
            4060,   // Cannot open database (Azure failover)
            4221,   // Login timeout waiting for a replica
            10053,  // Connection aborted by the host
            10054,  // Connection reset by the remote host
            10060,  // Connection attempt timed out
            10928,  // Azure resource limit reached
            10929,  // Azure resource limit reached
            40143,  // Azure service could not process the request
            40197,  // Azure service error while processing the request
            40501,  // Azure service is busy
            40540,  // Azure service error while processing the request
            40613,  // Azure database currently unavailable
            42108,  // Cannot connect to the SQL pool
            42109,  // SQL pool is warming up
            49918,  // Not enough resources to process the request
            49919,  // Too many create or update operations
            49920   // Too many operations in progress
        };

        // Adds the aircraft the first time it is seen, otherwise updates when it was last seen
        private const string MERGE_AIRCRAFT_SQL = """
            MERGE dbo.Aircraft AS air
            USING (SELECT @TailNumber AS TailNumber) AS src
                ON air.TailNumber = src.TailNumber
            WHEN MATCHED THEN
                UPDATE SET air.LastSeen = @StoredAt
            WHEN NOT MATCHED THEN
                INSERT (TailNumber,
                        FirstSeen,
                        LastSeen)
                VALUES (@TailNumber,
                        @StoredAt,
                        @StoredAt);
            """;

        private const string INSERT_GFORCE_SQL = """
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
                 @PacketSequence,
                 @TelemetryTime,
                 @AccelX,
                 @AccelY,
                 @AccelZ,
                 @Weight,
                 @StoredAt);
            """;

        private const string INSERT_ATTITUDE_SQL = """
            INSERT INTO dbo.AttitudeParameters
                (TailNumber,
                 PacketSequence,
                 TelemetryTime,
                 Altitude,
                 Pitch,
                 Bank,
                 StoredAt)
            VALUES
                (@TailNumber,
                 @PacketSequence,
                 @TelemetryTime,
                 @Altitude,
                 @Pitch,
                 @Bank,
                 @StoredAt);
            """;

        private const string INSERT_ERROR_PACKET_SQL = """
            INSERT INTO dbo.ErrorPackets
                (RawPacket,
                 SourceEndpoint,
                 Reason,
                 StoredAt)
            VALUES
                (@RawPacket,
                 @SourceEndpoint,
                 @Reason,
                 @StoredAt);
            """;

        // Used when the Show filter is "Both": a packet only appears if both of its rows saved,
        // because every returned row carries all nine values.
        private const string SEARCH_BOTH_SQL = """
            SELECT TOP (@MaxRows)
                   gfp.TailNumber,
                   gfp.PacketSequence,
                   gfp.TelemetryTime,
                   gfp.AccelX,
                   gfp.AccelY,
                   gfp.AccelZ,
                   gfp.Weight,
                   att.Altitude,
                   att.Pitch,
                   att.Bank,
                   gfp.StoredAt
            FROM dbo.GForceParameters AS gfp
            INNER JOIN dbo.AttitudeParameters AS att
                ON gfp.TailNumber = att.TailNumber AND
                   gfp.PacketSequence = att.PacketSequence AND
                   gfp.StoredAt = att.StoredAt
            WHERE gfp.TailNumber = @TailNumber AND
                  gfp.TelemetryTime BETWEEN @FromTime AND @ToTime
            -- Telemetry time only has whole seconds, so rows from the same second
            -- keep the order they were saved in, then sequence number order
            ORDER BY gfp.TelemetryTime,
                     gfp.StoredAt,
                     gfp.PacketSequence;
            """;

        // Used when the Show filter is "G-Force": no join, so a packet still appears when its
        // Attitude row is missing. The attitude columns come back as zero and the search screen
        // hides them, so the zeros are never shown.
        private const string SEARCH_GFORCE_SQL = """
            SELECT TOP (@MaxRows)
                   gfp.TailNumber,
                   gfp.PacketSequence,
                   gfp.TelemetryTime,
                   gfp.AccelX,
                   gfp.AccelY,
                   gfp.AccelZ,
                   gfp.Weight,
                   CAST(0 AS float) AS Altitude,
                   CAST(0 AS float) AS Pitch,
                   CAST(0 AS float) AS Bank,
                   gfp.StoredAt
            FROM dbo.GForceParameters AS gfp
            WHERE gfp.TailNumber = @TailNumber AND
                  gfp.TelemetryTime BETWEEN @FromTime AND @ToTime
            ORDER BY gfp.TelemetryTime,
                     gfp.StoredAt,
                     gfp.PacketSequence;
            """;

        // Used when the Show filter is "Attitude": the mirror image of SEARCH_GFORCE_SQL.
        private const string SEARCH_ATTITUDE_SQL = """
            SELECT TOP (@MaxRows)
                   att.TailNumber,
                   att.PacketSequence,
                   att.TelemetryTime,
                   CAST(0 AS float) AS AccelX,
                   CAST(0 AS float) AS AccelY,
                   CAST(0 AS float) AS AccelZ,
                   CAST(0 AS float) AS Weight,
                   att.Altitude,
                   att.Pitch,
                   att.Bank,
                   att.StoredAt
            FROM dbo.AttitudeParameters AS att
            WHERE att.TailNumber = @TailNumber AND
                  att.TelemetryTime BETWEEN @FromTime AND @ToTime
            ORDER BY att.TelemetryTime,
                     att.StoredAt,
                     att.PacketSequence;
            """;

        private const string SELECT_TAIL_NUMBERS_SQL = """
            SELECT air.TailNumber
            FROM dbo.Aircraft AS air
            ORDER BY air.TailNumber;
            """;

        private readonly string connectionString = string.Empty;

        // StoredAt of each packet whose save ended in DatabaseUnavailableException, keyed by tail and sequence
        private readonly Dictionary<string, DateTime> pendingStoredAt = new Dictionary<string, DateTime>();
        private readonly object pendingStoredAtLock = new object();

        private DateTime? storedAtOverride = null;

        // Replaces DateTime.Now for StoredAt; set only in tests to get a predictable timestamp
        internal DateTime? StoredAtOverride
        {
            get
            {
                return storedAtOverride;
            }
            set
            {
                storedAtOverride = value;
            }
        }

        // METHOD      : SqlTelemetryRepository
        // DESCRIPTION : Creates the repository with the standard DEFAULT_CONNECT_TIMEOUT_SECONDS
        //               connect timeout. The caller reads the connection string from .NET User
        //               Secrets, so it is never stored in code or settings files.
        // PARAMETERS  : string connectionString : Azure SQL connection string for the fdms_app login
        // RETURNS     : none
        public SqlTelemetryRepository(string connectionString)
            : this(connectionString, DEFAULT_CONNECT_TIMEOUT_SECONDS)
        {
        }

        // METHOD      : SqlTelemetryRepository
        // DESCRIPTION : Creates the repository and forces the connect timeout, so the timeout is
        //               the same no matter what the stored connection string says. Only the tests
        //               pass a short timeout, so that the unreachable-server test still fails fast.
        // PARAMETERS  : string connectionString : Azure SQL connection string for the fdms_app login
        //               int connectTimeoutSeconds : seconds to wait for one connection attempt
        // RETURNS     : none
        public SqlTelemetryRepository(string connectionString, int connectTimeoutSeconds)
        {
            this.connectionString =
                ApplyConnectTimeout(connectionString, connectTimeoutSeconds);
        }

        // METHOD      : ApplyConnectTimeout
        // DESCRIPTION : Rebuilds the connection string with the given connect timeout. A string
        //               SqlClient cannot parse is returned unchanged, so the parse error surfaces
        //               later as a connection error instead of breaking construction.
        // PARAMETERS  : string connectionString   : connection string to rebuild
        //               int connectTimeoutSeconds : seconds to wait for one connection attempt
        // RETURNS     : string : the connection string with the timeout applied
        private static string ApplyConnectTimeout(string connectionString, int connectTimeoutSeconds)
        {
            string result = connectionString;

            try
            {
                SqlConnectionStringBuilder builder =
                    new SqlConnectionStringBuilder(connectionString);

                builder.ConnectTimeout = connectTimeoutSeconds;

                result = builder.ConnectionString;
            }
            catch (ArgumentException)
            {
                // Leave the caller's string alone; opening it will report the real problem
            }
            catch (FormatException)
            {
                // Same as above: a malformed keyword value is reported when the connection opens
            }

            return result;
        }

        // METHOD      : SaveTelemetryAsync
        // DESCRIPTION : Saves a packet that passed validation. A tail number longer than the
        //               Aircraft column allows goes to ErrorPackets instead of the data tables.
        // PARAMETERS  : string tailNumber      : aircraft tail number from the packet
        //               uint sequenceNumber    : packet sequence number
        //               TelemetryRecord record : the nine parsed telemetry values
        // RETURNS     : Task : completes when the packet is saved
        public async Task SaveTelemetryAsync(
            string tailNumber,
            uint sequenceNumber,
            TelemetryRecord record)
        {
            if (tailNumber.Length > MAX_TAIL_NUMBER_LENGTH)
            {
                /* The listener's parser already sends these to SaveErrorPacketAsync with the exact
                   raw text and endpoint. This method never sees the raw text, so the reason says
                   the stored packet text was rebuilt from the parsed values. */
                await SaveErrorPacketAsync(
                    BuildPacketText(tailNumber, sequenceNumber, record),
                    UNKNOWN_ENDPOINT,
                    LONG_TAIL_NUMBER_REASON);
            }
            else
            {
                await SaveGoodPacketAsync(tailNumber, sequenceNumber, record);
            }
        }

        // METHOD      : SaveErrorPacketAsync
        // DESCRIPTION : Saves a packet that failed parsing or validation, with the text exactly
        //               as received, so bad packets can be reviewed later.
        // PARAMETERS  : string rawPacket      : packet text exactly as received
        //               string sourceEndpoint : address and port of the sender
        //               string reason         : why the packet was rejected
        // RETURNS     : Task : completes when the error row is saved
        public async Task SaveErrorPacketAsync(
            string rawPacket,
            string sourceEndpoint,
            string reason)
        {
            DateTime storedAt = DateTime.Now;

            await RunWithRetryAsync(
                async (SqlConnection connection) =>
                {
                    await InsertErrorPacketAsync(connection, rawPacket, sourceEndpoint, reason, storedAt);
                },
                false,
                false);
        }

        // METHOD      : SearchAsync
        // DESCRIPTION : Finds telemetry for one aircraft in a time range by joining the G-Force
        //               and Attitude rows. Returns the oldest SEARCH_RESULT_LIMIT rows; rows from
        //               the same second stay in the order they were saved.
        // PARAMETERS  : SearchCriteria criteria : tail number and telemetry time range to search
        // RETURNS     : Task<List<TelemetryRow>> : the matching rows, oldest first
        public async Task<List<TelemetryRow>> SearchAsync(SearchCriteria criteria)
        {
            List<TelemetryRow> results = new List<TelemetryRow>();

            await RunWithRetryAsync(
                async (SqlConnection connection) =>
                {
                    // A failed attempt may have read some rows already
                    results.Clear();
                    await ReadSearchResultsAsync(connection, criteria, results);
                },
                false,
                false);

            return results;
        }

        // METHOD      : GetTailNumbersAsync
        // DESCRIPTION : Lists every aircraft saved so far, for the search screen's tail number list.
        // PARAMETERS  : none
        // RETURNS     : Task<List<string>> : tail numbers in alphabetical order
        public async Task<List<string>> GetTailNumbersAsync()
        {
            List<string> tailNumbers = new List<string>();

            await RunWithRetryAsync(
                async (SqlConnection connection) =>
                {
                    // A failed attempt may have read some rows already
                    tailNumbers.Clear();
                    await ReadTailNumbersAsync(connection, tailNumbers);
                },
                false,
                false);

            return tailNumbers;
        }

        // METHOD      : SaveGoodPacketAsync
        // DESCRIPTION : Saves a good packet with retries. A packet that failed earlier with
        //               DatabaseUnavailableException keeps its first StoredAt, so if that earlier
        //               save actually committed, the unique index finds it and no copy is added.
        // PARAMETERS  : string tailNumber      : aircraft tail number (10 characters or fewer)
        //               uint sequenceNumber    : packet sequence number
        //               TelemetryRecord record : the nine parsed telemetry values
        // RETURNS     : Task : completes when both rows are saved
        private async Task SaveGoodPacketAsync(
            string tailNumber,
            uint sequenceNumber,
            TelemetryRecord record)
        {
            string pendingKey = BuildPendingKey(tailNumber, sequenceNumber);
            bool isResumedSave = TryGetPendingStoredAt(pendingKey, out DateTime previousStoredAt);
            DateTime storedAt = DateTime.Now;

            if (isResumedSave)
            {
                storedAt = previousStoredAt;
            }
            else if (storedAtOverride.HasValue)
            {
                storedAt = storedAtOverride.Value;
            }

            try
            {
                await RunWithRetryAsync(
                    async (SqlConnection connection) =>
                    {
                        await WriteGoodPacketAsync(connection, tailNumber, sequenceNumber, record, storedAt);
                    },
                    true,
                    isResumedSave);

                RemovePendingStoredAt(pendingKey);
            }
            catch (DatabaseUnavailableException)
            {
                // Remember StoredAt so the processor's retry of this packet reuses it
                SetPendingStoredAt(pendingKey, storedAt);
                throw;
            }
            catch (SqlException)
            {
                RemovePendingStoredAt(pendingKey);
                throw;
            }
        }

        // METHOD      : RunWithRetryAsync
        // DESCRIPTION : Opens a connection and runs the database work, trying up to MAX_ATTEMPTS
        //               times on temporary errors. Permanent SQL errors are thrown as-is because
        //               retrying cannot fix them.
        // PARAMETERS  : Func<SqlConnection, Task> databaseWork : work to run on the open connection
        //               bool isRowInsert   : true when a duplicate key on a retry means the row was saved
        //               bool isResumedSave : true when an earlier call for this packet may have committed
        // RETURNS     : Task : completes when the work succeeds
        private async Task RunWithRetryAsync(
            Func<SqlConnection, Task> databaseWork,
            bool isRowInsert,
            bool isResumedSave)
        {
            int attempt = 0;
            bool isDone = false;

            while (!isDone)
            {
                attempt++;
                bool isConnectionOpened = false;

                try
                {
                    using (SqlConnection connection = new SqlConnection(connectionString))
                    {
                        await connection.OpenAsync();
                        isConnectionOpened = true;

                        await databaseWork(connection);
                    }

                    isDone = true;
                }
                catch (SqlException exception)
                {
                    bool mayAlreadyBeSaved = isRowInsert && (isResumedSave || attempt > 1);

                    if (mayAlreadyBeSaved && IsDuplicateKeyError(exception))
                    {
                        // An earlier attempt committed but its reply was lost, so the rows already exist
                        isDone = true;
                    }
                    else if (!IsTransientError(exception, isConnectionOpened))
                    {
                        throw;
                    }
                    else if (attempt >= MAX_ATTEMPTS)
                    {
                        throw new DatabaseUnavailableException(
                            "Database unavailable after " + MAX_ATTEMPTS + " attempts.",
                            exception);
                    }
                }
            }
        }

        // METHOD      : WriteGoodPacketAsync
        // DESCRIPTION : Upserts the aircraft and inserts the G-Force and Attitude rows in one
        //               transaction, so either all are saved or none are.
        // PARAMETERS  : SqlConnection connection : open database connection
        //               string tailNumber        : aircraft tail number
        //               uint sequenceNumber      : packet sequence number
        //               TelemetryRecord record   : the nine parsed telemetry values
        //               DateTime storedAt        : local time the packet is saved
        // RETURNS     : Task : completes when the transaction is committed
        private static async Task WriteGoodPacketAsync(
            SqlConnection connection,
            string tailNumber,
            uint sequenceNumber,
            TelemetryRecord record,
            DateTime storedAt)
        {
            DateTime telemetryTime = record.Date.ToDateTime(record.Time);

            // Disposing the transaction without Commit rolls back every insert
            using (SqlTransaction transaction = connection.BeginTransaction())
            {
                await MergeAircraftAsync(connection, transaction, tailNumber, storedAt);

                await InsertGForceRowAsync(
                    connection,
                    transaction,
                    tailNumber,
                    sequenceNumber,
                    telemetryTime,
                    record,
                    storedAt);

                await InsertAttitudeRowAsync(
                    connection,
                    transaction,
                    tailNumber,
                    sequenceNumber,
                    telemetryTime,
                    record,
                    storedAt);

                transaction.Commit();
            }
        }

        // METHOD      : MergeAircraftAsync
        // DESCRIPTION : Adds the aircraft if it is new, otherwise updates its LastSeen time.
        // PARAMETERS  : SqlConnection connection   : open database connection
        //               SqlTransaction transaction : transaction for this packet
        //               string tailNumber          : aircraft tail number
        //               DateTime storedAt          : local time the packet is saved
        // RETURNS     : Task : completes when the statement has run
        private static async Task MergeAircraftAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            string tailNumber,
            DateTime storedAt)
        {
            using (SqlCommand command = new SqlCommand(MERGE_AIRCRAFT_SQL, connection, transaction))
            {
                command.Parameters.Add(
                    new SqlParameter("@TailNumber", SqlDbType.VarChar, MAX_TAIL_NUMBER_LENGTH)
                    {
                        Value = tailNumber
                    });
                command.Parameters.Add(
                    new SqlParameter("@StoredAt", SqlDbType.DateTime2) { Value = storedAt });

                await command.ExecuteNonQueryAsync();
            }
        }

        // METHOD      : InsertGForceRowAsync
        // DESCRIPTION : Inserts the G-Force values of one packet.
        // PARAMETERS  : SqlConnection connection   : open database connection
        //               SqlTransaction transaction : transaction for this packet
        //               string tailNumber          : aircraft tail number
        //               uint sequenceNumber        : packet sequence number
        //               DateTime telemetryTime     : date and time from the packet data
        //               TelemetryRecord record     : the parsed telemetry values
        //               DateTime storedAt          : local time the packet is saved
        // RETURNS     : Task : completes when the row is inserted
        private static async Task InsertGForceRowAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            string tailNumber,
            uint sequenceNumber,
            DateTime telemetryTime,
            TelemetryRecord record,
            DateTime storedAt)
        {
            using (SqlCommand command = new SqlCommand(INSERT_GFORCE_SQL, connection, transaction))
            {
                AddPacketKeyParameters(command, tailNumber, sequenceNumber, telemetryTime, storedAt);

                command.Parameters.Add(
                    new SqlParameter("@AccelX", SqlDbType.Float) { Value = record.AccelX });
                command.Parameters.Add(
                    new SqlParameter("@AccelY", SqlDbType.Float) { Value = record.AccelY });
                command.Parameters.Add(
                    new SqlParameter("@AccelZ", SqlDbType.Float) { Value = record.AccelZ });
                command.Parameters.Add(
                    new SqlParameter("@Weight", SqlDbType.Float) { Value = record.Weight });

                await command.ExecuteNonQueryAsync();
            }
        }

        // METHOD      : InsertAttitudeRowAsync
        // DESCRIPTION : Inserts the attitude values of one packet.
        // PARAMETERS  : SqlConnection connection   : open database connection
        //               SqlTransaction transaction : transaction for this packet
        //               string tailNumber          : aircraft tail number
        //               uint sequenceNumber        : packet sequence number
        //               DateTime telemetryTime     : date and time from the packet data
        //               TelemetryRecord record     : the parsed telemetry values
        //               DateTime storedAt          : local time the packet is saved
        // RETURNS     : Task : completes when the row is inserted
        private static async Task InsertAttitudeRowAsync(
            SqlConnection connection,
            SqlTransaction transaction,
            string tailNumber,
            uint sequenceNumber,
            DateTime telemetryTime,
            TelemetryRecord record,
            DateTime storedAt)
        {
            using (SqlCommand command = new SqlCommand(INSERT_ATTITUDE_SQL, connection, transaction))
            {
                AddPacketKeyParameters(command, tailNumber, sequenceNumber, telemetryTime, storedAt);

                command.Parameters.Add(
                    new SqlParameter("@Altitude", SqlDbType.Float) { Value = record.Altitude });
                command.Parameters.Add(
                    new SqlParameter("@Pitch", SqlDbType.Float) { Value = record.Pitch });
                command.Parameters.Add(
                    new SqlParameter("@Bank", SqlDbType.Float) { Value = record.Bank });

                await command.ExecuteNonQueryAsync();
            }
        }

        // METHOD      : AddPacketKeyParameters
        // DESCRIPTION : Adds the parameters both data tables share: tail, sequence and the two times.
        // PARAMETERS  : SqlCommand command       : command to add the parameters to
        //               string tailNumber        : aircraft tail number
        //               uint sequenceNumber      : packet sequence number
        //               DateTime telemetryTime   : date and time from the packet data
        //               DateTime storedAt        : local time the packet is saved
        // RETURNS     : void
        private static void AddPacketKeyParameters(
            SqlCommand command,
            string tailNumber,
            uint sequenceNumber,
            DateTime telemetryTime,
            DateTime storedAt)
        {
            command.Parameters.Add(
                new SqlParameter("@TailNumber", SqlDbType.VarChar, MAX_TAIL_NUMBER_LENGTH)
                {
                    Value = tailNumber
                });
            command.Parameters.Add(
                new SqlParameter("@PacketSequence", SqlDbType.BigInt) { Value = (long)sequenceNumber });
            command.Parameters.Add(
                new SqlParameter("@TelemetryTime", SqlDbType.DateTime2) { Value = telemetryTime });
            command.Parameters.Add(
                new SqlParameter("@StoredAt", SqlDbType.DateTime2) { Value = storedAt });
        }

        // METHOD      : InsertErrorPacketAsync
        // DESCRIPTION : Inserts one rejected packet into ErrorPackets.
        // PARAMETERS  : SqlConnection connection : open database connection
        //               string rawPacket         : packet text exactly as received
        //               string sourceEndpoint    : address and port of the sender
        //               string reason            : why the packet was rejected
        //               DateTime storedAt        : local time the packet is saved
        // RETURNS     : Task : completes when the row is inserted
        private static async Task InsertErrorPacketAsync(
            SqlConnection connection,
            string rawPacket,
            string sourceEndpoint,
            string reason,
            DateTime storedAt)
        {
            using (SqlCommand command = new SqlCommand(INSERT_ERROR_PACKET_SQL, connection))
            {
                command.Parameters.Add(
                    new SqlParameter("@RawPacket", SqlDbType.NVarChar, SQL_MAX_LENGTH) { Value = rawPacket });
                command.Parameters.Add(
                    new SqlParameter("@SourceEndpoint", SqlDbType.NVarChar, SOURCE_ENDPOINT_LENGTH)
                    {
                        Value = sourceEndpoint
                    });
                command.Parameters.Add(
                    new SqlParameter("@Reason", SqlDbType.NVarChar, SQL_MAX_LENGTH) { Value = reason });
                command.Parameters.Add(
                    new SqlParameter("@StoredAt", SqlDbType.DateTime2) { Value = storedAt });

                await command.ExecuteNonQueryAsync();
            }
        }

        // METHOD      : ReadSearchResultsAsync
        // DESCRIPTION : Runs the search query and adds each returned row to the result list.
        // PARAMETERS  : SqlConnection connection : open database connection
        //               SearchCriteria criteria  : tail number and telemetry time range to search
        //               List<TelemetryRow> results : list the rows are added to
        // RETURNS     : Task : completes when every row is read
        // METHOD      : SelectSearchSql
        // DESCRIPTION : Picks the search query that matches the Show filter. Anything that is not
        //               G-Force only or Attitude only means both, so an empty or unknown value
        //               keeps the original joined behaviour.
        // PARAMETERS  : string dataType : the Show filter from SearchCriteria.DataType
        // RETURNS     : string : the query to run
        private static string SelectSearchSql(string dataType)
        {
            string sql = SEARCH_BOTH_SQL;

            if (SearchDataTypes.IsGForceOnly(dataType))
            {
                sql = SEARCH_GFORCE_SQL;
            }
            else if (SearchDataTypes.IsAttitudeOnly(dataType))
            {
                sql = SEARCH_ATTITUDE_SQL;
            }

            return sql;
        }

        private static async Task ReadSearchResultsAsync(
            SqlConnection connection,
            SearchCriteria criteria,
            List<TelemetryRow> results)
        {
            using (SqlCommand command = new SqlCommand(SelectSearchSql(criteria.DataType), connection))
            {
                command.Parameters.Add(
                    new SqlParameter("@TailNumber", SqlDbType.VarChar, MAX_TAIL_NUMBER_LENGTH)
                    {
                        Value = criteria.TailNumber
                    });
                command.Parameters.Add(
                    new SqlParameter("@FromTime", SqlDbType.DateTime2) { Value = criteria.FromTime });
                command.Parameters.Add(
                    new SqlParameter("@ToTime", SqlDbType.DateTime2) { Value = criteria.ToTime });
                command.Parameters.Add(
                    new SqlParameter("@MaxRows", SqlDbType.Int) { Value = SEARCH_RESULT_LIMIT });

                using (SqlDataReader reader = await command.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        // PacketSequence is bigint in the database and uint in the packet
                        TelemetryRow row = new TelemetryRow(
                            (string)reader["TailNumber"],
                            (uint)(long)reader["PacketSequence"],
                            (DateTime)reader["TelemetryTime"],
                            (double)reader["AccelX"],
                            (double)reader["AccelY"],
                            (double)reader["AccelZ"],
                            (double)reader["Weight"],
                            (double)reader["Altitude"],
                            (double)reader["Pitch"],
                            (double)reader["Bank"],
                            (DateTime)reader["StoredAt"]);

                        results.Add(row);
                    }
                }
            }
        }

        // METHOD      : ReadTailNumbersAsync
        // DESCRIPTION : Reads every tail number in the Aircraft table into the given list.
        // PARAMETERS  : SqlConnection connection : open database connection
        //               List<string> tailNumbers : list the tail numbers are added to
        // RETURNS     : Task : completes when every row is read
        private static async Task ReadTailNumbersAsync(
            SqlConnection connection,
            List<string> tailNumbers)
        {
            using (SqlCommand command = new SqlCommand(SELECT_TAIL_NUMBERS_SQL, connection))
            {
                using (SqlDataReader reader = await command.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        tailNumbers.Add((string)reader["TailNumber"]);
                    }
                }
            }
        }

        // METHOD      : IsTransientError
        // DESCRIPTION : Decides whether an error means the database is only temporarily unreachable
        //               or busy. Any failure before the connection opened counts, so a blocked,
        //               paused or firewalled database is retried. After that, only errors that
        //               break the connection or are known to be temporary count.
        // PARAMETERS  : SqlException exception  : the error that was thrown
        //               bool isConnectionOpened : true if the connection opened before the error
        // RETURNS     : bool : true if trying again may succeed
        internal static bool IsTransientError(SqlException exception, bool isConnectionOpened)
        {
            bool isTransient = false;

            if (!isConnectionOpened)
            {
                isTransient = true;
            }
            else if (exception.Class >= CONNECTION_BREAKING_SEVERITY)
            {
                isTransient = true;
            }
            else
            {
                foreach (SqlError error in exception.Errors)
                {
                    if (TRANSIENT_ERROR_NUMBERS.Contains(error.Number))
                    {
                        isTransient = true;
                    }
                }
            }

            return isTransient;
        }

        // METHOD      : IsDuplicateKeyError
        // DESCRIPTION : Checks whether an error is a duplicate key in a unique index or constraint.
        // PARAMETERS  : SqlException exception : the error that was thrown
        // RETURNS     : bool : true if the insert hit an existing key
        private static bool IsDuplicateKeyError(SqlException exception)
        {
            bool isDuplicate = false;

            foreach (SqlError error in exception.Errors)
            {
                if (error.Number == DUPLICATE_KEY_IN_UNIQUE_INDEX ||
                    error.Number == DUPLICATE_KEY_IN_UNIQUE_CONSTRAINT)
                {
                    isDuplicate = true;
                }
            }

            return isDuplicate;
        }

        // METHOD      : BuildPendingKey
        // DESCRIPTION : Builds the key used to remember the StoredAt of a packet still being saved.
        // PARAMETERS  : string tailNumber   : aircraft tail number
        //               uint sequenceNumber : packet sequence number
        // RETURNS     : string : the key, in the form tail;sequence
        private static string BuildPendingKey(string tailNumber, uint sequenceNumber)
        {
            return tailNumber +
                SharedSettings.PacketFieldSeparator +
                sequenceNumber.ToString(CultureInfo.InvariantCulture);
        }

        // METHOD      : TryGetPendingStoredAt
        // DESCRIPTION : Looks up the StoredAt remembered for a packet whose earlier save ended
        //               in DatabaseUnavailableException.
        // PARAMETERS  : string pendingKey      : key from BuildPendingKey
        //               out DateTime storedAt  : the remembered StoredAt, if found
        // RETURNS     : bool : true if a StoredAt was remembered for this packet
        private bool TryGetPendingStoredAt(string pendingKey, out DateTime storedAt)
        {
            bool isFound = false;

            lock (pendingStoredAtLock)
            {
                isFound = pendingStoredAt.TryGetValue(pendingKey, out storedAt);
            }

            return isFound;
        }

        // METHOD      : SetPendingStoredAt
        // DESCRIPTION : Remembers the StoredAt of a packet whose save ended in
        //               DatabaseUnavailableException. Used by unit tests to simulate that state.
        // PARAMETERS  : string tailNumber   : aircraft tail number
        //               uint sequenceNumber : packet sequence number
        //               DateTime storedAt   : StoredAt used by the failed save
        // RETURNS     : void
        internal void SetPendingStoredAt(string tailNumber, uint sequenceNumber, DateTime storedAt)
        {
            SetPendingStoredAt(BuildPendingKey(tailNumber, sequenceNumber), storedAt);
        }

        // METHOD      : SetPendingStoredAt
        // DESCRIPTION : Remembers the StoredAt for the given pending key.
        // PARAMETERS  : string pendingKey : key from BuildPendingKey
        //               DateTime storedAt : StoredAt used by the failed save
        // RETURNS     : void
        private void SetPendingStoredAt(string pendingKey, DateTime storedAt)
        {
            lock (pendingStoredAtLock)
            {
                pendingStoredAt[pendingKey] = storedAt;
            }
        }

        // METHOD      : RemovePendingStoredAt
        // DESCRIPTION : Forgets the StoredAt of a packet once its save has finished, so a later
        //               replay of the same packet is stored as a new row.
        // PARAMETERS  : string pendingKey : key from BuildPendingKey
        // RETURNS     : void
        private void RemovePendingStoredAt(string pendingKey)
        {
            lock (pendingStoredAtLock)
            {
                pendingStoredAt.Remove(pendingKey);
            }
        }

        // METHOD      : BuildPacketText
        // DESCRIPTION : Rebuilds packet text (without the checksum) from parsed values, for the
        //               case where the original text is not available.
        // PARAMETERS  : string tailNumber      : aircraft tail number
        //               uint sequenceNumber    : packet sequence number
        //               TelemetryRecord record : the parsed telemetry values
        // RETURNS     : string : text in the form tail;sequence;date, time, values...
        internal static string BuildPacketText(
            string tailNumber,
            uint sequenceNumber,
            TelemetryRecord record)
        {
            string data = string.Join(
                PACKET_DATA_SEPARATOR,
                record.Date.ToString(PACKET_DATE_FORMAT, CultureInfo.InvariantCulture),
                record.Time.ToString(PACKET_TIME_FORMAT, CultureInfo.InvariantCulture),
                record.AccelX.ToString(PACKET_NUMBER_FORMAT, CultureInfo.InvariantCulture),
                record.AccelY.ToString(PACKET_NUMBER_FORMAT, CultureInfo.InvariantCulture),
                record.AccelZ.ToString(PACKET_NUMBER_FORMAT, CultureInfo.InvariantCulture),
                record.Weight.ToString(PACKET_NUMBER_FORMAT, CultureInfo.InvariantCulture),
                record.Altitude.ToString(PACKET_NUMBER_FORMAT, CultureInfo.InvariantCulture),
                record.Pitch.ToString(PACKET_NUMBER_FORMAT, CultureInfo.InvariantCulture),
                record.Bank.ToString(PACKET_NUMBER_FORMAT, CultureInfo.InvariantCulture));

            return tailNumber +
                SharedSettings.PacketFieldSeparator +
                sequenceNumber.ToString(CultureInfo.InvariantCulture) +
                SharedSettings.PacketFieldSeparator +
                data;
        }
    }
}
