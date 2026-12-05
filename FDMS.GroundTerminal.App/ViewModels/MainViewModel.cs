/*
 * FILE          : MainViewModel.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Presentation logic behind the ground terminal window:
 *   the live grids, the mode banner, the bottom bar counters, and the search
 *   and export. It never touches WPF controls, so it can be unit tested.
 */

using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using FDMS.Common;
using FDMS.GroundTerminal.App.Modes;
using FDMS.GroundTerminal.App.Services;
using FDMS.GroundTerminal.Core;

namespace FDMS.GroundTerminal.App.ViewModels
{
    /*
     * NAME    : MainViewModel
     * PURPOSE : Holds everything MainWindow shows and runs everything its buttons do.
     */
    public class MainViewModel : ObservableObject
    {
        public const int MAX_LIVE_ROWS = 500;
        public const int SEARCH_RESULT_LIMIT = 100;
        public const string ALL_PLANES = "All planes";
        // The repositories read the same three values from SearchCriteria.DataType, so they are
        // defined once in FDMS.GroundTerminal.Core and reused here
        public const string SHOW_BOTH = SearchDataTypes.BOTH;
        public const string SHOW_GFORCE = SearchDataTypes.GFORCE;
        public const string SHOW_ATTITUDE = SearchDataTypes.ATTITUDE;
        private const int LIVE_TAB = 0;
        private const int SEARCH_TAB = 1;
        private const string CONNECTED_TEXT = "Database: Connected";
        private const string DISCONNECTED_TEXT = "Database: Disconnected";

        private static readonly string[] TIME_FORMATS = { "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd H:mm:ss" };

        private readonly IDisplayMode liveMode = new LiveMode();
        private readonly IDisplayMode searchMode = new SearchMode();
        private readonly ITelemetryRepository repository;
        private readonly SessionStatistics statistics;
        private readonly ITelemetryExporter exporter;
        private readonly IFileDialogService fileDialogs;

        private IDisplayMode currentMode;
        private string selectedPlaneFilter = ALL_PLANES;
        private int packetsReceived = 0;
        private int goodPackets = 0;
        private int badPackets = 0;
        private bool isDatabaseConnected = true;
        private string? selectedTailNumber = null;
        private string fromText = string.Empty;
        private string toText = string.Empty;
        private string showSelection = SHOW_BOTH;
        private bool showGForceColumns = true;
        private bool showAttitudeColumns = true;
        private string searchMessage = string.Empty;

        /*
         * METHOD      : MainViewModel (constructor)
         * DESCRIPTION : Receives everything it needs (dependency injection, M1 Table 8),
         *               starts in live mode, and creates the button commands.
         * PARAMETERS  : ITelemetryRepository repository : database to search (real or fake)
         *               SessionStatistics statistics    : Donggyu's packet counters
         *               ITelemetryExporter exporter     : writes search results to a file
         *               IFileDialogService fileDialogs  : asks where to save the export
         * RETURNS     : n/a
         */
        public MainViewModel(ITelemetryRepository repository, SessionStatistics statistics,
            ITelemetryExporter exporter, IFileDialogService fileDialogs)
        {
            this.repository = repository;
            this.statistics = statistics;
            this.exporter = exporter;
            this.fileDialogs = fileDialogs;
            currentMode = liveMode;

            PauseLiveCommand = new RelayCommand(() => SetMode(searchMode));
            ReturnToLiveCommand = new RelayCommand(() => SetMode(liveMode));
            ClearCommand = new RelayCommand(ClearLiveRows);
            SearchCommand = new AsyncRelayCommand(SearchAsync);
            ResetCommand = new RelayCommand(ResetSearch);
            ExportCommand = new RelayCommand(Export);
        }

        /*
         * PROPERTY    : IsLive
         * DESCRIPTION : Tells the window whether the screen is in live mode. The banner
         *               colour and the "Go back to live" button depend on it.
         * PARAMETERS  : none (read-only)
         * RETURNS     : bool : true in live mode, false in search mode
         */
        public bool IsLive
        {
            get
            {
                return currentMode.IsLive;
            }
        }

