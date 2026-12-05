/*
 * FILE          : MainViewModelTests.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Unit tests for the ground terminal screen logic in MainViewModel. They run
 *   without opening a window, using the in-memory repository and a fake "Save as".
 */

using FDMS.Common;
using FDMS.GroundTerminal.App.Fakes;
using FDMS.GroundTerminal.App.Services;
using FDMS.GroundTerminal.App.ViewModels;
using FDMS.GroundTerminal.Core;

namespace FDMS.Tests
{
    /*
     * NAME    : MainViewModelTests
     * PURPOSE : Checks live rows, modes, counters, the row limit, the plane
     *           filter and the search (TC-21 to TC-24).
     */
    [TestClass]
    public class MainViewModelTests
    {
        private const int TEST_YEAR = 2026;
        private const int TEST_MONTH = 9;
        private const int TEST_DAY = 5;
        private const int TEST_HOUR = 9;
        private const int TEST_MINUTE = 40;
        private const int TEST_SECOND_BEFORE_FIRST = 56;    
        private const int TEST_CHECKSUM = 1329;             

        private SessionStatistics statistics = null!;
        private InMemoryTelemetryRepository repository = null!;
        private MainViewModel viewModel = null!;

        /*
         * METHOD      : SetUp
         * DESCRIPTION : Runs before every test and creates a fresh ViewModel with fakes.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        [TestInitialize]
        public void SetUp()
        {
            statistics = new SessionStatistics();
            repository = new InMemoryTelemetryRepository();
            viewModel = new MainViewModel(repository, statistics, new TelemetryExporter(), new NoDialogs());
        }

        /*
         * METHOD      : LiveMode_NewPacket_ShowsOnTopOfBothGrids
         * DESCRIPTION : TC-21. New packets appear in both grids, newest on top.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        [TestMethod]
        public void LiveMode_NewPacket_ShowsOnTopOfBothGrids()
        {
            AddPacket(1);
            AddPacket(2);

            Assert.AreEqual(2, viewModel.GForceRows.Count);
            Assert.AreEqual(2u, viewModel.GForceRows[0].PacketSequence);
            Assert.AreEqual(2u, viewModel.AttitudeRows[0].PacketSequence);
        }

        /*
         * METHOD      : SearchMode_NewPacket_NotShownButStillCounted
         * DESCRIPTION : TC-24. In search mode packets aren't shown but the counters still go up.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        [TestMethod]
        public void SearchMode_NewPacket_NotShownButStillCounted()
        {
            viewModel.PauseLiveCommand.Execute(null);

            AddPacket(1);
            statistics.RecordReceivedPacket();
            statistics.RecordGoodPacket();
            viewModel.RefreshStatistics();

            Assert.IsFalse(viewModel.IsLive);
            Assert.AreEqual(0, viewModel.GForceRows.Count);
            Assert.AreEqual(1, viewModel.GoodPackets);
            Assert.AreEqual(1, viewModel.PacketsReceived);
        }

        /*
         * METHOD      : Banner_ChangesWithMode
         * DESCRIPTION : TC-22, REQ-GUI-020. The banner text and tab follow the mode.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        [TestMethod]
        public void Banner_ChangesWithMode()
        {
            Assert.IsTrue(viewModel.BannerText.StartsWith("LIVE MODE: ON"));

            viewModel.SelectedTabIndex = 1;
            Assert.IsTrue(viewModel.BannerText.StartsWith("LIVE MODE: OFF"));

            viewModel.ReturnToLiveCommand.Execute(null);
            Assert.AreEqual(0, viewModel.SelectedTabIndex);
        }

        /*
         * METHOD      : LiveGrids_KeepOnlyTheLastRows
         * DESCRIPTION : The live grids never hold more than MAX_LIVE_ROWS rows.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        [TestMethod]
        public void LiveGrids_KeepOnlyTheLastRows()
        {
            uint packetsToSend = MainViewModel.MAX_LIVE_ROWS + 10;

            for (uint sequenceNumber = 1; sequenceNumber <= packetsToSend; sequenceNumber++)
            {
                AddPacket(sequenceNumber);
            }

            Assert.AreEqual(MainViewModel.MAX_LIVE_ROWS, viewModel.GForceRows.Count);
            Assert.AreEqual(packetsToSend, viewModel.GForceRows[0].PacketSequence);
        }

        /*
         * METHOD      : PlaneFilter_ShowsOnlyThatPlane
         * DESCRIPTION : With a plane picked, only that plane's packets are shown.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        [TestMethod]
        public void PlaneFilter_ShowsOnlyThatPlane()
        {
            viewModel.SelectedPlaneFilter = "C-FGAX";

            AddPacket(1, "C-CHEW");
            AddPacket(1, "C-FGAX");

            Assert.AreEqual(1, viewModel.GForceRows.Count);
            Assert.AreEqual("C-FGAX", viewModel.GForceRows[0].TailNumber);
        }

        /*
         * METHOD      : Search_BadTime_ShowsErrorMessage
         * DESCRIPTION : TC-23. A time in the wrong format shows a message, not a crash.
         * PARAMETERS  : none
         * RETURNS     : Task
         */
        [TestMethod]
        public async Task Search_BadTime_ShowsErrorMessage()
        {
            viewModel.SelectedTailNumber = "C-CHEW";
            viewModel.FromText = "yesterday";
            viewModel.ToText = "2026-09-05 09:40:58";

            await viewModel.SearchCommand.ExecuteAsync();

            Assert.IsTrue(viewModel.SearchMessage.StartsWith("Enter the times"));
            Assert.AreEqual(0, viewModel.SearchResults.Count);
        }

