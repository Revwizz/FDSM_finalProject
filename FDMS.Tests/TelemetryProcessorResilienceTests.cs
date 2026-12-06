/*
 * FILE          : TelemetryProcessorResilienceTests.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Ngoc Hai Nguyen
 * FIRST VERSION : 2026-12-05
 */

using FDMS.Common;
using FDMS.GroundTerminal.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Threading.Channels;

namespace FDMS.Tests
{
    /*
     * NAME    : TelemetryProcessorResilienceTests
     * PURPOSE :
     *     Verifies that an unexpected error while handling one packet counts
     *     that packet as bad and lets the processing loop carry on with the
     *     packets behind it, while a database outage still keeps packets queued
     *     so that nothing is lost. These tests sit beside TelemetryProcessorTests,
     *     which covers the normal processing paths.
     */
    [TestClass]
    public class TelemetryProcessorResilienceTests
    {
        private const string TAIL_NUMBER = "C-CHEW";
        private const string SOURCE_ENDPOINT = "127.0.0.1:5000";

        private const string VALID_DATA =
            "2026-12-03,12:00:00,0.1,0.2,0.3,100," +
            "1124.106079,0.022695,0.001006";

        private const int VALID_CHECKSUM = 374;
        private const int PROCESSING_TIMEOUT_MS = 30000;
        private const int NO_PACKETS = 0;
        private const int ONE_PACKET = 1;
        private const int TWO_PACKETS = 2;
        private const int FIRST_SEQUENCE = 1;
        private const int SECOND_SEQUENCE = 2;
        private const int FAIL_ONCE = 1;

