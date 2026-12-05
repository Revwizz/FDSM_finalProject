/*
 * FILE          : TelemetryProcessorTests.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

using FDMS.Common;
using FDMS.GroundTerminal.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Threading.Channels;

namespace FDMS.Tests
{
    /*
     * NAME    : TelemetryProcessorTests
     * PURPOSE :
     *     Verifies ground terminal packet processing, error preservation,
     *     statistics updates, database recovery, cancellation, and database
     *     connection status reporting.
     */
    [TestClass]
    public class TelemetryProcessorTests
    {
        private const string kTailNumber = "C-CHEW";
        private const string kSourceEndpoint = "127.0.0.1:5000";

        private const string kValidData =
            "2026-12-03,12:00:00,0.1,0.2,0.3,100," +
            "1124.106079,0.022695,0.001006";

        private const int kValidChecksum = 374;
        private const int kCancellationDelayMs = 100;

        /*
         * FUNCTION    : ValidPacketSavesTelemetry
         * DESCRIPTION :
         *     Verifies that a valid packet is saved, counted as good, and
         *     published through the TelemetryProcessed event.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public async Task ValidPacketSavesTelemetry()
        {
            FakeTelemetryRepository repository =
                new FakeTelemetryRepository();

            SessionStatistics statistics =
                new SessionStatistics();

            Channel<ReceivedTelemetry> channel =
                Channel.CreateUnbounded<ReceivedTelemetry>();

            TelemetryProcessor processor =
                new TelemetryProcessor(
                    repository,
                    statistics,
                    channel);

            ReceivedTelemetry receivedTelemetry =
                CreateValidTelemetry(1);

            bool eventRaised = false;

            processor.TelemetryProcessed +=
                (processedPacket, processedRecord) =>
                {
                    eventRaised = true;
                };

            await channel.Writer.WriteAsync(
                receivedTelemetry);

            channel.Writer.Complete();

            await processor.ProcessPacketsAsync();

            Assert.AreEqual(
                1,
                repository.TelemetrySaveCount);

            Assert.AreEqual(
                0,
                repository.ErrorSaveCount);

            Assert.AreEqual(
                kTailNumber,
                repository.SavedTailNumber);

            Assert.AreEqual(
                (uint)1,
                repository.SavedSequenceNumber);

            Assert.AreEqual(
                1,
                statistics.ReceivedPackets);

            Assert.AreEqual(
                1,
                statistics.GoodPackets);

            Assert.AreEqual(
                0,
                statistics.BadPackets);

            Assert.IsTrue(
                statistics.IsDatabaseConnected);

            uint sequenceNumber = 0;

            bool found =
                statistics.TryGetLastPacketNumber(
                    kTailNumber,
                    out sequenceNumber);

            Assert.IsTrue(found);

            Assert.AreEqual(
                (uint)1,
                sequenceNumber);

            Assert.IsTrue(eventRaised);
        }

        /*
         * FUNCTION    : InvalidPacketSavesError
         * DESCRIPTION :
         *     Verifies that a structurally invalid packet is stored as an
         *     error and counted as bad.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public async Task InvalidPacketSavesError()
        {
            FakeTelemetryRepository repository =
                new FakeTelemetryRepository();

            SessionStatistics statistics =
                new SessionStatistics();

            Channel<ReceivedTelemetry> channel =
                Channel.CreateUnbounded<ReceivedTelemetry>();

            TelemetryProcessor processor =
                new TelemetryProcessor(
                    repository,
                    statistics,
                    channel);

            ReceivedTelemetry receivedTelemetry =
                new ReceivedTelemetry(
                    "broken packet",
                    null,
                    kSourceEndpoint,
                    "Packet does not contain exactly four fields");

            await channel.Writer.WriteAsync(
                receivedTelemetry);

            channel.Writer.Complete();

            await processor.ProcessPacketsAsync();

            Assert.AreEqual(
                0,
                repository.TelemetrySaveCount);

            Assert.AreEqual(
                1,
                repository.ErrorSaveCount);

            Assert.AreEqual(
                "broken packet",
                repository.SavedRawPacket);

            Assert.AreEqual(
                kSourceEndpoint,
                repository.SavedSourceEndpoint);

            Assert.AreEqual(
                "Packet does not contain exactly four fields",
                repository.SavedErrorReason);

            Assert.AreEqual(
                1,
                statistics.ReceivedPackets);

            Assert.AreEqual(
                0,
                statistics.GoodPackets);

            Assert.AreEqual(
                1,
                statistics.BadPackets);

            Assert.IsTrue(
                statistics.IsDatabaseConnected);
        }

        /*
         * FUNCTION    : UnreadableDataSavesError
         * DESCRIPTION :
         *     Verifies that a packet with unreadable telemetry data is stored
         *     as an error and counted as bad.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public async Task UnreadableDataSavesError()
        {
            FakeTelemetryRepository repository =
                new FakeTelemetryRepository();

            SessionStatistics statistics =
                new SessionStatistics();

            Channel<ReceivedTelemetry> channel =
                Channel.CreateUnbounded<ReceivedTelemetry>();

            TelemetryProcessor processor =
                new TelemetryProcessor(
                    repository,
                    statistics,
                    channel);

            TelemetryPacket packet =
                new TelemetryPacket(
                    kTailNumber,
                    2,
                    "invalid telemetry data",
                    0);

            ReceivedTelemetry receivedTelemetry =
                new ReceivedTelemetry(
                    kTailNumber +
                    ";2;invalid telemetry data;0",
                    packet,
                    kSourceEndpoint,
                    string.Empty);

            await channel.Writer.WriteAsync(
                receivedTelemetry);

            channel.Writer.Complete();

            await processor.ProcessPacketsAsync();

            Assert.AreEqual(
                0,
                repository.TelemetrySaveCount);

            Assert.AreEqual(
                1,
                repository.ErrorSaveCount);

            Assert.AreEqual(
                "Telemetry data could not be read",
                repository.SavedErrorReason);

            Assert.AreEqual(
                1,
                statistics.ReceivedPackets);

            Assert.AreEqual(
                0,
                statistics.GoodPackets);

            Assert.AreEqual(
                1,
                statistics.BadPackets);

            Assert.IsTrue(
                statistics.IsDatabaseConnected);
        }

        /*
         * FUNCTION    : DatabaseRecoverySavesPacket
         * DESCRIPTION :
         *     Verifies that a temporary database outage marks the database
         *     disconnected and that a later successful save restores the
         *     connected status.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public async Task DatabaseRecoverySavesPacket()
        {
            RecoveringTelemetryRepository repository =
                new RecoveringTelemetryRepository();

            SessionStatistics statistics =
                new SessionStatistics();

            Channel<ReceivedTelemetry> channel =
                Channel.CreateUnbounded<ReceivedTelemetry>();

            TelemetryProcessor processor =
                new TelemetryProcessor(
                    repository,
                    statistics,
                    channel);

            ReceivedTelemetry receivedTelemetry =
                CreateValidTelemetry(1);

            await channel.Writer.WriteAsync(
                receivedTelemetry);

            channel.Writer.Complete();

            await processor.ProcessPacketsAsync();

            Assert.AreEqual(
                2,
                repository.SaveAttemptCount);

            Assert.AreEqual(
                1,
                repository.TelemetrySaveCount);

            Assert.AreEqual(
                1,
                statistics.ReceivedPackets);

            Assert.AreEqual(
                1,
                statistics.GoodPackets);

            Assert.AreEqual(
                0,
                statistics.BadPackets);

            Assert.IsTrue(
                statistics.IsDatabaseConnected);
        }

        /*
         * FUNCTION    : UnexpectedErrorContinues
         * DESCRIPTION :
         *     Verifies that an unexpected error is preserved as an error
         *     packet and does not prevent a later packet from being processed.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public async Task UnexpectedErrorContinues()
        {
            FailingPacketRepository repository =
                new FailingPacketRepository();

            SessionStatistics statistics =
                new SessionStatistics();

            Channel<ReceivedTelemetry> channel =
                Channel.CreateUnbounded<ReceivedTelemetry>();

            TelemetryProcessor processor =
                new TelemetryProcessor(
                    repository,
                    statistics,
                    channel);

            ReceivedTelemetry firstReceived =
                CreateValidTelemetry(1);

            ReceivedTelemetry secondReceived =
                CreateValidTelemetry(2);

            await channel.Writer.WriteAsync(
                firstReceived);

            await channel.Writer.WriteAsync(
                secondReceived);

            channel.Writer.Complete();

            await processor.ProcessPacketsAsync();

            Assert.AreEqual(
                2,
                repository.SaveAttemptCount);

            Assert.AreEqual(
                1,
                repository.TelemetrySaveCount);

            Assert.AreEqual(
                1,
                repository.ErrorSaveCount);

            Assert.AreEqual(
                (uint)2,
                repository.SavedSequenceNumber);

            Assert.AreEqual(
                2,
                statistics.ReceivedPackets);

            Assert.AreEqual(
                1,
                statistics.GoodPackets);

            Assert.AreEqual(
                1,
                statistics.BadPackets);

            uint sequenceNumber = 0;

            bool found =
                statistics.TryGetLastPacketNumber(
                    kTailNumber,
                    out sequenceNumber);

            Assert.IsTrue(found);

            Assert.AreEqual(
                (uint)2,
                sequenceNumber);
        }

        /*
         * FUNCTION    : DatabaseOutageCanBeCancelled
         * DESCRIPTION :
         *     Verifies that processing can be cancelled when the database
         *     remains unavailable and that the database status becomes
         *     disconnected.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public async Task DatabaseOutageCanBeCancelled()
        {
            OfflineTelemetryRepository repository =
                new OfflineTelemetryRepository();

            SessionStatistics statistics =
                new SessionStatistics();

            Channel<ReceivedTelemetry> channel =
                Channel.CreateUnbounded<ReceivedTelemetry>();

            TelemetryProcessor processor =
                new TelemetryProcessor(
                    repository,
                    statistics,
                    channel);

            ReceivedTelemetry receivedTelemetry =
                CreateValidTelemetry(1);

            await channel.Writer.WriteAsync(
                receivedTelemetry);

            using CancellationTokenSource cancellationSource =
                new CancellationTokenSource();

            Task processingTask =
                processor.ProcessPacketsAsync(
                    cancellationSource.Token);

            await Task.Delay(kCancellationDelayMs);

            cancellationSource.Cancel();

            await processingTask;

            Assert.AreEqual(
                1,
                statistics.ReceivedPackets);

            Assert.AreEqual(
                0,
                statistics.GoodPackets);

            Assert.AreEqual(
                0,
                statistics.BadPackets);

            Assert.IsTrue(
                repository.SaveAttemptCount >= 1);

            Assert.IsFalse(
                statistics.IsDatabaseConnected);
        }

        /*
         * FUNCTION    : CreateValidTelemetry
         * DESCRIPTION :
         *     Creates one valid ReceivedTelemetry object for processor tests.
         * PARAMETERS :
         *     uint sequenceNumber : sequence number for the test packet
         * RETURNS     :
         *     ReceivedTelemetry : valid received telemetry message
         */
        private static ReceivedTelemetry CreateValidTelemetry(
            uint sequenceNumber)
        {
            TelemetryPacket packet =
                new TelemetryPacket(
                    kTailNumber,
                    sequenceNumber,
                    kValidData,
                    kValidChecksum);

            string rawPacket =
                kTailNumber +
                ";" +
                sequenceNumber +
                ";" +
                kValidData +
                ";" +
                kValidChecksum;

            ReceivedTelemetry receivedTelemetry =
                new ReceivedTelemetry(
                    rawPacket,
                    packet,
                    kSourceEndpoint,
                    string.Empty);

            return receivedTelemetry;
        }

        /*
         * NAME    : FakeTelemetryRepository
         * PURPOSE :
         *     Provides an in-memory repository fake for normal processor tests.
         */
        private class FakeTelemetryRepository : ITelemetryRepository
        {
            public int TelemetrySaveCount
            {
                get;
                private set;
            }

            public int ErrorSaveCount
            {
                get;
                private set;
            }

            public string SavedTailNumber
            {
                get;
                private set;
            } = string.Empty;

            public uint SavedSequenceNumber
            {
                get;
                private set;
            }

            public string SavedRawPacket
            {
                get;
                private set;
            } = string.Empty;

            public string SavedSourceEndpoint
            {
                get;
                private set;
            } = string.Empty;

            public string SavedErrorReason
            {
                get;
                private set;
            } = string.Empty;

            /*
             * FUNCTION    : SaveTelemetryAsync
             * DESCRIPTION :
             *     Records one telemetry save for verification by the test.
             * PARAMETERS :
             *     string tailNumber       : aircraft tail number
             *     uint sequenceNumber     : packet sequence number
             *     TelemetryRecord record  : telemetry record
             * RETURNS     :
             *     Task : completed asynchronous operation
             */
            public Task SaveTelemetryAsync(
                string tailNumber,
                uint sequenceNumber,
                TelemetryRecord record)
            {
                TelemetrySaveCount++;
                SavedTailNumber = tailNumber;
                SavedSequenceNumber = sequenceNumber;

                return Task.CompletedTask;
            }

            /*
             * FUNCTION    : SaveErrorPacketAsync
             * DESCRIPTION :
             *     Records one error save for verification by the test.
             * PARAMETERS :
             *     string rawPacket       : original packet text
             *     string sourceEndpoint  : remote endpoint
             *     string reason          : failure reason
             * RETURNS     :
             *     Task : completed asynchronous operation
             */
            public Task SaveErrorPacketAsync(
                string rawPacket,
                string sourceEndpoint,
                string reason)
            {
                ErrorSaveCount++;
                SavedRawPacket = rawPacket;
                SavedSourceEndpoint = sourceEndpoint;
                SavedErrorReason = reason;

                return Task.CompletedTask;
            }

            /*
             * FUNCTION    : SearchAsync
             * DESCRIPTION :
             *     Supplies an empty search result because search behavior is
             *     outside these processor unit tests.
             * PARAMETERS :
             *     SearchCriteria criteria : unused test search criteria
             * RETURNS     :
             *     Task<List<TelemetryRow>> : empty telemetry row list
             */
            public Task<List<TelemetryRow>> SearchAsync(
                SearchCriteria criteria)
            {
                List<TelemetryRow> results =
                    new List<TelemetryRow>();

                return Task.FromResult(results);
            }

            /*
             * FUNCTION    : GetTailNumbersAsync
             * DESCRIPTION :
             *     Supplies an empty tail-number list for the repository fake.
             * PARAMETERS :
             *     None
             * RETURNS     :
             *     Task<List<string>> : empty tail-number list
             */
            public Task<List<string>> GetTailNumbersAsync()
            {
                List<string> tailNumbers =
                    new List<string>();

                return Task.FromResult(tailNumbers);
            }
        }

        /*
         * NAME    : RecoveringTelemetryRepository
         * PURPOSE :
         *     Simulates one database availability failure followed by a
         *     successful telemetry save.
         */
        private class RecoveringTelemetryRepository : ITelemetryRepository
        {
            public int SaveAttemptCount
            {
                get;
                private set;
            }

            public int TelemetrySaveCount
            {
                get;
                private set;
            }

            /*
             * FUNCTION    : SaveTelemetryAsync
             * DESCRIPTION :
             *     Fails the first save with DatabaseUnavailableException and
             *     succeeds on the next attempt.
             * PARAMETERS :
             *     string tailNumber       : aircraft tail number
             *     uint sequenceNumber     : packet sequence number
             *     TelemetryRecord record  : telemetry record
             * RETURNS     :
             *     Task : completed operation after recovery
             */
            public Task SaveTelemetryAsync(
                string tailNumber,
                uint sequenceNumber,
                TelemetryRecord record)
            {
                SaveAttemptCount++;

                if (SaveAttemptCount == 1)
                {
                    throw new DatabaseUnavailableException(
                        "Temporary database failure");
                }

                TelemetrySaveCount++;

                return Task.CompletedTask;
            }

            /*
             * FUNCTION    : SaveErrorPacketAsync
             * DESCRIPTION :
             *     Completes an error save for interface compatibility.
             * PARAMETERS :
             *     string rawPacket       : original packet text
             *     string sourceEndpoint  : remote endpoint
             *     string reason          : failure reason
             * RETURNS     :
             *     Task : completed asynchronous operation
             */
            public Task SaveErrorPacketAsync(
                string rawPacket,
                string sourceEndpoint,
                string reason)
            {
                return Task.CompletedTask;
            }

            /*
             * FUNCTION    : SearchAsync
             * DESCRIPTION :
             *     Supplies an empty search result for the repository fake.
             * PARAMETERS :
             *     SearchCriteria criteria : unused test search criteria
             * RETURNS     :
             *     Task<List<TelemetryRow>> : empty telemetry row list
             */
            public Task<List<TelemetryRow>> SearchAsync(
                SearchCriteria criteria)
            {
                List<TelemetryRow> results =
                    new List<TelemetryRow>();

                return Task.FromResult(results);
            }

            /*
             * FUNCTION    : GetTailNumbersAsync
             * DESCRIPTION :
             *     Supplies an empty tail-number list for the repository fake.
             * PARAMETERS :
             *     None
             * RETURNS     :
             *     Task<List<string>> : empty tail-number list
             */
            public Task<List<string>> GetTailNumbersAsync()
            {
                List<string> tailNumbers =
                    new List<string>();

                return Task.FromResult(tailNumbers);
            }
        }

        /*
         * NAME    : FailingPacketRepository
         * PURPOSE :
         *     Simulates an unexpected failure for the first packet and allows
         *     later packets and error records to be stored.
         */
        private class FailingPacketRepository : ITelemetryRepository
        {
            public int SaveAttemptCount
            {
                get;
                private set;
            }

            public int TelemetrySaveCount
            {
                get;
                private set;
            }

            public int ErrorSaveCount
            {
                get;
                private set;
            }

            public uint SavedSequenceNumber
            {
                get;
                private set;
            }

            /*
             * FUNCTION    : SaveTelemetryAsync
             * DESCRIPTION :
             *     Throws an unexpected error for sequence one and saves later
             *     sequence numbers.
             * PARAMETERS :
             *     string tailNumber       : aircraft tail number
             *     uint sequenceNumber     : packet sequence number
             *     TelemetryRecord record  : telemetry record
             * RETURNS     :
             *     Task : completed operation for successful packets
             */
            public Task SaveTelemetryAsync(
                string tailNumber,
                uint sequenceNumber,
                TelemetryRecord record)
            {
                SaveAttemptCount++;

                if (sequenceNumber == 1)
                {
                    throw new Exception(
                        "Unexpected database error");
                }

                TelemetrySaveCount++;
                SavedSequenceNumber = sequenceNumber;

                return Task.CompletedTask;
            }

            /*
             * FUNCTION    : SaveErrorPacketAsync
             * DESCRIPTION :
             *     Records that a failed packet was preserved as an error.
             * PARAMETERS :
             *     string rawPacket       : original packet text
             *     string sourceEndpoint  : remote endpoint
             *     string reason          : failure reason
             * RETURNS     :
             *     Task : completed asynchronous operation
             */
            public Task SaveErrorPacketAsync(
                string rawPacket,
                string sourceEndpoint,
                string reason)
            {
                ErrorSaveCount++;

                return Task.CompletedTask;
            }

            /*
             * FUNCTION    : SearchAsync
             * DESCRIPTION :
             *     Supplies an empty search result for the repository fake.
             * PARAMETERS :
             *     SearchCriteria criteria : unused test search criteria
             * RETURNS     :
             *     Task<List<TelemetryRow>> : empty telemetry row list
             */
            public Task<List<TelemetryRow>> SearchAsync(
                SearchCriteria criteria)
            {
                List<TelemetryRow> results =
                    new List<TelemetryRow>();

                return Task.FromResult(results);
            }

            /*
             * FUNCTION    : GetTailNumbersAsync
             * DESCRIPTION :
             *     Supplies an empty tail-number list for the repository fake.
             * PARAMETERS :
             *     None
             * RETURNS     :
             *     Task<List<string>> : empty tail-number list
             */
            public Task<List<string>> GetTailNumbersAsync()
            {
                List<string> tailNumbers =
                    new List<string>();

                return Task.FromResult(tailNumbers);
            }
        }

        /*
         * NAME    : OfflineTelemetryRepository
         * PURPOSE :
         *     Simulates a database that remains unavailable for the duration
         *     of a processor cancellation test.
         */
        private class OfflineTelemetryRepository : ITelemetryRepository
        {
            public int SaveAttemptCount
            {
                get;
                private set;
            }

            /*
             * FUNCTION    : SaveTelemetryAsync
             * DESCRIPTION :
             *     Always reports the telemetry database as unavailable.
             * PARAMETERS :
             *     string tailNumber       : aircraft tail number
             *     uint sequenceNumber     : packet sequence number
             *     TelemetryRecord record  : telemetry record
             * RETURNS     :
             *     Task : this fake always throws before a Task is returned
             */
            public Task SaveTelemetryAsync(
                string tailNumber,
                uint sequenceNumber,
                TelemetryRecord record)
            {
                SaveAttemptCount++;

                throw new DatabaseUnavailableException(
                    "Database remains unavailable");
            }

            /*
             * FUNCTION    : SaveErrorPacketAsync
             * DESCRIPTION :
             *     Always reports the telemetry database as unavailable.
             * PARAMETERS :
             *     string rawPacket       : original packet text
             *     string sourceEndpoint  : remote endpoint
             *     string reason          : failure reason
             * RETURNS     :
             *     Task : this fake always throws before a Task is returned
             */
            public Task SaveErrorPacketAsync(
                string rawPacket,
                string sourceEndpoint,
                string reason)
            {
                throw new DatabaseUnavailableException(
                    "Database remains unavailable");
            }

            /*
             * FUNCTION    : SearchAsync
             * DESCRIPTION :
             *     Supplies an empty search result for the repository fake.
             * PARAMETERS :
             *     SearchCriteria criteria : unused test search criteria
             * RETURNS     :
             *     Task<List<TelemetryRow>> : empty telemetry row list
             */
            public Task<List<TelemetryRow>> SearchAsync(
                SearchCriteria criteria)
            {
                List<TelemetryRow> results =
                    new List<TelemetryRow>();

                return Task.FromResult(results);
            }

            /*
             * FUNCTION    : GetTailNumbersAsync
             * DESCRIPTION :
             *     Supplies an empty tail-number list for the repository fake.
             * PARAMETERS :
             *     None
             * RETURNS     :
             *     Task<List<string>> : empty tail-number list
             */
            public Task<List<string>> GetTailNumbersAsync()
            {
                List<string> tailNumbers =
                    new List<string>();

                return Task.FromResult(tailNumbers);
            }
        }
    }
}