        /*
         * METHOD      : Search_FindsRowsInRange_NumberedFrom1
         * DESCRIPTION : TC-23. A search returns only that plane's rows in the range, numbered from 1.
         * PARAMETERS  : none
         * RETURNS     : Task
         */
        [TestMethod]
        public async Task Search_FindsRowsInRange_NumberedFrom1()
        {
            await repository.SaveTelemetryAsync("C-CHEW", 1, MakeRecord(1));
            await repository.SaveTelemetryAsync("C-CHEW", 2, MakeRecord(2));
            await repository.SaveTelemetryAsync("C-FGAX", 3, MakeRecord(3));
            viewModel.SelectedTailNumber = "C-CHEW";
            viewModel.FromText = "2026-09-05 09:40:57";
            viewModel.ToText = "2026-09-05 09:40:58";

            await viewModel.SearchCommand.ExecuteAsync();

            Assert.AreEqual(2, viewModel.SearchResults.Count);
            Assert.AreEqual(1, viewModel.SearchResults[0].Number);
            Assert.AreEqual("2 records found.", viewModel.SearchMessage);
        }

        /*
         * METHOD      : Search_ShowGForce_HidesAttitudeColumnsAndZeroesAttitudeValues
         * DESCRIPTION : The Show drop-down picks what the search asks the database for. With
         *               G-Force picked, the attitude values come back as zero and the attitude
         *               columns are hidden, so the zeros are never shown.
         * PARAMETERS  : none
         * RETURNS     : Task
         */
        [TestMethod]
        public async Task Search_ShowGForce_HidesAttitudeColumnsAndZeroesAttitudeValues()
        {
            await repository.SaveTelemetryAsync("C-CHEW", 1, MakeRecord(1));
            viewModel.SelectedTailNumber = "C-CHEW";
            viewModel.FromText = "2026-09-05 09:40:57";
            viewModel.ToText = "2026-09-05 09:40:58";
            viewModel.ShowSelection = MainViewModel.SHOW_GFORCE;

            await viewModel.SearchCommand.ExecuteAsync();

            Assert.AreEqual(1, viewModel.SearchResults.Count);
            Assert.IsTrue(viewModel.ShowGForceColumns, "G-Force columns must stay visible.");
            Assert.IsFalse(viewModel.ShowAttitudeColumns, "Attitude columns must be hidden.");
            Assert.AreEqual(
                0.0,
                viewModel.SearchResults[0].Row.Altitude,
                0.0001,
                "Attitude was not asked for, so it must not carry a value.");
        }

