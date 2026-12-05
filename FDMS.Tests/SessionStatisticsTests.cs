/*
 * FILE          : SessionStatisticsTests.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

using FDMS.GroundTerminal.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FDMS.Tests
{
    /*
     * NAME    : SessionStatisticsTests
     * PURPOSE :
     *     Verifies packet counters, connected-aircraft tracking, packet
     *     sequence tracking, and database connection status.
     */
    [TestClass]
    public class SessionStatisticsTests
    {
        private const string kTailNumber = "C-CHEW";

        /*
         * FUNCTION    : RecordPacketsUpdatesCounters
         * DESCRIPTION :
         *     Verifies received, good, and bad packet counters.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void RecordPacketsUpdatesCounters()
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

        /*
         * FUNCTION    : DuplicateAircraftNotAdded
         * DESCRIPTION :
         *     Verifies that the connected-aircraft set does not store the same
         *     tail number more than once.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void DuplicateAircraftNotAdded()
        {
            SessionStatistics statistics =
                new SessionStatistics();

            statistics.AddConnectedAircraft(
                kTailNumber);

            statistics.AddConnectedAircraft(
                kTailNumber);

            Assert.AreEqual(
                1,
                statistics.ConnectedAircraftCount);

            List<string> aircraft =
                statistics.GetConnectedAircraft();

            Assert.AreEqual(
                1,
                aircraft.Count);

            Assert.AreEqual(
                kTailNumber,
                aircraft[0]);
        }

        /*
         * FUNCTION    : ConnectedAircraftCanBeRemoved
         * DESCRIPTION :
         *     Verifies that a connected aircraft can be removed.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void ConnectedAircraftCanBeRemoved()
        {
            SessionStatistics statistics =
                new SessionStatistics();

            statistics.AddConnectedAircraft(
                kTailNumber);

            statistics.RemoveConnectedAircraft(
                kTailNumber);

            Assert.AreEqual(
                0,
                statistics.ConnectedAircraftCount);
        }

        /*
         * FUNCTION    : LastPacketNumberIsStored
         * DESCRIPTION :
         *     Verifies that the latest packet sequence number is stored.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void LastPacketNumberIsStored()
        {
            SessionStatistics statistics =
                new SessionStatistics();

            statistics.UpdateLastPacketNumber(
                kTailNumber,
                25);

            uint sequenceNumber = 0;

            bool found =
                statistics.TryGetLastPacketNumber(
                    kTailNumber,
                    out sequenceNumber);

            Assert.IsTrue(found);

            Assert.AreEqual(
                (uint)25,
                sequenceNumber);
        }

        /*
         * FUNCTION    : UnknownAircraftReturnsFalse
         * DESCRIPTION :
         *     Verifies that an unknown tail number has no stored sequence.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void UnknownAircraftReturnsFalse()
        {
            SessionStatistics statistics =
                new SessionStatistics();

            uint sequenceNumber = 0;

            bool found =
                statistics.TryGetLastPacketNumber(
                    kTailNumber,
                    out sequenceNumber);

            Assert.IsFalse(found);

            Assert.AreEqual(
                (uint)0,
                sequenceNumber);
        }

        /*
         * FUNCTION    : DatabaseStatusCanBeUpdated
         * DESCRIPTION :
         *     Verifies that database connection status changes are stored.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void DatabaseStatusCanBeUpdated()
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