        /*
         * PROPERTY    : BannerText
         * DESCRIPTION : Text shown in the banner at the top of the window, so the mode
         *               is shown in words and not only by colour (REQ-GUI-020).
         * PARAMETERS  : none (read-only)
         * RETURNS     : string : the current mode's banner text
         */
        public string BannerText
        {
            get
            {
                return currentMode.BannerText;
            }
        }

        /*
         * PROPERTY    : SelectedTabIndex
         * DESCRIPTION : The tab shown in the window. Changing the tab changes the mode:
         *               the Live Data tab is live mode, the Search tab is search mode.
         * PARAMETERS  : int value : the tab the user picked (LIVE_TAB or SEARCH_TAB)
         * RETURNS     : int : LIVE_TAB in live mode, SEARCH_TAB in search mode
         */
        public int SelectedTabIndex
        {
            get
            {
                return IsLive ? LIVE_TAB : SEARCH_TAB;
            }
            set
            {
                SetMode(value == LIVE_TAB ? liveMode : searchMode);
            }
        }

        /*
         * PROPERTY    : PauseLiveCommand
         * DESCRIPTION : Command for the "Pause live mode" button. Switches to search mode.
         * PARAMETERS  : none (read-only)
         * RETURNS     : RelayCommand : the button's command
         */
        public RelayCommand PauseLiveCommand { get; }

        /*
         * PROPERTY    : ReturnToLiveCommand
         * DESCRIPTION : Command for the "Go back to live" and "Return to Live" buttons.
         *               Switches back to live mode.
         * PARAMETERS  : none (read-only)
         * RETURNS     : RelayCommand : the buttons' command
         */
        public RelayCommand ReturnToLiveCommand { get; }

        /*
         * METHOD      : SetMode
         * DESCRIPTION : Switches between live and search mode and tells WPF to update
         *               the banner, its colour and the selected tab.
         * PARAMETERS  : IDisplayMode newMode : the mode to switch to
         * RETURNS     : void
         */
        private void SetMode(IDisplayMode newMode)
        {
            if (currentMode != newMode)
            {
                currentMode = newMode;
                OnPropertyChanged(nameof(IsLive));
                OnPropertyChanged(nameof(BannerText));
                OnPropertyChanged(nameof(SelectedTabIndex));
            }
        }

        /*
         * PROPERTY    : GForceRows
         * DESCRIPTION : Rows shown in the live G-Force grid, newest first, up to
         *               MAX_LIVE_ROWS. The grid updates by itself when a row is added.
         * PARAMETERS  : none (read-only)
         * RETURNS     : ObservableCollection<TelemetryRow> : the grid's rows
         */
        public ObservableCollection<TelemetryRow> GForceRows { get; } = new ObservableCollection<TelemetryRow>();

        /*
         * PROPERTY    : AttitudeRows
         * DESCRIPTION : Rows shown in the live Attitude grid, newest first, up to
         *               MAX_LIVE_ROWS. The grid updates by itself when a row is added.
         * PARAMETERS  : none (read-only)
         * RETURNS     : ObservableCollection<TelemetryRow> : the grid's rows
         */
        public ObservableCollection<TelemetryRow> AttitudeRows { get; } = new ObservableCollection<TelemetryRow>();

        /*
         * PROPERTY    : PlaneFilterOptions
         * DESCRIPTION : Choices in the "Plane" drop-down on the Live Data tab: "All planes"
         *               plus every tail number seen so far.
         * PARAMETERS  : none (read-only)
         * RETURNS     : ObservableCollection<string> : the drop-down choices
         */
        public ObservableCollection<string> PlaneFilterOptions { get; } = new ObservableCollection<string> { ALL_PLANES };

        /*
         * PROPERTY    : ListeningPort
         * DESCRIPTION : Port number shown in the connection row, taken from the shared
         *               settings that both applications use.
         * PARAMETERS  : none (read-only)
         * RETURNS     : int : the port the ground terminal listens on
         */
        public int ListeningPort
        {
            get
            {
                return SharedSettings.DefaultPort;
            }
        }

