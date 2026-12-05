/*
 * FILE          : TransmitterViewModel.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-04
 * DESCRIPTION   :
 *   The logic behind the transmitter window (MVVM pattern).
 *   Checks what the user entered, exposes Browse/Start/Stop commands, and holds the values the window shows status, tail number, progress and last packets.
 */
using FDMS.Transmitter.Core;
using Microsoft.Win32;
using System.ComponentModel;
using System.IO;

namespace FDMS.Transmitter.App
{
    public class TransmitterViewModel : INotifyPropertyChanged
    {
        // How many sent packets to keep in the Last packets sent list
        private const int MAX_RECENT_PACKETS = 10;

        // Tail number column is VARCHAR(10) in the database
        private const int MAX_TAIL_NUMBER_LENGTH = 10;

        // The service that does the actual sending
        private readonly TransmissionService service;

        // Private fields behind the properties that window binds to
        private string filePath = string.Empty;
        private string tailNumber = "-";
        private string ipAddress = string.Empty;
        private string portText = string.Empty;
        private string statusText = "Disconnected";
        private int totalLines = 0;
        private int linesProcessed = 0;
        private int packetsSent = 0;
        private int errorCount = 0;
        private bool isFileLoaded = false;
        private bool isSending = false;

        // The last few packets exactly as they were sent, newest first
        private List<string> recentPacketList = new List<string>();
        private string recentPacketsText = string.Empty;

        // Event that WPF listens to, so the window updates when a property changes
        public event PropertyChangedEventHandler? PropertyChanged;

        // Commands the buttons bind to
        public RelayCommand BrowseCommand { get; }
        public RelayCommand StartCommand { get; }
        public RelayCommand StopCommand { get; }

        // Properties the window binds to
        public string FilePath
        {
            get { return filePath; }
            set { filePath = value; OnPropertyChanged(nameof(FilePath)); }
        }

        public string TailNumber
        {
            get { return tailNumber; }
            set { tailNumber = value; OnPropertyChanged(nameof(TailNumber)); }
        }

        public string IpAddress
        {
            get { return ipAddress; }
            set { ipAddress = value; OnPropertyChanged(nameof(IpAddress)); }
        }

        public string PortText
        {
            get { return portText; }
            set { portText = value; OnPropertyChanged(nameof(PortText)); }
        }

        public string StatusText
        {
            get { return statusText; }
            set { statusText = value; OnPropertyChanged(nameof(StatusText)); }
        }

        public int TotalLines
        {
            get { return totalLines; }
            set { totalLines = value; OnPropertyChanged(nameof(TotalLines)); OnPropertyChanged(nameof(ProgressMaximum)); }
        }
        public int ProgressMaximum
        {
            get
            {
                int maximum = 1;

                if(totalLines > 0)
                {
                    maximum = totalLines;
                }

                return maximum;
            }
        }
        public int LinesProcessed
        {
            get { return linesProcessed; }
            set { linesProcessed = value; OnPropertyChanged(nameof(LinesProcessed)); }
        }

        public int PacketsSent
        {
            get { return packetsSent; }
            set { packetsSent = value; OnPropertyChanged(nameof(PacketsSent)); }
        }

        public int ErrorCount
        {
            get { return errorCount; }
            set { errorCount = value; OnPropertyChanged(nameof(ErrorCount)); }
        }

        // The last packets as one text, one packet per line (shown in a read-only TextBox)
        public string RecentPacketsText
        {
            get { return recentPacketsText; }
            set { recentPacketsText = value; OnPropertyChanged(nameof(RecentPacketsText)); }
        }

        //
        // FUNCTION    : TransmitterViewModel 
        // DESCRIPTION : Stores the service, sets the default IP and port, creates the button commands and listens for sent packets.
        // PARAMETERS  : TransmissionService service - does the sending
        //               string defaultIpAddress - ground terminal IP from appsettings.json
        //               int defaultPort - ground terminal port from appsettings.json
        // RETURNS     : None
        //
        public TransmitterViewModel(TransmissionService service, string defaultIpAddress, int defaultPort)
        {
            this.service = service;
            this.ipAddress = defaultIpAddress;
            this.portText = defaultPort.ToString();

            BrowseCommand = new RelayCommand(Browse, CanBrowse);
            StartCommand = new RelayCommand(Start, CanStart);
            StopCommand = new RelayCommand(Stop, CanStop);

            // Observer pattern: the service tells us each time a packet is sent
            service.PacketSent += OnPacketSent;
        }

        //
        // FUNCTION    : Browse
        // DESCRIPTION : Opens a file dialog so the user can pick a .dat telemetry file.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        private void Browse()
        {
            OpenFileDialog dialog = new OpenFileDialog();
            dialog.Filter = "Telemetry files (*.dat)|*.dat|All files (*.*)|*.*";

            if (dialog.ShowDialog() == true)
            {
                LoadFile(dialog.FileName);
            }
        }

