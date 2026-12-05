using FDMS.Common;
using FDMS.GroundTerminal.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Threading.Channels;

namespace FDMS.Tests
{
    // Tests for ground terminal telemetry processing
    [TestClass]
    public class TelemetryProcessorTests
    {
        // Tests that a valid packet is saved and counted as good
        [TestMethod]
        public async Task ProcessValidPacket_SavesTelemetryAndUpdatesStatistics()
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

            string data =
                "2026-12-03,12:00:00,0.1,0.2,0.3,100,1124.106079,0.022695,0.001006";

            TelemetryPacket packet =
                new TelemetryPacket(
                    "C-CHEW",
                    1,
                    data,
                    374);

            ReceivedTelemetry receivedTelemetry =
                new ReceivedTelemetry(
                    "C-CHEW;1;" + data + ";374",
                    packet,
                    "127.0.0.1:5000",
                    string.Empty);

            bool eventRaised =
                false;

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
                "C-CHEW",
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

            bool found =
                statistics.TryGetLastPacketNumber(
                    "C-CHEW",
                    out uint sequenceNumber);

            Assert.IsTrue(
                found);

            Assert.AreEqual(
                (uint)1,
                sequenceNumber);

            Assert.IsTrue(
                eventRaised);
        }

        // Tests that an invalid packet is saved as an error
        [TestMethod]
        public async Task ProcessInvalidPacket_SavesErrorAndUpdatesStatistics()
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
                    "127.0.0.1:5000",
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
                "127.0.0.1:5000",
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

