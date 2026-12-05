/*
 * FILE          : ObservableObject.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Base class for the ViewModels. It tells WPF when a property changes
 *   so that the controls bound to it redraw.
 */

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace FDMS.GroundTerminal.App.ViewModels
{
    /*
     * NAME    : ObservableObject
     * PURPOSE : Raises PropertyChanged so WPF bindings update when a value changes.
     *           MainViewModel inherits from this class.
     */
    public abstract class ObservableObject : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        /*
         * METHOD      : OnPropertyChanged
         * DESCRIPTION : Tells WPF that one property has a new value.
         * PARAMETERS  : string? propertyName : name of the property (filled in automatically)
         * RETURNS     : void
         */
        protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        /*
         * METHOD      : SetProperty
         * DESCRIPTION : Stores a new value in a field and tells WPF, but only if the
         *               value really changed.
         * PARAMETERS  : ref T field           : the private field behind the property
         *               T value               : the new value
         *               string? propertyName  : name of the property (filled in automatically)
         * RETURNS     : bool : true if the value changed, false if it was the same
         */
        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
        {
            bool isChanged = false;

            if (!EqualityComparer<T>.Default.Equals(field, value))
            {
                field = value;
                OnPropertyChanged(propertyName);
                isChanged = true;
            }

            return isChanged;
        }
    }
}