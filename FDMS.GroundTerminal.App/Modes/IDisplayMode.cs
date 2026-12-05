/*
 * FILE          : IDisplayMode.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Interface for the two screen modes, live and search (REQ-FN-040).
 */

using FDMS.GroundTerminal.App.ViewModels;
using FDMS.GroundTerminal.Core;

namespace FDMS.GroundTerminal.App.Modes
{
    /*
     * NAME    : IDisplayMode
     * PURPOSE : What every screen mode has to provide: whether it is live, the
     *           banner text, and what to do with a new good packet.
     */
    public interface IDisplayMode
    {
        // true for live mode, false for search mode
        bool IsLive { get; }

        // Banner text, so the mode isn't shown by colour alone (REQ-GUI-020)
        string BannerText { get; }

        /*
         * METHOD      : OnPacketProcessed
         * DESCRIPTION : Decides what the screen does with a good packet in this mode.
         * PARAMETERS  : MainViewModel viewModel : the screen's ViewModel
         *               TelemetryRow row        : the packet that was just saved
         * RETURNS     : void
         */
        void OnPacketProcessed(MainViewModel viewModel, TelemetryRow row);
    }
}