        /*
         * PROPERTY    : SelectedPlaneFilter
         * DESCRIPTION : Plane picked in the "Plane" drop-down. Only new rows are filtered;
         *               press Clear to start the grids fresh.
         * PARAMETERS  : string value : the picked plane, or ALL_PLANES if nothing is picked
         * RETURNS     : string : the current filter
         */
        public string SelectedPlaneFilter
        {
            get
            {
                return selectedPlaneFilter;
            }
            set
            {
                SetProperty(ref selectedPlaneFilter, value ?? ALL_PLANES);
            }
        }

        /*
         * PROPERTY    : ClearCommand
         * DESCRIPTION : Command for the "Clear" button. Empties both live grids.
         * PARAMETERS  : none (read-only)
         * RETURNS     : RelayCommand : the button's command
         */
        public RelayCommand ClearCommand { get; }

        /*
         * METHOD      : AddPacket
         * DESCRIPTION : Called by App.xaml.cs, on the UI thread, every time Donggyu's
         *               processor saves a good packet. Builds a row and lets the
         *               current mode decide what to do with it.
         * PARAMETERS  : TelemetryPacket packet : the packet header (tail number, sequence)
         *               TelemetryRecord record : the nine values
         * RETURNS     : void
         */
        public void AddPacket(TelemetryPacket packet, TelemetryRecord record)
        {
            TelemetryRow row = new TelemetryRow(
                packet.TailNumber,
                packet.SequenceNumber,
                record.Date.ToDateTime(record.Time),
                record.AccelX,
                record.AccelY,
                record.AccelZ,
                record.Weight,
                record.Altitude,
                record.Pitch,
                record.Bank,
                DateTime.Now);

            RememberTailNumber(row.TailNumber);
            currentMode.OnPacketProcessed(this, row);
        }

        /*
         * METHOD      : AddLiveRow
         * DESCRIPTION : Called by LiveMode. Puts the row at the top of both grids if it
         *               matches the plane filter.
         * PARAMETERS  : TelemetryRow row : the packet to show
         * RETURNS     : void
         */
        public void AddLiveRow(TelemetryRow row)
        {
            if (SelectedPlaneFilter == ALL_PLANES || SelectedPlaneFilter == row.TailNumber)
            {
                AddNewestFirst(GForceRows, row);
                AddNewestFirst(AttitudeRows, row);
            }
        }

        /*
         * METHOD      : AddNewestFirst
         * DESCRIPTION : Inserts a row at the top and removes rows past MAX_LIVE_ROWS.
         * PARAMETERS  : ObservableCollection<TelemetryRow> rows : the grid's rows
         *               TelemetryRow row                        : the row to add
         * RETURNS     : void
         */
        private static void AddNewestFirst(ObservableCollection<TelemetryRow> rows, TelemetryRow row)
        {
            rows.Insert(0, row);

            while (rows.Count > MAX_LIVE_ROWS)
            {
                rows.RemoveAt(rows.Count - 1);
            }
        }

        /*
         * METHOD      : ClearLiveRows
         * DESCRIPTION : Empties both live grids.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        private void ClearLiveRows()
        {
            GForceRows.Clear();
            AttitudeRows.Clear();
        }

        /*
         * METHOD      : RememberTailNumber
         * DESCRIPTION : Adds a tail number to both drop-downs if it isn't there yet.
         * PARAMETERS  : string tailNumber : the plane's tail number
         * RETURNS     : void
         */
        private void RememberTailNumber(string tailNumber)
        {
            if (!PlaneFilterOptions.Contains(tailNumber))
            {
                PlaneFilterOptions.Add(tailNumber);
            }

            if (!TailNumbers.Contains(tailNumber))
            {
                TailNumbers.Add(tailNumber);
            }
        }

