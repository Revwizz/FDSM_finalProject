/*
 * FILE          : SearchResultRow.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   One row of the search results grid, with the display-only no column
 */

using FDMS.GroundTerminal.Core;

namespace FDMS.GroundTerminal.App.ViewModels
{
    /*
     * NAME    : SearchResultRow
     * PURPOSE : Pairs a saved telemetry row with its position in the results (1, 2, 3...).
     */
    public class SearchResultRow
    {
        private readonly int number;
        private readonly TelemetryRow row;

        // Position in the results, starting at 1
        public int Number
        {
            get
            {
                return number;
            }
        }

        // The saved telemetry row
        public TelemetryRow Row
        {
            get
            {
                return row;
            }
        }

        /*
         * METHOD      : SearchResultRow (constructor)
         * DESCRIPTION : Stores the row and its number.
         * PARAMETERS  : int number       : position in the results, starting at 1
         *               TelemetryRow row : the saved telemetry row
         * RETURNS     : n/a
         */
        public SearchResultRow(int number, TelemetryRow row)
        {
            this.number = number;
            this.row = row;
        }
    }
}