        /*
         * METHOD      : Search_ShowAttitude_HidesGForceColumnsAndZeroesGForceValues
         * DESCRIPTION : The mirror image of the G-Force case.
         * PARAMETERS  : none
         * RETURNS     : Task
         */
        [TestMethod]
        public async Task Search_ShowAttitude_HidesGForceColumnsAndZeroesGForceValues()
        {
            await repository.SaveTelemetryAsync("C-CHEW", 1, MakeRecord(1));
            viewModel.SelectedTailNumber = "C-CHEW";
            viewModel.FromText = "2026-09-05 09:40:57";
            viewModel.ToText = "2026-09-05 09:40:58";
            viewModel.ShowSelection = MainViewModel.SHOW_ATTITUDE;

            await viewModel.SearchCommand.ExecuteAsync();

            Assert.AreEqual(1, viewModel.SearchResults.Count);
            Assert.IsFalse(viewModel.ShowGForceColumns, "G-Force columns must be hidden.");
            Assert.IsTrue(viewModel.ShowAttitudeColumns, "Attitude columns must stay visible.");
            Assert.AreEqual(
                0.0,
                viewModel.SearchResults[0].Row.AccelX,
                0.0001,
                "G-Force was not asked for, so it must not carry a value.");
        }

        /*
         * METHOD      : Search_ShowBoth_KeepsEveryColumnAndEveryValue
         * DESCRIPTION : The default Show choice still returns all nine values.
         * PARAMETERS  : none
         * RETURNS     : Task
         */
        [TestMethod]
        public async Task Search_ShowBoth_KeepsEveryColumnAndEveryValue()
        {
            await repository.SaveTelemetryAsync("C-CHEW", 1, MakeRecord(1));
            viewModel.SelectedTailNumber = "C-CHEW";
            viewModel.FromText = "2026-09-05 09:40:57";
            viewModel.ToText = "2026-09-05 09:40:58";
            viewModel.ShowSelection = MainViewModel.SHOW_BOTH;

            await viewModel.SearchCommand.ExecuteAsync();

            Assert.AreEqual(1, viewModel.SearchResults.Count);
            Assert.IsTrue(viewModel.ShowGForceColumns);
            Assert.IsTrue(viewModel.ShowAttitudeColumns);
            Assert.AreNotEqual(0.0, viewModel.SearchResults[0].Row.AccelX);
            Assert.AreNotEqual(0.0, viewModel.SearchResults[0].Row.Altitude);
        }

        /*
         * METHOD      : MakeRecord
         * DESCRIPTION : Makes a record with C-CHEW line 1's values
         * PARAMETERS  : uint sequenceNumber : the packet number
         * RETURNS     : TelemetryRecord : the test record
         */
        private static TelemetryRecord MakeRecord(uint sequenceNumber)
        {
            DateTime planeTime = new DateTime(TEST_YEAR, TEST_MONTH, TEST_DAY, TEST_HOUR, TEST_MINUTE,
                TEST_SECOND_BEFORE_FIRST).AddSeconds(sequenceNumber);

            return new TelemetryRecord(DateOnly.FromDateTime(planeTime), TimeOnly.FromDateTime(planeTime),
                -0.022142, 0.058109, 0.345075, 2252.778320, 3987.080566, -0.072016, -0.006201);
        }

        /*
         * METHOD      : AddPacket
         * DESCRIPTION : Sends one test packet to the ViewModel, like the processor would.
         * PARAMETERS  : uint sequenceNumber : the packet number
         *               string tailNumber   : the plane (C-CHEW if not given)
         * RETURNS     : void
         */
        private void AddPacket(uint sequenceNumber, string tailNumber = "C-CHEW")
        {
            TelemetryPacket packet = new TelemetryPacket(tailNumber, sequenceNumber, "test data", TEST_CHECKSUM);
            viewModel.AddPacket(packet, MakeRecord(sequenceNumber));
        }

        /*
         * NAME    : NoDialogs
         * PURPOSE : Fake "Save as" dialog for tests. Never opens a window.
         */
        private class NoDialogs : IFileDialogService
        {
            /*
             * METHOD      : AskSavePath
             * DESCRIPTION : Acts like the user pressed Cancel.
             * PARAMETERS  : string suggestedName : not used
             * RETURNS     : string? : always null
             */
            public string? AskSavePath(string suggestedName)
            {
                return null;
            }
        }
    }
}