        /*
         * PROPERTY    : PacketsReceived
         * DESCRIPTION : Total packets received, shown in the bottom bar. Set only by
         *               RefreshStatistics.
         * PARAMETERS  : int value : the new total (private set)
         * RETURNS     : int : total packets received
         */
        public int PacketsReceived
        {
            get
            {
                return packetsReceived;
            }
            private set
            {
                SetProperty(ref packetsReceived, value);
            }
        }

        /*
         * PROPERTY    : GoodPackets
         * DESCRIPTION : Packets that passed every check and were saved, shown in the
         *               bottom bar. Set only by RefreshStatistics.
         * PARAMETERS  : int value : the new count (private set)
         * RETURNS     : int : number of good packets
         */
        public int GoodPackets
        {
            get
            {
                return goodPackets;
            }
            private set
            {
                SetProperty(ref goodPackets, value);
            }
        }

        /*
         * PROPERTY    : BadPackets
         * DESCRIPTION : Packets saved to the error table, shown in the bottom bar. Set
         *               only by RefreshStatistics.
         * PARAMETERS  : int value : the new count (private set)
         * RETURNS     : int : number of bad packets
         */
        public int BadPackets
        {
            get
            {
                return badPackets;
            }
            private set
            {
                SetProperty(ref badPackets, value);
            }
        }

        /*
         * PROPERTY    : DatabaseStatusText
         * DESCRIPTION : Database status shown in the bottom bar.
         * PARAMETERS  : none (read-only)
         * RETURNS     : string : "Database: Connected" or "Database: Disconnected"
         */
        public string DatabaseStatusText
        {
            get
            {
                return isDatabaseConnected ? CONNECTED_TEXT : DISCONNECTED_TEXT;
            }
        }

        /*
         * METHOD      : RefreshStatistics
         * DESCRIPTION : Called once a second by the timer in App.xaml.cs. Copies the
         *               counters from Donggyu's SessionStatistics, so they keep going
         *               in both modes. The database status always shows Connected
         *               until SessionStatistics provides IsDatabaseConnected.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        public void RefreshStatistics()
        {
            PacketsReceived = statistics.ReceivedPackets;
            GoodPackets = statistics.GoodPackets;
            BadPackets = statistics.BadPackets;

            bool isConnectedNow = statistics.IsDatabaseConnected;

            if (isConnectedNow != isDatabaseConnected)
            {
                isDatabaseConnected = isConnectedNow;
                OnPropertyChanged(nameof(DatabaseStatusText));
            }
        }

        /*
         * PROPERTY    : TailNumbers
         * DESCRIPTION : Choices in the "Tail #" drop-down on the Search tab: every tail
         *               number in the database or seen since start-up.
         * PARAMETERS  : none (read-only)
         * RETURNS     : ObservableCollection<string> : the drop-down choices
         */
        public ObservableCollection<string> TailNumbers { get; } = new ObservableCollection<string>();

        /*
         * PROPERTY    : ShowOptions
         * DESCRIPTION : Choices in the "Show" drop-down: Both, G-Force or Attitude.
         * PARAMETERS  : none (read-only)
         * RETURNS     : List<string> : the drop-down choices
         */
        public List<string> ShowOptions { get; } = new List<string> { SHOW_BOTH, SHOW_GFORCE, SHOW_ATTITUDE };

        /*
         * PROPERTY    : SearchResults
         * DESCRIPTION : Rows shown in the search results grid, numbered from 1.
         * PARAMETERS  : none (read-only)
         * RETURNS     : ObservableCollection<SearchResultRow> : the grid's rows
         */
        public ObservableCollection<SearchResultRow> SearchResults { get; } = new ObservableCollection<SearchResultRow>();

        /*
         * PROPERTY    : SelectedTailNumber
         * DESCRIPTION : Tail number picked in the "Tail #" drop-down for the search.
         * PARAMETERS  : string? value : the picked tail number, or null if none
         * RETURNS     : string? : the picked tail number, or null if none
         */
        public string? SelectedTailNumber
        {
            get
            {
                return selectedTailNumber;
            }
            set
            {
                SetProperty(ref selectedTailNumber, value);
            }
        }

