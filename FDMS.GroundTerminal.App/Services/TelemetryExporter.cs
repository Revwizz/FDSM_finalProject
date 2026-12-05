/*
 * FILE          : TelemetryExporter.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Adapter that lets MainViewModel export through ITelemetryExporter. The layout
 *   itself lives in FDMS.GroundTerminal.Data.TelemetryExporter, so the file the
 *   Export button writes and the file the exporter tests check are always the same.
 */

using FDMS.GroundTerminal.Core;

namespace FDMS.GroundTerminal.App.Services
{
    /*
     * NAME    : TelemetryExporter
     * PURPOSE : Hands the search results to the data layer's exporter.
     */
    public class TelemetryExporter : ITelemetryExporter
    {
        /*
         * METHOD      : Export
         * DESCRIPTION : Writes the rows in the .dat layout, with the tail number first.
         * PARAMETERS  : string path             : where to save the file
         *               List<TelemetryRow> rows : the rows to write
         * RETURNS     : void
         */
        public void Export(string path, List<TelemetryRow> rows)
        {
            FDMS.GroundTerminal.Data.TelemetryExporter.Export(rows, path);
        }
    }
}