        //
        // FUNCTION    : LoadFile
        // DESCRIPTION : Checks the chosen file and gets it ready as a new flight (TC-04, TC-05).
        // PARAMETERS  : string path - full path of the chosen .dat file
        // RETURNS     : None
        //
        private void LoadFile(string path)
        {
            isFileLoaded = false;
            FilePath = path;
            TailNumber = "-";
            TotalLines = 0;

            FileTelemetrySource? source = null;

            try
            {
                source = new FileTelemetrySource(path);
            }
            catch (FileNotFoundException)
            {
                StatusText = "File not found.";
            }

            if (source != null)
            {
                string tail = source.TailNumber;

                if (tail.Length == 0 || tail.Length > MAX_TAIL_NUMBER_LENGTH || tail.Contains(';'))
                {
                    StatusText = $"Tail number from file name must be 1 to {MAX_TAIL_NUMBER_LENGTH} characters with no ';'.";
                }
                else if (!source.TryCountLines(out int lineCount))
                {
                    StatusText = "Cannot read the file.";
                }
                else if (lineCount == 0)
                {
                    StatusText = "The file is empty - nothing to send.";
                }
                else
                {
                    service.LoadSource(source);

                    TailNumber = tail;
                    TotalLines = lineCount;
                    ResetCounters();
                    recentPacketList.Clear();
                    RecentPacketsText = string.Empty;

                    isFileLoaded = true;
                    StatusText = "Ready - press Start";
                }
            }

            UpdateButtons();
        }

        //
        // FUNCTION    : Start
        // DESCRIPTION : Checks the IP and port, then starts sending. Waits (without freezing
        //               the window) until sending stops, then shows the final status.
        //               It is async void because WPF commands cannot wait for a Task.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        private async void Start()
        {
            bool isPortValid = int.TryParse(PortText, out int port) && port >= 1 && port <= 65535;

            if (string.IsNullOrWhiteSpace(IpAddress))
            {
                StatusText = "Please enter the ground terminal IP address.";
            }
            else if (!isPortValid)
            {
                StatusText = "Port must be a number between 1 and 65535.";
            }
            else
            {
                isSending = true;
                UpdateButtons();
                StatusText = $"Connecting to {IpAddress}:{port}...";

                try
                {
                    await service.StartAsync(IpAddress.Trim(), port);
                    StatusText = service.StatusText;
                }
                catch (Exception ex)
                {
                    // Safety net so an unexpected error never crashes the window
                    StatusText = $"Error: {ex.Message}";
                }

                isSending = false;
                UpdateCounters();
                UpdateButtons();
            }
        }

        //
        // FUNCTION    : Stop
        // DESCRIPTION : Stops sending. The next Start continues the same flight.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        private void Stop()
        {
            service.Stop();
            StatusText = service.StatusText;
        }

        //
        // FUNCTION    : OnPacketSent
        // DESCRIPTION : Runs every time the service sends a packet; updates the screen.
        // PARAMETERS  : string packet - the packet exactly as it was sent
        // RETURNS     : None
        //
        private void OnPacketSent(string packet)
        {
            recentPacketList.Insert(0, packet);

            if (recentPacketList.Count > MAX_RECENT_PACKETS)
            {
                recentPacketList.RemoveAt(recentPacketList.Count - 1);
            }

            RecentPacketsText = string.Join("\n", recentPacketList);

            StatusText = service.StatusText;
            UpdateCounters();
        }

        //
        // FUNCTION    : UpdateCounters
        // DESCRIPTION : Copies the counters from the service so the window shows them.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        private void UpdateCounters()
        {
            PacketsSent = service.PacketsSent;
            ErrorCount = service.ErrorCount;
            LinesProcessed = service.PacketsSent + service.ErrorCount;
        }

        //
        // FUNCTION    : ResetCounters
        // DESCRIPTION : Sets the counters on screen back to 0 for a new flight.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        private void ResetCounters()
        {
            PacketsSent = 0;
            ErrorCount = 0;
            LinesProcessed = 0;
        }

        //
        // FUNCTION    : UpdateButtons
        // DESCRIPTION : Tells WPF to check again which buttons should be enabled.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        private void UpdateButtons()
        {
            BrowseCommand.RaiseCanExecuteChanged();
            StartCommand.RaiseCanExecuteChanged();
            StopCommand.RaiseCanExecuteChanged();
        }

        // Browse is only allowed while not sending
        private bool CanBrowse()
        {
            return !isSending;
        }

        // Start is only allowed when a file is loaded and we are not already sending
        private bool CanStart()
        {
            return isFileLoaded && !isSending;
        }

        // Stop is only allowed while sending
        private bool CanStop()
        {
            return isSending;
        }

        //
        // FUNCTION    : OnPropertyChanged
        // DESCRIPTION : Tells WPF that a property changed so the window shows the new value.
        // PARAMETERS  : string propertyName - name of the property that changed
        // RETURNS     : None
        //
        private void OnPropertyChanged(string propertyName)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
            }
        }

    }
}
