/*
 * FILE          : ITelemetryExporter.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Interface for saving search results to a plain text file (GOL-FN-060).
 */

using FDMS.GroundTerminal.Core;

namespace FDMS.GroundTerminal.App.Services
{
    /*
     * NAME    : ITelemetryExporter
     * PURPOSE : Writes telemetry rows to a text file.
     */
    public interface ITelemetryExporter
    {
        /*
         * METHOD      : Export
         * DESCRIPTION : Writes the rows to a text file.
         * PARAMETERS  : string path             : where to save the file
         *               List<TelemetryRow> rows : the rows to write
         * RETURNS     : void
         */
        void Export(string path, List<TelemetryRow> rows);
    }
}