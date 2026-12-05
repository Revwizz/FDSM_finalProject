/*
 * FILE          : WpfFileDialogService.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Shows the Windows "Save as" dialog for exporting search results.
 */

using Microsoft.Win32;

namespace FDMS.GroundTerminal.App.Services
{
    /*
     * NAME    : WpfFileDialogService
     * PURPOSE : The real "Save as" dialog used by the running app.
     */
    public class WpfFileDialogService : IFileDialogService
    {
        private const string DEFAULT_EXTENSION = ".txt";
        private const string FILE_FILTER = "Text files (*.txt)|*.txt";

        /*
         * METHOD      : AskSavePath
         * DESCRIPTION : Opens the "Save as" dialog for a text file.
         * PARAMETERS  : string suggestedName : file name shown in the dialog to start with
         * RETURNS     : string? : the chosen path, or null if the user cancelled
         */
        public string? AskSavePath(string suggestedName)
        {
            string? path = null;

            SaveFileDialog dialog = new SaveFileDialog
            {
                FileName = suggestedName,
                DefaultExt = DEFAULT_EXTENSION,
                Filter = FILE_FILTER
            };

            if (dialog.ShowDialog() == true)
            {
                path = dialog.FileName;
            }

            return path;
        }
    }
}