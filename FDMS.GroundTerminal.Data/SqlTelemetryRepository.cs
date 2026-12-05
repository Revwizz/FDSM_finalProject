using System.Data;
using System.Globalization;
using FDMS.Common;
using FDMS.GroundTerminal.Core;
using Microsoft.Data.SqlClient;

namespace FDMS.GroundTerminal.Data
{
    // Saves and retrieves telemetry data using Azure SQL
    public class SqlTelemetryRepository : ITelemetryRepository
    {
        private readonly string connectionString;
        private readonly Dictionary<string, DateTime> pendingStoredAt = new Dictionary<string, DateTime>();
        private readonly object pendingStoredAtLock = new object();

        private const int MaxAttempts = 3;

        // Most rows one search returns (matches MainViewModel.SEARCH_RESULT_LIMIT in the UI)
        public const int SearchResultLimit = 100;
        private const int MaxTailNumberLength = 10;
        private const string UnknownEndpoint = "unknown";

        // SQL Server error numbers for a duplicate key in a unique index or constraint
        private const int DuplicateKeyInUniqueIndex = 2601;
        private const int DuplicateKeyInUniqueConstraint = 2627;

        // SQL Server error numbers that mean the database is temporarily unreachable or busy
        private static readonly HashSet<int> TransientErrorNumbers = new HashSet<int>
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

        // Overrides DateTime.Now for StoredAt — set in tests to produce a predictable timestamp
        internal DateTime? StoredAtOverride { get; set; }

        // Constructor to initialize the repository with a connection string
        public SqlTelemetryRepository(string connectionString)
        {
            this.connectionString = connectionString;
        }

