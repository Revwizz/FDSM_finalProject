/*
 * FILE          : InMemoryTelemetryRepository.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Stand-in database kept in memory. It implements ITelemetryRepository 
 *   so the GUI works before SqlTelemetryRepository is ready
 *   Rows with the same plane time are kept in the order they were saved
 */

using FDMS.Common;
using FDMS.GroundTerminal.Core;

namespace FDMS.GroundTerminal.App.Fakes
{
    /*
     * NAME    : InMemoryTelemetryRepository
     * PURPOSE : Saves and searches telemetry in lists instead of a real database.
     *           Everything is lost when the app closes.
     */
    public class InMemoryTelemetryRepository : ITelemetryRepository
    {
        private const int SEARCH_RESULT_LIMIT = 100;

        private readonly List<TelemetryRow> rows = new List<TelemetryRow>();
        private readonly List<string> errorPackets = new List<string>();
        private readonly object rowsLock = new object();

        /*
         * METHOD      : SaveTelemetryAsync
         * DESCRIPTION : Saves one good packet. Called by TelemetryProcessor.
         * PARAMETERS  : string tailNumber      : the plane's tail number
         *               uint sequenceNumber    : the packet number
         *               TelemetryRecord record : the nine values from the .dat line
         * RETURNS     : Task : already finished
         */
        public Task SaveTelemetryAsync(string tailNumber, uint sequenceNumber, TelemetryRecord record)
        {
            TelemetryRow row = new TelemetryRow(
                tailNumber,
                sequenceNumber,
                record.Date.ToDateTime(record.Time),
                record.AccelX,
                record.AccelY,
                record.AccelZ,
                record.Weight,
                record.Altitude,
                record.Pitch,
                record.Bank,
                DateTime.Now);

            lock (rowsLock)
            {
                rows.Add(row);
            }

            return Task.CompletedTask;
        }

        /*
         * METHOD      : SaveErrorPacketAsync
         * DESCRIPTION : Saves one bad packet exactly as it arrived. Called by TelemetryProcessor.
         * PARAMETERS  : string rawPacket      : the packet text as received
         *               string sourceEndpoint : where it came from (not used here)
         *               string reason         : why it was rejected (not used here)
         * RETURNS     : Task : already finished
         */
        public Task SaveErrorPacketAsync(string rawPacket, string sourceEndpoint, string reason)
        {
            lock (rowsLock)
            {
                errorPackets.Add(rawPacket);
            }

            return Task.CompletedTask;
        }

        /*
         * METHOD      : SearchAsync
         * DESCRIPTION : Finds rows for one plane between two times, oldest first,
         *               up to SEARCH_RESULT_LIMIT rows. Rows with the same plane
         *               time are kept in the order they were saved. The Show filter
         *               is applied the same way SqlTelemetryRepository applies it,
         *               so the fallback behaves like the real database.
         * PARAMETERS  : SearchCriteria criteria : tail number, time range and Show filter
         * RETURNS     : Task<List<TelemetryRow>> : the matching rows
         */
        public Task<List<TelemetryRow>> SearchAsync(SearchCriteria criteria)
        {
            List<TelemetryRow> results = new List<TelemetryRow>();

            lock (rowsLock)
            {
                foreach (TelemetryRow row in rows)
                {
                    if (row.TailNumber == criteria.TailNumber
                        && row.TelemetryTime >= criteria.FromTime
                        && row.TelemetryTime <= criteria.ToTime)
                    {
                        results.Add(ApplyShowFilter(row, criteria.DataType));
                    }
                }
            }

            results.Sort((firstRow, secondRow) =>
            {
                int compareResult = firstRow.TelemetryTime.CompareTo(secondRow.TelemetryTime);

                if (compareResult == 0)
                {
                    compareResult = firstRow.StoredAt.CompareTo(secondRow.StoredAt);
                }

                return compareResult;
            });

            if (results.Count > SEARCH_RESULT_LIMIT)
            {
                results = results.GetRange(0, SEARCH_RESULT_LIMIT);
            }

            return Task.FromResult(results);
        }

        /*
         * METHOD      : ApplyShowFilter
         * DESCRIPTION : Blanks out the half of the row the Show filter didn't ask for, the same
         *               way the G-Force only and Attitude only queries return zeros for the
         *               columns they don't cover. "Both" returns the row untouched.
         * PARAMETERS  : TelemetryRow row : the row that matched the tail number and time range
         *               string dataType  : the Show filter from SearchCriteria.DataType
         * RETURNS     : TelemetryRow : the row to show
         */
        private static TelemetryRow ApplyShowFilter(TelemetryRow row, string dataType)
        {
            TelemetryRow result = row;

            if (SearchDataTypes.IsGForceOnly(dataType))
            {
                result = new TelemetryRow(
                    row.TailNumber,
                    row.PacketSequence,
                    row.TelemetryTime,
                    row.AccelX,
                    row.AccelY,
                    row.AccelZ,
                    row.Weight,
                    0.0,
                    0.0,
                    0.0,
                    row.StoredAt);
            }
            else if (SearchDataTypes.IsAttitudeOnly(dataType))
            {
                result = new TelemetryRow(
                    row.TailNumber,
                    row.PacketSequence,
                    row.TelemetryTime,
                    0.0,
                    0.0,
                    0.0,
                    0.0,
                    row.Altitude,
                    row.Pitch,
                    row.Bank,
                    row.StoredAt);
            }

            return result;
        }

        /*
         * METHOD      : GetTailNumbersAsync
         * DESCRIPTION : Lists every tail number saved so far, for the Search tab's drop-down.
         * PARAMETERS  : none
         * RETURNS     : Task<List<string>> : the tail numbers in alphabetical order
         */
        public Task<List<string>> GetTailNumbersAsync()
        {
            List<string> tailNumbers = new List<string>();

            lock (rowsLock)
            {
                foreach (TelemetryRow row in rows)
                {
                    if (!tailNumbers.Contains(row.TailNumber))
                    {
                        tailNumbers.Add(row.TailNumber);
                    }
                }
            }

            tailNumbers.Sort();

            return Task.FromResult(tailNumbers);
        }
    }
}