        /*
         * FUNCTION    : UnexpectedSaveErrorCountsBadAndKeepsProcessing
         * DESCRIPTION :
         *     Verifies that when saving telemetry throws an error that is not a
         *     database outage, the packet is counted as bad and the next packet
         *     is still processed normally.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task UnexpectedSaveErrorCountsBadAndKeepsProcessing()
        {
            FakeTelemetryRepository repository =
                new FakeTelemetryRepository();

            repository.FailTelemetrySaves(
                FAIL_ONCE,
                new InvalidOperationException(
                    "Unexpected failure while saving telemetry."));

            SessionStatistics statistics = new SessionStatistics();

            Channel<ReceivedTelemetry> channel =
                CreateChannelWithPackets(
                    FIRST_SEQUENCE,
                    SECOND_SEQUENCE);

            TelemetryProcessor processor =
                new TelemetryProcessor(
                    repository,
                    statistics,
                    channel);

            await RunProcessorAsync(processor);

            // The failing packet became an ErrorPackets row and was counted bad.
            Assert.AreEqual(
                ONE_PACKET,
                repository.ErrorSaveCount);

            Assert.AreEqual(
                ONE_PACKET,
                statistics.BadPackets);

            // The packet behind it was still processed.
            Assert.AreEqual(
                ONE_PACKET,
                statistics.GoodPackets);

            Assert.AreEqual(
                TWO_PACKETS,
                statistics.ReceivedPackets);
        }

        /*
         * FUNCTION    : ErrorPacketSaveFailureDoesNotStopProcessing
         * DESCRIPTION :
         *     Verifies the case that used to end the processing loop: the
         *     telemetry save fails, and storing the error record fails as well
         *     for a reason that is not a database outage. The packet must be
         *     counted as bad and dropped so the packets behind it keep moving.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task ErrorPacketSaveFailureDoesNotStopProcessing()
        {
            FakeTelemetryRepository repository =
                new FakeTelemetryRepository();

            repository.FailTelemetrySaves(
                FAIL_ONCE,
                new InvalidOperationException(
                    "Unexpected failure while saving telemetry."));

            repository.FailEveryErrorSave(
                new InvalidOperationException(
                    "The error packet cannot be stored either."));

            SessionStatistics statistics = new SessionStatistics();

            Channel<ReceivedTelemetry> channel =
                CreateChannelWithPackets(
                    FIRST_SEQUENCE,
                    SECOND_SEQUENCE);

            TelemetryProcessor processor =
                new TelemetryProcessor(
                    repository,
                    statistics,
                    channel);

            // Before the fix this call threw and the loop ended for good.
            await RunProcessorAsync(processor);

            // The packet that could not be stored anywhere is still counted bad.
            Assert.AreEqual(
                ONE_PACKET,
                statistics.BadPackets);

            // The packet behind it was processed instead of being blocked.
            Assert.AreEqual(
                ONE_PACKET,
                statistics.GoodPackets);

            Assert.AreEqual(
                TWO_PACKETS,
                statistics.ReceivedPackets);
        }

        /*
         * FUNCTION    : DatabaseOutageKeepsPacketUntilTheSaveSucceeds
         * DESCRIPTION :
         *     Verifies that the existing database-outage behaviour is unchanged:
         *     a DatabaseUnavailableException leaves the packet queued and it is
         *     saved once the database answers again, with nothing counted bad.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task DatabaseOutageKeepsPacketUntilTheSaveSucceeds()
        {
            FakeTelemetryRepository repository =
                new FakeTelemetryRepository();

            repository.FailTelemetrySaves(
                FAIL_ONCE,
                new DatabaseUnavailableException(
                    "Database unavailable after 3 attempts."));

            SessionStatistics statistics = new SessionStatistics();

            Channel<ReceivedTelemetry> channel =
                CreateChannelWithPackets(
                    FIRST_SEQUENCE);

            TelemetryProcessor processor =
                new TelemetryProcessor(
                    repository,
                    statistics,
                    channel);

            await RunProcessorAsync(processor);

            // The packet was kept and saved, not turned into an error.
            Assert.AreEqual(
                ONE_PACKET,
                statistics.GoodPackets);

            Assert.AreEqual(
                NO_PACKETS,
                statistics.BadPackets);

            Assert.AreEqual(
                NO_PACKETS,
                repository.ErrorSaveCount);

            Assert.IsTrue(
                statistics.IsDatabaseConnected);
        }

        /*
         * FUNCTION    : RunProcessorAsync
         * DESCRIPTION :
         *     Runs the processing loop until it finishes, failing the test if it
         *     does not finish in time. A loop that never ended would otherwise
         *     hang the whole test run.
         * PARAMETERS :
         *     TelemetryProcessor processor : the processor under test
         * RETURNS     :
         *     Task : asynchronous processing operation
         */
        private static async Task RunProcessorAsync(
            TelemetryProcessor processor)
        {
            Task processing = processor.ProcessPacketsAsync();

            Task finished =
                await Task.WhenAny(
                    processing,
                    Task.Delay(PROCESSING_TIMEOUT_MS));

            Assert.AreSame(
                processing,
                finished,
                "The processing loop did not finish in time.");

            // Awaiting it again surfaces any error the loop ended with.
            await processing;
        }

        /*
         * FUNCTION    : CreateChannelWithPackets
         * DESCRIPTION :
         *     Builds a completed channel holding one valid packet for each
         *     sequence number given, so the processor stops once it has handled
         *     them all.
         * PARAMETERS :
         *     int[] sequenceNumbers : sequence number of each packet to queue
         * RETURNS     :
         *     Channel<ReceivedTelemetry> : the completed channel
         */
        private static Channel<ReceivedTelemetry> CreateChannelWithPackets(
            params int[] sequenceNumbers)
        {
            Channel<ReceivedTelemetry> channel =
                Channel.CreateUnbounded<ReceivedTelemetry>();

            foreach (int sequenceNumber in sequenceNumbers)
            {
                channel.Writer.TryWrite(
                    CreateValidTelemetry(sequenceNumber));
            }

            channel.Writer.Complete();

            return channel;
        }

        /*
         * FUNCTION    : CreateValidTelemetry
         * DESCRIPTION :
         *     Builds one received message holding a packet that passes
         *     validation, so that any failure in a test comes from the fake
         *     repository rather than from the packet itself.
         * PARAMETERS :
         *     int sequenceNumber : packet sequence number to use
         * RETURNS     :
         *     ReceivedTelemetry : the received message
         */
        private static ReceivedTelemetry CreateValidTelemetry(
            int sequenceNumber)
        {
            TelemetryPacket packet =
                new TelemetryPacket(
                    TAIL_NUMBER,
                    (uint)sequenceNumber,
                    VALID_DATA,
                    VALID_CHECKSUM);

            ReceivedTelemetry receivedTelemetry =
                new ReceivedTelemetry(
                    PacketSerializer.Build(packet),
                    packet,
                    SOURCE_ENDPOINT,
                    string.Empty);

            return receivedTelemetry;
        }

