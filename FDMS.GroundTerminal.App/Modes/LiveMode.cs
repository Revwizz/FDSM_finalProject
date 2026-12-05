/*
 * FILE          : LiveMode.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Live mode: new packets show on screen as they arrive (REQ-GUI-001).
 */

using FDMS.GroundTerminal.App.ViewModels;
using FDMS.GroundTerminal.Core;

namespace FDMS.GroundTerminal.App.Modes
{
    /*
     * NAME    : LiveMode
     * PURPOSE : Adds every new good packet to the live grids.
     */
    public class LiveMode : IDisplayMode
    {
        private const string BANNER_TEXT = "LIVE MODE: ON – new data is showing as it arrives";

        // Live mode is always live
        public bool IsLive
        {
            get
            {
                return true;
            }
        }

        // Text shown in the green banner
        public string BannerText
        {
            get
            {
                return BANNER_TEXT;
            }
        }

        /*
         * METHOD      : OnPacketProcessed
         * DESCRIPTION : Adds the new packet to the live grids.
         * PARAMETERS  : MainViewModel viewModel : the screen's ViewModel
         *               TelemetryRow row        : the packet that was just saved
         * RETURNS     : void
         */
        public void OnPacketProcessed(MainViewModel viewModel, TelemetryRow row)
        {
            viewModel.AddLiveRow(row);
        }
    }
}