        /*
         * PROPERTY    : FromText
         * DESCRIPTION : Text typed in the "From" box (start of the search time range).
         * PARAMETERS  : string value : what the user typed
         * RETURNS     : string : the current text
         */
        public string FromText
        {
            get
            {
                return fromText;
            }
            set
            {
                SetProperty(ref fromText, value);
            }
        }

        /*
         * PROPERTY    : ToText
         * DESCRIPTION : Text typed in the "To" box (end of the search time range).
         * PARAMETERS  : string value : what the user typed
         * RETURNS     : string : the current text
         */
        public string ToText
        {
            get
            {
                return toText;
            }
            set
            {
                SetProperty(ref toText, value);
            }
        }

        /*
         * PROPERTY    : ShowSelection
         * DESCRIPTION : Choice in the "Show" drop-down. Decides which columns the
         *               results grid shows.
         * PARAMETERS  : string value : SHOW_BOTH, SHOW_GFORCE or SHOW_ATTITUDE
         * RETURNS     : string : the current choice
         */
        public string ShowSelection
        {
            get
            {
                return showSelection;
            }
            set
            {
                SetProperty(ref showSelection, value);
            }
        }

        /*
         * PROPERTY    : ShowGForceColumns
         * DESCRIPTION : Whether the G-Force columns are visible in the search results.
         *               Set after each search.
         * PARAMETERS  : bool value : true to show the columns (private set)
         * RETURNS     : bool : true if the columns are visible
         */
        public bool ShowGForceColumns
        {
            get
            {
                return showGForceColumns;
            }
            private set
            {
                SetProperty(ref showGForceColumns, value);
            }
        }

        /*
         * PROPERTY    : ShowAttitudeColumns
         * DESCRIPTION : Whether the Attitude columns are visible in the search results.
         *               Set after each search.
         * PARAMETERS  : bool value : true to show the columns (private set)
         * RETURNS     : bool : true if the columns are visible
         */
        public bool ShowAttitudeColumns
        {
            get
            {
                return showAttitudeColumns;
            }
            private set
            {
                SetProperty(ref showAttitudeColumns, value);
            }
        }

        /*
         * PROPERTY    : SearchMessage
         * DESCRIPTION : Message shown under the search buttons: input errors, how many
         *               records were found, or the export result.
         * PARAMETERS  : string value : the message to show (private set)
         * RETURNS     : string : the current message
         */
        public string SearchMessage
        {
            get
            {
                return searchMessage;
            }
            private set
            {
                SetProperty(ref searchMessage, value);
            }
        }

        /*
         * PROPERTY    : SearchCommand
         * DESCRIPTION : Command for the "Search" button. Runs SearchAsync and disables
         *               the button while the search runs.
         * PARAMETERS  : none (read-only)
         * RETURNS     : AsyncRelayCommand : the button's command
         */
        public AsyncRelayCommand SearchCommand { get; }

        /*
         * PROPERTY    : ResetCommand
         * DESCRIPTION : Command for the "Reset" button. Clears the search inputs and results.
         * PARAMETERS  : none (read-only)
         * RETURNS     : RelayCommand : the button's command
         */
        public RelayCommand ResetCommand { get; }

        /*
         * PROPERTY    : ExportCommand
         * DESCRIPTION : Command for the "Export to .txt" button. Saves the search results
         *               to a text file.
         * PARAMETERS  : none (read-only)
         * RETURNS     : RelayCommand : the button's command
         */
        public RelayCommand ExportCommand { get; }

        /*
         * METHOD      : InitializeAsync
         * DESCRIPTION : Fills the Tail # drop-down from the database. Called once at start-up.
         * PARAMETERS  : none
         * RETURNS     : Task : finishes when the tail numbers are loaded
         */
        public async Task InitializeAsync()
        {
            try
            {
                List<string> savedTailNumbers = await repository.GetTailNumbersAsync();

                foreach (string tailNumber in savedTailNumbers)
                {
                    RememberTailNumber(tailNumber);
                }
            }
            catch (Exception ex)
            {
                SearchMessage = "Couldn't load tail numbers: " + ex.Message;
            }
        }