        /*
         * NAME    : FakeTelemetryRepository
         * PURPOSE :
         *     Stands in for the database so a test can make a save fail in a
         *     chosen way, and can count how many saves were attempted.
         */
        private class FakeTelemetryRepository : ITelemetryRepository
        {
            private int telemetrySaveCount = 0;
            private int errorSaveCount = 0;
            private int telemetryFailuresRemaining = 0;
            private Exception? telemetryFailure = null;
            private Exception? errorSaveFailure = null;

            public int TelemetrySaveCount
            {
                get
                {
                    return telemetrySaveCount;
                }
            }

            public int ErrorSaveCount
            {
                get
                {
                    return errorSaveCount;
                }
            }

            /*
             * FUNCTION    : FailTelemetrySaves
             * DESCRIPTION :
             *     Makes the next few telemetry saves throw the given error, and
             *     lets every save after that succeed.
             * PARAMETERS :
             *     int failureCount  : how many saves should fail
             *     Exception failure : the error to throw
             * RETURNS     :
             *     None
             */
            public void FailTelemetrySaves(
                int failureCount,
                Exception failure)
            {
                telemetryFailuresRemaining = failureCount;
                telemetryFailure = failure;
            }

            /*
             * FUNCTION    : FailEveryErrorSave
             * DESCRIPTION :
             *     Makes every attempt to store an error packet throw, which is
             *     what happens when the account cannot write to ErrorPackets.
             * PARAMETERS :
             *     Exception failure : the error to throw
             * RETURNS     :
             *     None
             */
            public void FailEveryErrorSave(Exception failure)
            {
                errorSaveFailure = failure;
            }

            /*
             * FUNCTION    : SaveTelemetryAsync
             * DESCRIPTION :
             *     Records the save attempt and throws while failures remain.
             * PARAMETERS :
             *     string tailNumber      : aircraft tail number
             *     uint sequenceNumber    : packet sequence number
             *     TelemetryRecord record : telemetry values
             * RETURNS     :
             *     Task : completed when the save has been handled
             */
            public Task SaveTelemetryAsync(
                string tailNumber,
                uint sequenceNumber,
                TelemetryRecord record)
            {
                telemetrySaveCount++;

                if ((telemetryFailuresRemaining > 0) &&
                    (telemetryFailure != null))
                {
                    telemetryFailuresRemaining--;

                    throw telemetryFailure;
                }

                return Task.CompletedTask;
            }

            /*
             * FUNCTION    : SaveErrorPacketAsync
             * DESCRIPTION :
             *     Records the error save and throws when the test asked for
             *     error saves to fail.
             * PARAMETERS :
             *     string rawPacket      : original packet text
             *     string sourceEndpoint : network source of the packet
             *     string reason         : failure reason
             * RETURNS     :
             *     Task : completed when the save has been handled
             */
            public Task SaveErrorPacketAsync(
                string rawPacket,
                string sourceEndpoint,
                string reason)
            {
                if (errorSaveFailure != null)
                {
                    throw errorSaveFailure;
                }

                errorSaveCount++;

                return Task.CompletedTask;
            }

            /*
             * FUNCTION    : SearchAsync
             * DESCRIPTION :
             *     Returns no rows, because these tests never search.
             * PARAMETERS :
             *     SearchCriteria criteria : requested search filters
             * RETURNS     :
             *     Task<List<TelemetryRow>> : an empty list
             */
            public Task<List<TelemetryRow>> SearchAsync(
                SearchCriteria criteria)
            {
                return Task.FromResult(
                    new List<TelemetryRow>());
            }

            /*
             * FUNCTION    : GetTailNumbersAsync
             * DESCRIPTION :
             *     Returns no tail numbers, because these tests never search.
             * PARAMETERS :
             *     None
             * RETURNS     :
             *     Task<List<string>> : an empty list
             */
            public Task<List<string>> GetTailNumbersAsync()
            {
                return Task.FromResult(
                    new List<string>());
            }
        }
    }
}
