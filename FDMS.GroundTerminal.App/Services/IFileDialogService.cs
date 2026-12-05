/*
 * FILE          : IFileDialogService.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Interface for the "Save as" dialog, so the ViewModel never opens a
 *   window itself and can be unit tested.
 */

namespace FDMS.GroundTerminal.App.Services
{
    /*
     * NAME    : IFileDialogService
     * PURPOSE : Asks the user where to save a file.
     */
    public interface IFileDialogService
    {
        /*
         * METHOD      : AskSavePath
         * DESCRIPTION : Asks the user for a file name to save to.
         * PARAMETERS  : string suggestedName : file name shown in the dialog to start with
         * RETURNS     : string? : the chosen path, or null if the user cancelled
         */
        string? AskSavePath(string suggestedName);
    }
}