        /*
         * METHOD      : SearchAsync
         * DESCRIPTION : Checks the search inputs, runs the search, and fills the results
         *               grid with numbered rows. Shows a message for bad input (TC-23).
         * PARAMETERS  : none
         * RETURNS     : Task : finishes when the results are shown
         */
        private async Task SearchAsync()
        {
            string tailNumber = SelectedTailNumber ?? string.Empty;
            bool isFromValid = TryParseTime(FromText, out DateTime fromTime);
            bool isToValid = TryParseTime(ToText, out DateTime toTime);

            if (tailNumber == string.Empty)
            {
                SearchMessage = "Pick a tail number.";
            }
            else if (!isFromValid || !isToValid)
            {
                SearchMessage = "Enter the times as yyyy-MM-dd HH:mm:ss, i.e: 2026-09-05 09:40:57.";
            }
            else if (fromTime > toTime)
            {
                SearchMessage = "'From' has to be before 'To'.";
            }
            else
            {
                try
                {
                    SearchCriteria criteria = new SearchCriteria(tailNumber, fromTime, toTime, ShowSelection);
                    List<TelemetryRow> rows = await repository.SearchAsync(criteria);

                    SearchResults.Clear();

                    for (int index = 0; index < rows.Count; index++)
                    {
                        SearchResults.Add(new SearchResultRow(index + 1, rows[index]));
                    }

                    // The query already left out the half that wasn't asked for, so hide the
                    // columns that would only show the zeros standing in for it
                    ShowGForceColumns = SearchDataTypes.IncludesGForce(ShowSelection);
                    ShowAttitudeColumns = SearchDataTypes.IncludesAttitude(ShowSelection);

                    if (rows.Count == 0)
                    {
                        SearchMessage = "No records found.";
                    }
                    else if (rows.Count >= SEARCH_RESULT_LIMIT)
                    {
                        SearchMessage = "Showing the first " + SEARCH_RESULT_LIMIT + " records. Narrow the time range to see more.";
                    }
                    else
                    {
                        SearchMessage = rows.Count + " records found.";
                    }
                }
                catch (Exception ex)
                {
                    SearchMessage = "Search failed: " + ex.Message;
                }
            }
        }

        /*
         * METHOD      : TryParseTime
         * DESCRIPTION : Reads a date and time typed as yyyy-MM-dd HH:mm:ss.
         * PARAMETERS  : string text        : what the user typed
         *               out DateTime value : the date and time, if it was valid
         * RETURNS     : bool : true if the text was a valid date and time
         */
        private static bool TryParseTime(string text, out DateTime value)
        {
            return DateTime.TryParseExact(text.Trim(), TIME_FORMATS, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
        }

        /*
         * METHOD      : ResetSearch
         * DESCRIPTION : Clears the search inputs, results and message.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        private void ResetSearch()
        {
            SelectedTailNumber = null;
            FromText = string.Empty;
            ToText = string.Empty;
            ShowSelection = SHOW_BOTH;
            SearchResults.Clear();
            SearchMessage = string.Empty;
        }

        /*
         * METHOD      : Export
         * DESCRIPTION : Asks where to save, then writes the search results to a text
         *               file (GOL-FN-060, TC-25).
         * PARAMETERS  : none
         * RETURNS     : void
         */
        private void Export()
        {
            if (SearchResults.Count == 0)
            {
                SearchMessage = "Run a search first, there's nothing to export.";
            }
            else
            {
                string? path = fileDialogs.AskSavePath(SelectedTailNumber + "-search.txt");

                if (path != null)
                {
                    try
                    {
                        List<TelemetryRow> rows = new List<TelemetryRow>();

                        foreach (SearchResultRow result in SearchResults)
                        {
                            rows.Add(result.Row);
                        }

                        exporter.Export(path, rows);
                        SearchMessage = "Exported " + rows.Count + " records to " + Path.GetFileName(path) + ".";
                    }
                    catch (Exception ex)
                    {
                        SearchMessage = "Export failed: " + ex.Message;
                    }
                }
            }
        }
    }
}