        // Saves a valid telemetry packet; redirects to error if tail number exceeds 10 characters
        public async Task SaveTelemetryAsync(
            string tailNumber,
            uint sequenceNumber,
            TelemetryRecord record)
        {
            if (tailNumber.Length > MaxTailNumberLength)
            {
                // The listener's parser already sends these to SaveErrorPacketAsync with the exact
                // raw text and endpoint. This method never sees the raw text, so the reason says
                // the stored packet text was rebuilt from the parsed values.
                await SaveErrorPacketAsync(
                    BuildPacketText(tailNumber, sequenceNumber, record),
                    UnknownEndpoint,
                    "Tail number exceeds maximum length of 10 characters " +
                    "(packet text rebuilt from parsed values; original text and sender not available)");
                return;
            }

            // A packet that failed earlier with DatabaseUnavailableException keeps its first StoredAt,
            // so a save that actually committed before the failure is found by the unique index
            string pendingKey = BuildPendingKey(tailNumber, sequenceNumber);
            bool isResumedSave = TryGetPendingStoredAt(pendingKey, out DateTime previousStoredAt);

            DateTime storedAt;

            if (isResumedSave)
            {
                storedAt = previousStoredAt;
            }
            else
            {
                storedAt = StoredAtOverride ?? DateTime.Now;
            }

            DateTime telemetryTime = record.Date.ToDateTime(record.Time);

            int attempt = 0;
            bool isSaved = false;

            while (!isSaved)
            {
                attempt++;
                bool isConnectionOpened = false;

                try
                {
                    using (SqlConnection connection = new SqlConnection(connectionString))
                    {
                        await connection.OpenAsync();
                        isConnectionOpened = true;

                        using (SqlTransaction transaction = connection.BeginTransaction())
                        {
                            // Upsert the aircraft record: update LastSeen if exists, insert if new
                            string mergeSql =
                                "MERGE Aircraft AS target " +
                                "USING (SELECT @TailNumber AS TailNumber) AS source " +
                                "    ON target.TailNumber = source.TailNumber " +
                                "WHEN MATCHED THEN " +
                                "    UPDATE SET LastSeen = @StoredAt " +
                                "WHEN NOT MATCHED THEN " +
                                "    INSERT (TailNumber, FirstSeen, LastSeen) " +
                                "    VALUES (@TailNumber, @StoredAt, @StoredAt);";

                            using (SqlCommand mergeCmd = new SqlCommand(mergeSql, connection, transaction))
                            {
                                mergeCmd.Parameters.Add(
                                    new SqlParameter("@TailNumber", SqlDbType.VarChar, 10) { Value = tailNumber });
                                mergeCmd.Parameters.Add(
                                    new SqlParameter("@StoredAt", SqlDbType.DateTime2) { Value = storedAt });

                                await mergeCmd.ExecuteNonQueryAsync();
                            }

                            // Insert G-Force parameters row
                            string gforceSql =
                                "INSERT INTO GForceParameters " +
                                "    (TailNumber, PacketSequence, TelemetryTime, AccelX, AccelY, AccelZ, Weight, StoredAt) " +
                                "VALUES " +
                                "    (@TailNumber, @PacketSequence, @TelemetryTime, @AccelX, @AccelY, @AccelZ, @Weight, @StoredAt)";

                            using (SqlCommand gforceCmd = new SqlCommand(gforceSql, connection, transaction))
                            {
                                gforceCmd.Parameters.Add(
                                    new SqlParameter("@TailNumber", SqlDbType.VarChar, 10) { Value = tailNumber });
                                gforceCmd.Parameters.Add(
                                    new SqlParameter("@PacketSequence", SqlDbType.BigInt) { Value = (long)sequenceNumber });
                                gforceCmd.Parameters.Add(
                                    new SqlParameter("@TelemetryTime", SqlDbType.DateTime2) { Value = telemetryTime });
                                gforceCmd.Parameters.Add(
                                    new SqlParameter("@AccelX", SqlDbType.Float) { Value = record.AccelX });
                                gforceCmd.Parameters.Add(
                                    new SqlParameter("@AccelY", SqlDbType.Float) { Value = record.AccelY });
                                gforceCmd.Parameters.Add(
                                    new SqlParameter("@AccelZ", SqlDbType.Float) { Value = record.AccelZ });
                                gforceCmd.Parameters.Add(
                                    new SqlParameter("@Weight", SqlDbType.Float) { Value = record.Weight });
                                gforceCmd.Parameters.Add(
                                    new SqlParameter("@StoredAt", SqlDbType.DateTime2) { Value = storedAt });

                                await gforceCmd.ExecuteNonQueryAsync();
                            }

                            // Insert Attitude parameters row
                            string attitudeSql =
                                "INSERT INTO AttitudeParameters " +
                                "    (TailNumber, PacketSequence, TelemetryTime, Altitude, Pitch, Bank, StoredAt) " +
                                "VALUES " +
                                "    (@TailNumber, @PacketSequence, @TelemetryTime, @Altitude, @Pitch, @Bank, @StoredAt)";

                            using (SqlCommand attitudeCmd = new SqlCommand(attitudeSql, connection, transaction))
                            {
                                attitudeCmd.Parameters.Add(
                                    new SqlParameter("@TailNumber", SqlDbType.VarChar, 10) { Value = tailNumber });
                                attitudeCmd.Parameters.Add(
                                    new SqlParameter("@PacketSequence", SqlDbType.BigInt) { Value = (long)sequenceNumber });
                                attitudeCmd.Parameters.Add(
                                    new SqlParameter("@TelemetryTime", SqlDbType.DateTime2) { Value = telemetryTime });
                                attitudeCmd.Parameters.Add(
                                    new SqlParameter("@Altitude", SqlDbType.Float) { Value = record.Altitude });
                                attitudeCmd.Parameters.Add(
                                    new SqlParameter("@Pitch", SqlDbType.Float) { Value = record.Pitch });
                                attitudeCmd.Parameters.Add(
                                    new SqlParameter("@Bank", SqlDbType.Float) { Value = record.Bank });
                                attitudeCmd.Parameters.Add(
                                    new SqlParameter("@StoredAt", SqlDbType.DateTime2) { Value = storedAt });

                                await attitudeCmd.ExecuteNonQueryAsync();
                            }

                            transaction.Commit();
                        }
                    }

                    isSaved = true;
                }
                catch (SqlException ex)
                {
                    if ((isResumedSave || attempt > 1) && IsDuplicateKeyError(ex))
                    {
                        // An earlier attempt committed but its reply was lost, so the rows already exist
                        isSaved = true;
                    }
                    else if (!IsTransientError(ex, isConnectionOpened))
                    {
                        // A permanent error will fail the same way every time, so retrying cannot help
                        RemovePendingStoredAt(pendingKey);
                        throw;
                    }
                    else if (attempt >= MaxAttempts)
                    {
                        SetPendingStoredAt(pendingKey, storedAt);

                        throw new DatabaseUnavailableException(
                            "Database unavailable after " + MaxAttempts + " attempts.",
                            ex);
                    }
                }
            }

            RemovePendingStoredAt(pendingKey);
        }

