// FILE          : TelemetryExporter.cs
// PROJECT       : SENG3020 - FDMS Term Project
// PROGRAMMER    : Ngoc Hai Nguyen
// FIRST VERSION : 2026-12-03
// DESCRIPTION   : Writes telemetry search results to a text file in the same layout as the
//                 aircraft .dat files, with the tail number added at the front. This is the
//                 one place the export layout is defined; the ground terminal's
//                 ITelemetryExporter adapter calls straight into it.

using System.Globalization;
using FDMS.GroundTerminal.Core;

namespace FDMS.GroundTerminal.Data
{
    // NAME    : TelemetryExporter
    // PURPOSE : Exports the TelemetryRow list returned by SqlTelemetryRepository.SearchAsync
    //           to a text file: no header, one line per row, fields separated by ", " and
    //           every value written with six decimals, exactly like the .dat files the
    //           transmitter reads. It has no state, so it is a static class.
    public static class TelemetryExporter
    {
        private const string FIELD_SEPARATOR = ", ";
        private const string DATE_FORMAT = "yyyy-MM-dd";

        // The .dat files write the hour without a leading zero (9:44:03, 19:34:03)
        private const string TIME_FORMAT = "H:mm:ss";

        // Six decimals, matching the .dat files
        private const string VALUE_FORMAT = "F6";

        // METHOD      : Export
        // DESCRIPTION : Writes the rows to the file, replacing any file already at that path. An
        //               empty list writes an empty file, because the layout has no header line.
        // PARAMETERS  : List<TelemetryRow> rows : search results to export
        //               string filePath         : full path of the text file to write
        // RETURNS     : void
        public static void Export(List<TelemetryRow> rows, string filePath)
        {
            if (rows == null)
            {
                throw new ArgumentException("Rows cannot be null.", nameof(rows));
            }

            List<string> lines = new List<string>();

            foreach (TelemetryRow row in rows)
            {
                lines.Add(BuildRowLine(row));
            }

            File.WriteAllLines(filePath, lines);
        }

        // METHOD      : BuildRowLine
        // DESCRIPTION : Builds the line for one row. Every number is written with the invariant
        //               culture, so the decimal point stays a point and never turns into a comma
        //               that would add a field to a comma-separated line.
        // PARAMETERS  : TelemetryRow row : the row to write
        // RETURNS     : string : the line, without a line ending
        private static string BuildRowLine(TelemetryRow row)
        {
            CultureInfo culture = CultureInfo.InvariantCulture;

            return row.TailNumber + FIELD_SEPARATOR
                + row.TelemetryTime.ToString(DATE_FORMAT, culture) + FIELD_SEPARATOR
                + row.TelemetryTime.ToString(TIME_FORMAT, culture) + FIELD_SEPARATOR
                + row.AccelX.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR
                + row.AccelY.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR
                + row.AccelZ.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR
                + row.Weight.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR
                + row.Altitude.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR
                + row.Pitch.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR
                + row.Bank.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR;
        }
    }
}
