// FILE          : TelemetryExporter.cs
// PROJECT       : SENG3020 - FDMS Term Project
// PROGRAMMER    : Ngoc Hai Nguyen
// FIRST VERSION : 2026-12-03
// DESCRIPTION   : Writes telemetry search results to a tab-separated text file.

using FDMS.GroundTerminal.Core;

namespace FDMS.GroundTerminal.Data
{
    // NAME    : TelemetryExporter
    // PURPOSE : Exports the TelemetryRow list returned by SqlTelemetryRepository.SearchAsync
    //           to a text file: one header line, then one tab-separated line per row.
    //           It has no state, so it is a static class.
    public static class TelemetryExporter
    {
        private const string COLUMN_SEPARATOR = "\t";
        private const string DATE_TIME_FORMAT = "yyyy-MM-dd HH:mm:ss";
        private const string HEADER_LINE =
            "TailNumber\tPacketSequence\tTelemetryTime\tAccelX\tAccelY\tAccelZ\t" +
            "Weight\tAltitude\tPitch\tBank\tStoredAt";

        // METHOD      : Export
        // DESCRIPTION : Writes the rows to the file, replacing any file already at that path.
        // PARAMETERS  : List<TelemetryRow> rows : search results to export
        //               string filePath         : full path of the text file to write
        // RETURNS     : void
        public static void Export(List<TelemetryRow> rows, string filePath)
        {
            if (rows == null)
            {
                throw new ArgumentException("Rows cannot be null.", nameof(rows));
            }

            using (StreamWriter writer = new StreamWriter(filePath))
            {
                writer.WriteLine(HEADER_LINE);

                foreach (TelemetryRow row in rows)
                {
                    writer.WriteLine(BuildRowLine(row));
                }
            }
        }

        // METHOD      : BuildRowLine
        // DESCRIPTION : Builds the tab-separated line for one row, in the same column order
        //               as HEADER_LINE.
        // PARAMETERS  : TelemetryRow row : the row to write
        // RETURNS     : string : the line, without a line ending
        private static string BuildRowLine(TelemetryRow row)
        {
            return string.Join(
                COLUMN_SEPARATOR,
                row.TailNumber,
                row.PacketSequence,
                row.TelemetryTime.ToString(DATE_TIME_FORMAT),
                row.AccelX,
                row.AccelY,
                row.AccelZ,
                row.Weight,
                row.Altitude,
                row.Pitch,
                row.Bank,
                row.StoredAt.ToString(DATE_TIME_FORMAT));
        }
    }
}