        // Saves a packet that failed parsing or validation to the error table
        public async Task SaveErrorPacketAsync(
            string rawPacket,
            string sourceEndpoint,
            string reason)
        {
            DateTime storedAt = DateTime.Now;

            int attempt = 0;
            while (true)
            {
                attempt++;
                bool isConnectionOpened = false;

                try
                {
                    using (SqlConnection connection = new SqlConnection(connectionString))
                    {
                        await connection.OpenAsync();
                        isConnectionOpened = true;

                        string sql =
                            "INSERT INTO ErrorPackets (RawPacket, SourceEndpoint, Reason, StoredAt) " +
                            "VALUES (@RawPacket, @SourceEndpoint, @Reason, @StoredAt)";

                        using (SqlCommand cmd = new SqlCommand(sql, connection))
                        {
                            cmd.Parameters.Add(
                                new SqlParameter("@RawPacket", SqlDbType.NVarChar, -1) { Value = rawPacket });
                            cmd.Parameters.Add(
                                new SqlParameter("@SourceEndpoint", SqlDbType.NVarChar, 500) { Value = sourceEndpoint });
                            cmd.Parameters.Add(
                                new SqlParameter("@Reason", SqlDbType.NVarChar, -1) { Value = reason });
                            cmd.Parameters.Add(
                                new SqlParameter("@StoredAt", SqlDbType.DateTime2) { Value = storedAt });

                            await cmd.ExecuteNonQueryAsync();
                        }
                    }

                    break;
                }
                catch (SqlException ex)
                {
                    if (!IsTransientError(ex, isConnectionOpened))
                    {
                        // A permanent error will fail the same way every time, so retrying cannot help
                        throw;
                    }

                    if (attempt >= MaxAttempts)
                    {
                        throw new DatabaseUnavailableException(
                            "Database unavailable after " + MaxAttempts + " attempts.",
                            ex);
                    }
                }
            }
        }

