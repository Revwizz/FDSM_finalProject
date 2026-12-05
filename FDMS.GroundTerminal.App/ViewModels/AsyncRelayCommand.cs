/*
 * FILE          : AsyncRelayCommand.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Command class for buttons that run async work (the search). The button
 *   is disabled while the work runs so it can't be clicked twice.
 */

using System.Windows.Input;

namespace FDMS.GroundTerminal.App.ViewModels
{
    /*
     * NAME    : AsyncRelayCommand
     * PURPOSE : Runs an async method from a button and greys the button out while it runs.
     */
    public class AsyncRelayCommand : ICommand
    {
        private readonly Func<Task> execute;
        private bool isRunning = false;

        public event EventHandler? CanExecuteChanged;

        /*
         * METHOD      : AsyncRelayCommand (constructor)
         * DESCRIPTION : Stores the async method to run when the button is clicked.
         * PARAMETERS  : Func<Task> execute : the async method to run
         * RETURNS     : n/a
         */
        public AsyncRelayCommand(Func<Task> execute)
        {
            this.execute = execute;
        }

        /*
         * METHOD      : CanExecute
         * DESCRIPTION : Tells WPF whether the button is enabled.
         * PARAMETERS  : object? parameter : not used
         * RETURNS     : bool : false while the work is running
         */
        public bool CanExecute(object? parameter)
        {
            return !isRunning;
        }

        /*
         * METHOD      : Execute
         * DESCRIPTION : Runs the async method, disabling the button until it finishes.
         *               async void is allowed here because WPF calls it and the
         *               work catches its own errors.
         * PARAMETERS  : object? parameter : not used
         * RETURNS     : void
         */
        public async void Execute(object? parameter)
        {
            isRunning = true;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);

            try
            {
                await execute();
            }
            finally
            {
                isRunning = false;
                CanExecuteChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /*
         * METHOD      : ExecuteAsync
         * DESCRIPTION : Runs the async method so unit tests can wait for it to finish.
         * PARAMETERS  : none
         * RETURNS     : Task : finishes when the work is done
         */
        public Task ExecuteAsync()
        {
            return execute();
        }
    }
}