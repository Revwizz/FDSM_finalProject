/*
 * FILE          : App.xaml.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-04
 * DESCRIPTION   :
 *   Start-up of the transmitter app. Reads the settings, creates the objects and connects them together and opens the window.
 */
using FDMS.Transmitter.Core;
using System.IO;
using System.Windows;

namespace FDMS.Transmitter.App
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        //
        // FUNCTION    : App_Startup
        // DESCRIPTION : Runs once when the app starts. Builds the objects in order
        //               (sender -> service -> view model) and shows the window.
        // PARAMETERS  : object sender - the app
        //               StartupEventArgs e - start-up information from WPF
        // RETURNS     : None
        //
        private void App_Startup(object sender, StartupEventArgs e)
        {
            string settingsPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            TransmitterSettings settings = TransmitterSettings.Load(settingsPath);

            TcpPacketSender packetSender = new TcpPacketSender();
            TransmissionService service = new TransmissionService(packetSender, settings.FaultInjectionEveryN);
            TransmitterViewModel viewModel = new TransmitterViewModel(service, settings.ServerIp, settings.Port);

            MainWindow window = new MainWindow();
            window.DataContext = viewModel;

            if (!string.IsNullOrEmpty(settings.LoadWarning))
            {
                viewModel.StatusText = settings.LoadWarning;
            }

            window.Show();
        }
    }

}