        // Tests that unreadable telemetry data is saved as an error
        [TestMethod]
        public async Task ProcessUnreadableTelemetry_SavesError()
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
                    "C-CHEW",
                    2,
                    "invalid telemetry data",
                    0);

            ReceivedTelemetry receivedTelemetry =
                new ReceivedTelemetry(
                    "C-CHEW;2;invalid telemetry data;0",
                    packet,
                    "127.0.0.1:5000",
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

        // Tests that a packet is saved after a temporary database failure
        [TestMethod]
        public async Task ProcessValidPacket_DatabaseRecovers_EventuallySavesTelemetry()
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

            string data =
                "2026-12-03,12:00:00,0.1,0.2,0.3,100,1124.106079,0.022695,0.001006";

            TelemetryPacket packet =
                new TelemetryPacket(
                    "C-CHEW",
                    1,
                    data,
                    374);

            ReceivedTelemetry receivedTelemetry =
                new ReceivedTelemetry(
                    "C-CHEW;1;" + data + ";374",
                    packet,
                    "127.0.0.1:5000",
                    string.Empty);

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

            // Database should show connected again after recovery
            Assert.IsTrue(
                statistics.IsDatabaseConnected);
        }

        // Tests that an unexpected error does not stop processing later packets
        [TestMethod]
        public async Task ProcessPackets_UnexpectedError_ContinuesWithNextPacket()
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

            string data =
                "2026-12-03,12:00:00,0.1,0.2,0.3,100,1124.106079,0.022695,0.001006";

            TelemetryPacket firstPacket =
                new TelemetryPacket(
                    "C-CHEW",
                    1,
                    data,
                    374);

            TelemetryPacket secondPacket =
                new TelemetryPacket(
                    "C-CHEW",
                    2,
                    data,
                    374);

            ReceivedTelemetry firstReceived =
                new ReceivedTelemetry(
                    "C-CHEW;1;" + data + ";374",
                    firstPacket,
                    "127.0.0.1:5000",
                    string.Empty);

            ReceivedTelemetry secondReceived =
                new ReceivedTelemetry(
                    "C-CHEW;2;" + data + ";374",
                    secondPacket,
                    "127.0.0.1:5000",
                    string.Empty);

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

            bool found =
                statistics.TryGetLastPacketNumber(
                    "C-CHEW",
                    out uint sequenceNumber);

            Assert.IsTrue(
                found);

            Assert.AreEqual(
                (uint)2,
                sequenceNumber);
        }

        // Tests that database status becomes disconnected when the database remains unavailable
        [TestMethod]
        public async Task ProcessPackets_DatabaseStaysUnavailable_CanBeCancelled()
        {
            UnavailableTelemetryRepository repository =
                new UnavailableTelemetryRepository();

            SessionStatistics statistics =
                new SessionStatistics();

            Channel<ReceivedTelemetry> channel =
                Channel.CreateUnbounded<ReceivedTelemetry>();

            TelemetryProcessor processor =
                new TelemetryProcessor(
                    repository,
                    statistics,
                    channel);

            string data =
                "2026-12-03,12:00:00,0.1,0.2,0.3,100,1124.106079,0.022695,0.001006";

            TelemetryPacket packet =
                new TelemetryPacket(
                    "C-CHEW",
                    1,
                    data,
                    374);

            ReceivedTelemetry receivedTelemetry =
                new ReceivedTelemetry(
                    "C-CHEW;1;" + data + ";374",
                    packet,
                    "127.0.0.1:5000",
                    string.Empty);

            await channel.Writer.WriteAsync(
                receivedTelemetry);

            using CancellationTokenSource cancellationTokenSource =
                new CancellationTokenSource();

            Task processingTask =
                processor.ProcessPacketsAsync(
                    cancellationTokenSource.Token);

            await Task.Delay(
                100);

            cancellationTokenSource.Cancel();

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

            // Database must show disconnected while it remains unavailable
            Assert.IsFalse(
                statistics.IsDatabaseConnected);
        }

        // Simple fake repository used only by these unit tests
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

            public Task SaveTelemetryAsync(
                string tailNumber,
                uint sequenceNumber,
                TelemetryRecord record)
            {
                TelemetrySaveCount++;

                SavedTailNumber =
                    tailNumber;

                SavedSequenceNumber =
                    sequenceNumber;

                return Task.CompletedTask;
            }

            public Task SaveErrorPacketAsync(
                string rawPacket,
                string sourceEndpoint,
                string reason)
            {
                ErrorSaveCount++;

                SavedRawPacket =
                    rawPacket;

                SavedSourceEndpoint =
                    sourceEndpoint;

                SavedErrorReason =
                    reason;

                return Task.CompletedTask;
            }

            public Task<List<TelemetryRow>> SearchAsync(
                SearchCriteria criteria)
            {
                List<TelemetryRow> results =
                    new List<TelemetryRow>();

                return Task.FromResult(
                    results);
            }

            public Task<List<string>> GetTailNumbersAsync()
            {
                List<string> tailNumbers =
                    new List<string>();

                return Task.FromResult(
                    tailNumbers);
            }
        }

        // Fake repository that fails once before recovering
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

            public Task SaveErrorPacketAsync(
                string rawPacket,
                string sourceEndpoint,
                string reason)
            {
                return Task.CompletedTask;
            }

            public Task<List<TelemetryRow>> SearchAsync(
                SearchCriteria criteria)
            {
                List<TelemetryRow> results =
                    new List<TelemetryRow>();

                return Task.FromResult(
                    results);
            }

            public Task<List<string>> GetTailNumbersAsync()
            {
                List<string> tailNumbers =
                    new List<string>();

                return Task.FromResult(
                    tailNumbers);
            }
        }

        // Fake repository that fails the first packet with an unexpected error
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

                SavedSequenceNumber =
                    sequenceNumber;

                return Task.CompletedTask;
            }

            public Task SaveErrorPacketAsync(
                string rawPacket,
                string sourceEndpoint,
                string reason)
            {
                ErrorSaveCount++;

                return Task.CompletedTask;
            }

            public Task<List<TelemetryRow>> SearchAsync(
                SearchCriteria criteria)
            {
                List<TelemetryRow> results =
                    new List<TelemetryRow>();

                return Task.FromResult(
                    results);
            }

            public Task<List<string>> GetTailNumbersAsync()
            {
                List<string> tailNumbers =
                    new List<string>();

                return Task.FromResult(
                    tailNumbers);
            }
        }

        // Fake repository that remains unavailable
        private class UnavailableTelemetryRepository : ITelemetryRepository
        {
            public int SaveAttemptCount
            {
                get;
                private set;
            }

            public Task SaveTelemetryAsync(
                string tailNumber,
                uint sequenceNumber,
                TelemetryRecord record)
            {
                SaveAttemptCount++;

                throw new DatabaseUnavailableException(
                    "Database remains unavailable");
            }

            public Task SaveErrorPacketAsync(
                string rawPacket,
                string sourceEndpoint,
                string reason)
            {
                throw new DatabaseUnavailableException(
                    "Database remains unavailable");
            }

            public Task<List<TelemetryRow>> SearchAsync(
                SearchCriteria criteria)
            {
                List<TelemetryRow> results =
                    new List<TelemetryRow>();

                return Task.FromResult(
                    results);
            }

            public Task<List<string>> GetTailNumbersAsync()
            {
                List<string> tailNumbers =
                    new List<string>();

                return Task.FromResult(
                    tailNumbers);
            }
        }
    }
}