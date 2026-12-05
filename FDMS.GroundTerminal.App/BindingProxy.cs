/*
 * FILE          : BindingProxy.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Standard WPF helper that passes the window's ViewModel to DataGrid
 *   columns, which can't see it on their own. Used to hide the G-Force or
 *   Attitude columns from the "Show" drop-down.
 */

using System.Windows;

namespace FDMS.GroundTerminal.App
{
    /*
     * NAME    : BindingProxy
     * PURPOSE : Holds a reference to the ViewModel in the window's resources.
     */
    public class BindingProxy : Freezable
    {
        public static readonly DependencyProperty DataProperty =
            DependencyProperty.Register(nameof(Data), typeof(object), typeof(BindingProxy));

        // The object being passed along (the ViewModel)
        public object? Data
        {
            get
            {
                return GetValue(DataProperty);
            }
            set
            {
                SetValue(DataProperty, value);
            }
        }

        /*
         * METHOD      : CreateInstanceCore
         * DESCRIPTION : Required by WPF's Freezable class to make a new copy.
         * PARAMETERS  : none
         * RETURNS     : Freezable : a new BindingProxy
         */
        protected override Freezable CreateInstanceCore()
        {
            return new BindingProxy();
        }
    }
}