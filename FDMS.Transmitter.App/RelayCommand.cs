/*
 * FILE          : RelayCommand.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-04
 * DESCRIPTION   :
 *   A small helper that lets a WPF button call a method in the ViewModel (MVVM pattern)
 *   The button binds to a RelayCommand instead of having a click handler in the window code.
 */

using System.Windows.Input;

namespace FDMS.Transmitter.App
{
    public class RelayCommand : ICommand
    {

        // The method to run when the button is clicked
        private readonly Action execute;

        // The method that says if the button is enabled (null = always enabled)
        private readonly Func<bool>? canExecute;

        // Event that WPF listens to, so it knows when to re-check if the button is enabled
        public event EventHandler? CanExecuteChanged;

        //
        // FUNCTION    : RelayCommand 
        // DESCRIPTION : Stores the method to run and the method that decides if it can run.
        // PARAMETERS  : Action execute - method to run when the button is clicked
        //               Func<bool>? canExecute - method that returns true if the button is enabled
        // RETURNS     : None
        //
        public RelayCommand(Action execute, Func<bool>? canExecute = null)
        {
            this.execute = execute;
            this.canExecute = canExecute;
        }

        //
        // FUNCTION    : CanExecute
        // DESCRIPTION : Called by WPF to decide if the button is enabled.
        // PARAMETERS  : object? parameter - not used
        // RETURNS     : bool - true if the button is enabled
        //
        public bool CanExecute(object? parameter)
        {
            bool isEnabled = true;

            if (canExecute != null)
            {
                isEnabled = canExecute();
            }

            return isEnabled;
        }

        //
        // FUNCTION    : Execute
        // DESCRIPTION : Called by WPF when the button is clicked.
        // PARAMETERS  : object? parameter - not used
        // RETURNS     : None
        //
        public void Execute(object? parameter)
        {
            execute();
        }

        //
        // FUNCTION    : RaiseCanExecuteChanged
        // DESCRIPTION : Tells WPF to check again if the button should be enabled, based on after sending starts or stops.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        public void RaiseCanExecuteChanged()
        {
            if (CanExecuteChanged != null)
            {
                CanExecuteChanged(this, EventArgs.Empty);
            }
        }
    }
}
