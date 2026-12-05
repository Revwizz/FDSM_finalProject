/*
 * FILE          : SearchMode.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Search mode: new packets are not shown, but they are still saved and
 *   counted in the background (REQ-GUI-010, REQ-FN-030, TC-24).
 */

using FDMS.GroundTerminal.App.ViewModels;
using FDMS.GroundTerminal.Core;

namespace FDMS.GroundTerminal.App.Modes
{
    /*
     * NAME    : SearchMode
     * PURPOSE : Ignores new packets on screen while the user looks at search results.
     */
    public class SearchMode : IDisplayMode
    {
        private const string BANNER_TEXT = "LIVE MODE: OFF – showing search results";

        // Search mode is never live
        public bool IsLive
        {
            get
            {
                return false;
            }
        }

        // Text shown in the orange banner
        public string BannerText
        {
            get
            {
                return BANNER_TEXT;
            }
        }

        /*
         * METHOD      : OnPacketProcessed
         * DESCRIPTION : Does nothing on screen. Donggyu's processor has already saved
         *               and counted the packet, so no data is lost.
         * PARAMETERS  : MainViewModel viewModel : the screen's ViewModel (not used)
         *               TelemetryRow row        : the packet that was just saved (not used)
         * RETURNS     : void
         */
        public void OnPacketProcessed(MainViewModel viewModel, TelemetryRow row)
        {
            // Nothing to show
        }
    }
}