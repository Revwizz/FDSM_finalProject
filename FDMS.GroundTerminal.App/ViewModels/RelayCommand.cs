/*
 * FILE          : RelayCommand.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Command class that lets a WPF button run a ViewModel method without
 *   any click-handler code in the window (MVVM).
 */

using System.Windows.Input;

namespace FDMS.GroundTerminal.App.ViewModels
{
    /*
     * NAME    : RelayCommand
     * PURPOSE : Wraps a method so a button's Command can run it. Always enabled.
     */
    public class RelayCommand : ICommand
    {
        private readonly Action execute;

        /*
         * EVENT       : CanExecuteChanged
         * DESCRIPTION : WPF listens to this to know when to re-check CanExecute. It is
         *               passed on to CommandManager.RequerySuggested, which WPF raises
         *               by itself after user input, so the event is always used.
         */
        public event EventHandler? CanExecuteChanged
        {
            add
            {
                CommandManager.RequerySuggested += value;
            }
            remove
            {
                CommandManager.RequerySuggested -= value;
            }
        }

        /*
         * METHOD      : RelayCommand (constructor)
         * DESCRIPTION : Stores the method to run when the button is clicked.
         * PARAMETERS  : Action execute : the method to run
         * RETURNS     : n/a
         */
        public RelayCommand(Action execute)
        {
            this.execute = execute;
        }

        /*
         * METHOD      : CanExecute
         * DESCRIPTION : Tells WPF whether the button is enabled.
         * PARAMETERS  : object? parameter : not used
         * RETURNS     : bool : always true
         */
        public bool CanExecute(object? parameter)
        {
            return true;
        }

        /*
         * METHOD      : Execute
         * DESCRIPTION : Runs the stored method. WPF calls this on a click.
         * PARAMETERS  : object? parameter : not used
         * RETURNS     : void
         */
        public void Execute(object? parameter)
        {
            execute();
        }
    }
}