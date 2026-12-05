using FDMS.GroundTerminal.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FDMS.Tests
{
    // Tests for ground terminal session statistics
    [TestClass]
    public class SessionStatisticsTests
    {
        // Tests that packet counters are updated correctly
        [TestMethod]
        public void RecordPackets_UpdatesCounters()
        {
            SessionStatistics statistics =
                new SessionStatistics();

            statistics.RecordReceivedPacket();
            statistics.RecordReceivedPacket();

            statistics.RecordGoodPacket();
            statistics.RecordBadPacket();

            Assert.AreEqual(
                2,
                statistics.ReceivedPackets);

            Assert.AreEqual(
                1,
                statistics.GoodPackets);

            Assert.AreEqual(
                1,
                statistics.BadPackets);
        }

        // Tests that an aircraft is added only once
        [TestMethod]
        public void AddConnectedAircraft_DoesNotAddDuplicateAircraft()
        {
            SessionStatistics statistics =
                new SessionStatistics();

            statistics.AddConnectedAircraft(
                "C-CHEW");

            statistics.AddConnectedAircraft(
                "C-CHEW");

            Assert.AreEqual(
                1,
                statistics.ConnectedAircraftCount);

            List<string> aircraft =
                statistics.GetConnectedAircraft();

            Assert.AreEqual(
                1,
                aircraft.Count);

            Assert.AreEqual(
                "C-CHEW",
                aircraft[0]);
        }

        // Tests that a connected aircraft can be removed
        [TestMethod]
        public void RemoveConnectedAircraft_RemovesAircraft()
        {
            SessionStatistics statistics =
                new SessionStatistics();

            statistics.AddConnectedAircraft(
                "C-CHEW");

            statistics.RemoveConnectedAircraft(
                "C-CHEW");

            Assert.AreEqual(
                0,
                statistics.ConnectedAircraftCount);
        }

        // Tests that the latest sequence number is stored
        [TestMethod]
        public void UpdateLastPacketNumber_StoresSequenceNumber()
        {
            SessionStatistics statistics =
                new SessionStatistics();

            statistics.UpdateLastPacketNumber(
                "C-CHEW",
                25);

            bool found =
                statistics.TryGetLastPacketNumber(
                    "C-CHEW",
                    out uint sequenceNumber);

            Assert.IsTrue(
                found);

            Assert.AreEqual(
                (uint)25,
                sequenceNumber);
        }

        // Tests that an unknown aircraft has no stored sequence number
        [TestMethod]
        public void TryGetLastPacketNumber_UnknownAircraftReturnsFalse()
        {
            SessionStatistics statistics =
                new SessionStatistics();

            bool found =
                statistics.TryGetLastPacketNumber(
                    "C-CHEW",
                    out uint sequenceNumber);

            Assert.IsFalse(
                found);

            Assert.AreEqual(
                (uint)0,
                sequenceNumber);
        }

        // Tests that database connection status can be updated
        [TestMethod]
        public void SetDatabaseConnected_UpdatesDatabaseStatus()
        {
            SessionStatistics statistics =
                new SessionStatistics();

            Assert.IsTrue(
                statistics.IsDatabaseConnected);

            statistics.SetDatabaseConnected(
                false);

            Assert.IsFalse(
                statistics.IsDatabaseConnected);

            statistics.SetDatabaseConnected(
                true);

            Assert.IsTrue(
                statistics.IsDatabaseConnected);
        }
    }
}