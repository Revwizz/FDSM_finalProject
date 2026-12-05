/*
 * FILE          : MainWindow.xaml.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Code-behind for the ground terminal window. Everything on the window is
 *   bound to MainViewModel, so the only job here is to connect them.
 */

using System.Windows;
using FDMS.GroundTerminal.App.ViewModels;

namespace FDMS.GroundTerminal.App
{
    /*
     * NAME    : MainWindow
     * PURPOSE : The ground terminal's main window (Live Data and Search tabs).
     */
    public partial class MainWindow : Window
    {
        /*
         * METHOD      : MainWindow (constructor)
         * DESCRIPTION : Builds the window from the XAML and makes the ViewModel its
         *               DataContext, which every {Binding} reads from.
         * PARAMETERS  : MainViewModel viewModel : the window's ViewModel
         * RETURNS     : n/a
         */
        public MainWindow(MainViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
        }
    }
}