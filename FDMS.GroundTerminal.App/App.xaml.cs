/*
 * FILE          : App.xaml.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Start-up for the ground terminal. Creates every object,
 *   hands each one what it needs through its constructor (dependency
 *   injection), connects the processor's event to the screen, and starts
 *   the listener and processor in the background. Uses the SQL database
 *   when a connection string is set in user secrets.
 */

using System.Net.Sockets;
using System.Threading.Channels;
using System.Windows;
using System.Windows.Threading;
using FDMS.Common;
using FDMS.GroundTerminal.App.Fakes;
using FDMS.GroundTerminal.App.Services;
using FDMS.GroundTerminal.App.ViewModels;
using FDMS.GroundTerminal.Core;
using Microsoft.Extensions.Configuration;

namespace FDMS.GroundTerminal.App
{
    /*
     * NAME    : App
     * PURPOSE : Creates and connects the ground terminal's parts and opens the window.
     */
    public partial class App : Application
    {
        private const int STATISTICS_REFRESH_SECONDS = 1;
        private const string APP_TITLE = "FDMS Ground Terminal";
        private const string USER_SECRETS_ID = "fdms-ground-terminal-data";
        private const string CONNECTION_STRING_NAME = "FDMS";

        private Channel<ReceivedTelemetry>? packetChannel;
        private TelemetryListener? listener;
        private DispatcherTimer? statisticsTimer;

        /*
         * METHOD      : OnStartup
         * DESCRIPTION : Runs once when the app starts. Builds every object, subscribes
         *               to the processor's event (Observer), starts the counter timer,
         *               shows the window, then starts the processor and listener on
         *               background threads.
         * PARAMETERS  : StartupEventArgs e : start-up information from WPF
         * RETURNS     : void
         */
        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Shared objects
            packetChannel = Channel.CreateUnbounded<ReceivedTelemetry>();
            SessionStatistics statistics = new SessionStatistics();
            IChecksumCalculator checksumCalculator = new ChecksumCalculator();

            // Real database if a connection string is set, otherwise the in-memory one
            ITelemetryRepository repository = CreateRepository();

            // listener and processor, and the ViewModel
            listener = new TelemetryListener(SharedSettings.DefaultPort, packetChannel, statistics, checksumCalculator);
            TelemetryProcessor processor = new TelemetryProcessor(repository, statistics, packetChannel);
            MainViewModel viewModel = new MainViewModel(repository, statistics, new TelemetryExporter(), new WpfFileDialogService());

            // each good packet goes to the ViewModel on the UI thread
            processor.TelemetryProcessed += (packet, record) =>
            {
                Dispatcher.InvokeAsync(() => viewModel.AddPacket(packet, record));
            };

            // Refresh the bottom bar every second
            statisticsTimer = new DispatcherTimer();
            statisticsTimer.Interval = TimeSpan.FromSeconds(STATISTICS_REFRESH_SECONDS);
            statisticsTimer.Tick += (sender, args) => viewModel.RefreshStatistics();
            statisticsTimer.Start();

            // Show the window then start the background work
            MainWindow window = new MainWindow(viewModel);
            window.Show();

            _ = Task.Run(() => processor.ProcessPacketsAsync());

            /* Start listening before loading the tail numbers. InitializeAsync goes to the
               database, which can take MAX_ATTEMPTS x DEFAULT_CONNECT_TIMEOUT_SECONDS when the
               database is asleep or unreachable. Waiting for it would leave the port closed that
               whole time, so the window would look normal while transmitters were refused.
               InitializeAsync reports its own failures through SearchMessage, so it is safe to
               let it finish on its own and fill the drop-down when it is done. */
            _ = viewModel.InitializeAsync();
            await StartListenerAsync();
        }

        /*
         * METHOD      : CreateRepository
         * DESCRIPTION : Reads the connection string from user secrets. If one is set,
         *               returns Chris's SQL repository. If not, warns the user and
         *               returns the in-memory repository so the app still runs.
         * PARAMETERS  : none
         * RETURNS     : ITelemetryRepository : the repository the app will use
         */
        private ITelemetryRepository CreateRepository()
        {
            ITelemetryRepository repository;

            IConfiguration configuration = new ConfigurationBuilder()
                .AddUserSecrets(USER_SECRETS_ID)
                .Build();
            string? connectionString = configuration.GetConnectionString(CONNECTION_STRING_NAME);

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                MessageBox.Show("No database connection string was found in user secrets, so data will only be kept in memory.\n\nSee the README to set it up.",
                    APP_TITLE, MessageBoxButton.OK, MessageBoxImage.Warning);
                repository = new InMemoryTelemetryRepository();
            }
            else
            {
                repository = new FDMS.GroundTerminal.Data.SqlTelemetryRepository(connectionString);
            }

            return repository;
        }

        /*
         * METHOD      : StartListenerAsync
         * DESCRIPTION : Listens for transmitters until the app closes. Shows a message
         *               if the port is already in use.
         * PARAMETERS  : none
         * RETURNS     : Task : finishes when listening stops
         */
        private async Task StartListenerAsync()
        {
            try
            {
                await Task.Run(() => listener!.StartListeningAsync());
            }
            catch (SocketException ex)
            {
                MessageBox.Show("Couldn't listen on port " + SharedSettings.DefaultPort + ": " + ex.Message,
                    APP_TITLE, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /*
         * METHOD      : OnExit
         * DESCRIPTION : Runs when the app closes. Stops the timer and the listener and
         *               closes the packet queue.
         * PARAMETERS  : ExitEventArgs e : exit information from WPF
         * RETURNS     : void
         */
        protected override void OnExit(ExitEventArgs e)
        {
            statisticsTimer?.Stop();
            listener?.StopListening();
            packetChannel?.Writer.TryComplete();
            base.OnExit(e);
        }
    }
}