        // Searches telemetry data by tail number and time range, joining both parameter tables.
        // Returns the oldest SearchResultLimit rows; rows from the same second stay in saved order.
        public async Task<List<TelemetryRow>> SearchAsync(SearchCriteria criteria)
        {
            List<TelemetryRow> results = new List<TelemetryRow>();

            int attempt = 0;
            while (true)
            {
                attempt++;
                results.Clear();
                bool isConnectionOpened = false;

                try
                {
                    using (SqlConnection connection = new SqlConnection(connectionString))
                    {
                        await connection.OpenAsync();
                        isConnectionOpened = true;

                        string sql =
                            "SELECT TOP (@MaxRows) " +
                            "       g.TailNumber, g.PacketSequence, g.TelemetryTime, " +
                            "       g.AccelX, g.AccelY, g.AccelZ, g.Weight, " +
                            "       a.Altitude, a.Pitch, a.Bank, g.StoredAt " +
                            "FROM GForceParameters g " +
                            "INNER JOIN AttitudeParameters a " +
                            "    ON g.TailNumber = a.TailNumber " +
                            "    AND g.PacketSequence = a.PacketSequence " +
                            "    AND g.StoredAt = a.StoredAt " +
                            "WHERE g.TailNumber = @TailNumber " +
                            "    AND g.TelemetryTime BETWEEN @FromTime AND @ToTime " +
                            // Telemetry time only has whole seconds, so rows from the same second
                            // are put in the order they were saved, then by sequence number
                            "ORDER BY g.TelemetryTime, g.StoredAt, g.PacketSequence";

                        using (SqlCommand cmd = new SqlCommand(sql, connection))
                        {
                            cmd.Parameters.Add(
                                new SqlParameter("@TailNumber", SqlDbType.VarChar, 10) { Value = criteria.TailNumber });
                            cmd.Parameters.Add(
                                new SqlParameter("@FromTime", SqlDbType.DateTime2) { Value = criteria.FromTime });
                            cmd.Parameters.Add(
                                new SqlParameter("@ToTime", SqlDbType.DateTime2) { Value = criteria.ToTime });
                            cmd.Parameters.Add(
                                new SqlParameter("@MaxRows", SqlDbType.Int) { Value = SearchResultLimit });

                            using (SqlDataReader reader = await cmd.ExecuteReaderAsync())
                            {
                                while (await reader.ReadAsync())
                                {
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

                    break;
                }
                catch (SqlException ex)
                {
                    if (!IsTransientError(ex, isConnectionOpened))
                    {
                        // A permanent error will fail the same way every time, so retrying cannot help
                        throw;
                    }

                    if (attempt >= MaxAttempts)
                    {
                        throw new DatabaseUnavailableException(
                            "Database unavailable after " + MaxAttempts + " attempts.",
                            ex);
                    }
                }
            }

            return results;
        }

        // Returns all distinct tail numbers stored in the Aircraft table
        public async Task<List<string>> GetTailNumbersAsync()
        {
            List<string> tailNumbers = new List<string>();

            int attempt = 0;
            while (true)
            {
                attempt++;
                tailNumbers.Clear();
                bool isConnectionOpened = false;

                try
                {
                    using (SqlConnection connection = new SqlConnection(connectionString))
                    {
                        await connection.OpenAsync();
                        isConnectionOpened = true;

                        string sql =
                            "SELECT DISTINCT TailNumber FROM Aircraft ORDER BY TailNumber";

                        using (SqlCommand cmd = new SqlCommand(sql, connection))
                        {
                            using (SqlDataReader reader = await cmd.ExecuteReaderAsync())
                            {
                                while (await reader.ReadAsync())
                                {
                                    tailNumbers.Add((string)reader["TailNumber"]);
                                }
                            }
                        }
                    }

                    break;
                }
                catch (SqlException ex)
                {
                    if (!IsTransientError(ex, isConnectionOpened))
                    {
                        // A permanent error will fail the same way every time, so retrying cannot help
                        throw;
                    }

                    if (attempt >= MaxAttempts)
                    {
                        throw new DatabaseUnavailableException(
                            "Database unavailable after " + MaxAttempts + " attempts.",
                            ex);
                    }
                }
            }

            return tailNumbers;
        }

        // Returns true when the error means the database is temporarily unreachable or busy.
        // Any failure before the connection opened counts, so a blocked, paused or firewalled
        // database is retried. After that, only known transient or connection-breaking errors count.
        internal static bool IsTransientError(SqlException exception, bool isConnectionOpened)
        {
            bool isTransient = false;

            if (!isConnectionOpened)
            {
                isTransient = true;
            }
            else if (exception.Class >= 20)
            {
                // Severity 20 and above closes the connection
                isTransient = true;
            }
            else
            {
                foreach (SqlError error in exception.Errors)
                {
                    if (TransientErrorNumbers.Contains(error.Number))
                    {
                        isTransient = true;
                    }
                }
            }

            return isTransient;
        }

        // Returns true when the error is a duplicate key in a unique index or constraint
        private static bool IsDuplicateKeyError(SqlException exception)
        {
            bool isDuplicate = false;

            foreach (SqlError error in exception.Errors)
            {
                if (error.Number == DuplicateKeyInUniqueIndex || error.Number == DuplicateKeyInUniqueConstraint)
                {
                    isDuplicate = true;
                }
            }

            return isDuplicate;
        }

        // Builds the key used to remember the StoredAt of a packet whose save is still pending
        private static string BuildPendingKey(string tailNumber, uint sequenceNumber)
        {
            return tailNumber + SharedSettings.PacketFieldSeparator + sequenceNumber.ToString(CultureInfo.InvariantCulture);
        }

        // Gets the StoredAt remembered for a packet whose earlier save ended in DatabaseUnavailableException
        private bool TryGetPendingStoredAt(string pendingKey, out DateTime storedAt)
        {
            lock (pendingStoredAtLock)
            {
                return pendingStoredAt.TryGetValue(pendingKey, out storedAt);
            }
        }

        // Remembers the StoredAt of a packet whose save ended in DatabaseUnavailableException
        internal void SetPendingStoredAt(string tailNumber, uint sequenceNumber, DateTime storedAt)
        {
            SetPendingStoredAt(BuildPendingKey(tailNumber, sequenceNumber), storedAt);
        }

        // Remembers the StoredAt for the given pending key
        private void SetPendingStoredAt(string pendingKey, DateTime storedAt)
        {
            lock (pendingStoredAtLock)
            {
                pendingStoredAt[pendingKey] = storedAt;
            }
        }

        // Forgets the StoredAt for a packet once its save has finished
        private void RemovePendingStoredAt(string pendingKey)
        {
            lock (pendingStoredAtLock)
            {
                pendingStoredAt.Remove(pendingKey);
            }
        }

        // Rebuilds packet text (without checksum) from parsed values when the original text is not available
        internal static string BuildPacketText(string tailNumber, uint sequenceNumber, TelemetryRecord record)
        {
            string data = string.Join(
                ", ",
                record.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                record.Time.ToString("H:mm:ss", CultureInfo.InvariantCulture),
                record.AccelX.ToString("F6", CultureInfo.InvariantCulture),
                record.AccelY.ToString("F6", CultureInfo.InvariantCulture),
                record.AccelZ.ToString("F6", CultureInfo.InvariantCulture),
                record.Weight.ToString("F6", CultureInfo.InvariantCulture),
                record.Altitude.ToString("F6", CultureInfo.InvariantCulture),
                record.Pitch.ToString("F6", CultureInfo.InvariantCulture),
                record.Bank.ToString("F6", CultureInfo.InvariantCulture));

            return tailNumber +
                SharedSettings.PacketFieldSeparator +
                sequenceNumber.ToString(CultureInfo.InvariantCulture) +
                SharedSettings.PacketFieldSeparator +
                data;
        }
    }
}
