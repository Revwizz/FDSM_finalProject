/*
 * FILE          : TelemetryExporter.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Exports search results in the same layout as the .dat files, with the
 *   tail number added at the front, this is a working first version.
 */

using System.Globalization;
using System.IO;
using FDMS.GroundTerminal.Core;

namespace FDMS.GroundTerminal.App.Services
{
    /*
     * NAME    : TelemetryExporter
     * PURPOSE : Writes one line per telemetry row to a text file.
     */
    public class TelemetryExporter : ITelemetryExporter
    {
        private const string FIELD_SEPARATOR = ", ";
        private const string DATE_FORMAT = "yyyy-MM-dd";
        private const string TIME_FORMAT = "H:mm:ss";
        private const string VALUE_FORMAT = "F6";        // 6 decimal places, like the .dat files

        /*
         * METHOD      : Export
         * DESCRIPTION : Writes each row as "tail, date, time, nine values, " to the file.
         * PARAMETERS  : string path             : where to save the file
         *               List<TelemetryRow> rows : the rows to write
         * RETURNS     : void
         */
        public void Export(string path, List<TelemetryRow> rows)
        {
            CultureInfo culture = CultureInfo.InvariantCulture;
            List<string> lines = new List<string>();

            foreach (TelemetryRow row in rows)
            {
                string line = row.TailNumber + FIELD_SEPARATOR
                    + row.TelemetryTime.ToString(DATE_FORMAT, culture) + FIELD_SEPARATOR
                    + row.TelemetryTime.ToString(TIME_FORMAT, culture) + FIELD_SEPARATOR
                    + row.AccelX.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR
                    + row.AccelY.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR
                    + row.AccelZ.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR
                    + row.Weight.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR
                    + row.Altitude.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR
                    + row.Pitch.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR
                    + row.Bank.ToString(VALUE_FORMAT, culture) + FIELD_SEPARATOR;

                lines.Add(line);
            }

            File.WriteAllLines(path, lines);
        }
    }
}