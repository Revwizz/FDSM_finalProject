/*
 * FILE          : TelemetryProcessor.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

using FDMS.Common;
using System.Threading.Channels;

namespace FDMS.GroundTerminal.Core
{
    /*
     * NAME    : TelemetryProcessor
     * PURPOSE :
     *     Processes telemetry messages in arrival order, records session
     *     statistics, saves valid and invalid packets through the repository,
     *     and preserves packets while the database is temporarily unavailable.
     */
    public class TelemetryProcessor
    {
        private const int DATABASE_RETRY_DELAY_MS = 1000;
        private const int MAX_DATABASE_RETRY_ATTEMPTS = 3;

        private readonly ITelemetryRepository telemetryRepository;
        private readonly SessionStatistics sessionStatistics;
        private readonly Channel<ReceivedTelemetry> packetChannel;

        private readonly Queue<ReceivedTelemetry> pendingPackets =
            new Queue<ReceivedTelemetry>();

        public event Action<TelemetryPacket, TelemetryRecord>?
            TelemetryProcessed;

        /*
         * FUNCTION    : TelemetryProcessor
         * DESCRIPTION :
         *     Initializes the processor with its repository, shared statistics,
         *     and incoming telemetry channel.
         * PARAMETERS :
         *     ITelemetryRepository telemetryRepository : data-access contract
         *     SessionStatistics sessionStatistics      : shared session state
         *     Channel<ReceivedTelemetry> packetChannel : incoming messages
         * RETURNS     :
         *     None
         */
        public TelemetryProcessor(
            ITelemetryRepository telemetryRepository,
            SessionStatistics sessionStatistics,
            Channel<ReceivedTelemetry> packetChannel)
        {
            this.telemetryRepository = telemetryRepository;
            this.sessionStatistics = sessionStatistics;
            this.packetChannel = packetChannel;
        }

        /*
         * FUNCTION    : ProcessPacketsAsync
         * DESCRIPTION :
         *     Moves received messages to a FIFO pending queue and processes the
         *     oldest message first. Packets remain queued during database
         *     outages and processing can be cancelled during application exit.
         * PARAMETERS :
         *     CancellationToken cancellationToken : processing cancellation
         * RETURNS     :
         *     Task : asynchronous packet-processing operation
         */
        public async Task ProcessPacketsAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    QueueReceivedPackets();

                    if (pendingPackets.Count == 0)
                    {
                        bool hasMorePackets =
                            await packetChannel.Reader.WaitToReadAsync(
                                cancellationToken);

                        if (!hasMorePackets)
                        {
                            break;
                        }
                    }
                    else
                    {
                        ReceivedTelemetry receivedTelemetry =
                            pendingPackets.Peek();

                        bool wasProcessed =
                            await ProcessTelemetryAsync(
                                receivedTelemetry,
                                cancellationToken);

                        if (wasProcessed)
                        {
                            pendingPackets.Dequeue();
                        }
                        else
                        {
                            await Task.Delay(
                                DATABASE_RETRY_DELAY_MS,
                                cancellationToken);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                // Application shutdown requested cancellation.
            }
        }

        /*
         * FUNCTION    : QueueReceivedPackets
         * DESCRIPTION :
         *     Moves all currently available channel messages to the FIFO
         *     pending queue and counts each message once as received.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        private void QueueReceivedPackets()
        {
            ReceivedTelemetry? receivedTelemetry = null;

            while (packetChannel.Reader.TryRead(
                out receivedTelemetry))
            {
                if (receivedTelemetry != null)
                {
                    sessionStatistics.RecordReceivedPacket();

                    pendingPackets.Enqueue(
                        receivedTelemetry);
                }
            }
        }

        /*
         * FUNCTION    : ProcessTelemetryAsync
         * DESCRIPTION :
         *     Processes one received message and records an unexpected
         *     processing failure as an error packet when possible.
         * PARAMETERS :
         *     ReceivedTelemetry receivedTelemetry : message to process
         *     CancellationToken cancellationToken : processing cancellation
         * RETURNS     :
         *     Task<bool> : true when the message has been fully handled
         */
        private async Task<bool> ProcessTelemetryAsync(
            ReceivedTelemetry receivedTelemetry,
            CancellationToken cancellationToken)
        {
            bool wasProcessed = false;

            try
            {
                if (receivedTelemetry.Packet != null)
                {
                    wasProcessed =
                        await ProcessParsedPacketAsync(
                            receivedTelemetry,
                            cancellationToken);
                }
                else
                {
                    wasProcessed =
                        await SaveErrorAndRecordBadAsync(
                            receivedTelemetry.RawPacket,
                            receivedTelemetry.SourceEndpoint,
                            receivedTelemetry.ParseError,
                            cancellationToken);
                }
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                string reason =
                    "Unexpected processing error: " +
                    exception.Message;

                wasProcessed =
                    await RecordUnprocessablePacketAsync(
                        receivedTelemetry,
                        reason,
                        cancellationToken);
            }

            return wasProcessed;
        }

        /*
         * FUNCTION    : RecordUnprocessablePacketAsync
         * DESCRIPTION :
         *     Stores the error record for a packet whose normal handling has
         *     already failed. A database outage leaves the packet queued so that
         *     nothing is lost, but any other failure would repeat on every
         *     attempt, so the packet is counted as bad and allowed to leave the
         *     queue. This keeps one unexpected error from stopping the processing
         *     loop and blocking every packet behind it.
         * PARAMETERS :
         *     ReceivedTelemetry receivedTelemetry : message that could not be handled
         *     string reason                       : failure reason to store
         *     CancellationToken cancellationToken : processing cancellation
         * RETURNS     :
         *     Task<bool> : true when the packet may leave the pending queue
         */
        private async Task<bool> RecordUnprocessablePacketAsync(
            ReceivedTelemetry receivedTelemetry,
            string reason,
            CancellationToken cancellationToken)
        {
            bool wasProcessed = false;

            try
            {
                wasProcessed =
                    await SaveErrorAndRecordBadAsync(
                        receivedTelemetry.RawPacket,
                        receivedTelemetry.SourceEndpoint,
                        reason,
                        cancellationToken);
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                /*
                 * The error record itself cannot be stored, and the cause is not
                 * a database outage, so trying again would fail in the same way.
                 * The packet is counted as bad and dropped so that the packets
                 * behind it keep being processed.
                 */
                sessionStatistics.RecordBadPacket();

                wasProcessed = true;
            }

            return wasProcessed;
        }

        /*
         * FUNCTION    : ProcessParsedPacketAsync
         * DESCRIPTION :
         *     Parses the telemetry payload of a structurally valid packet and
         *     either saves the record or stores the packet as an error.
         * PARAMETERS :
         *     ReceivedTelemetry receivedTelemetry : message containing packet
         *     CancellationToken cancellationToken : processing cancellation
         * RETURNS     :
         *     Task<bool> : true when the message has been fully handled
         */
        private async Task<bool> ProcessParsedPacketAsync(
            ReceivedTelemetry receivedTelemetry,
            CancellationToken cancellationToken)
        {
            bool wasProcessed = false;

            TelemetryRecord? record = null;

            bool isDataValid =
                TelemetryRecord.TryParse(
                    receivedTelemetry.Packet!.Data,
                    out record);

            if (isDataValid && (record != null))
            {
                wasProcessed =
                    await SaveValidPacketAsync(
                        receivedTelemetry.Packet,
                        record,
                        cancellationToken);
            }
            else
            {
                wasProcessed =
                    await SaveErrorAndRecordBadAsync(
                        receivedTelemetry.RawPacket,
                        receivedTelemetry.SourceEndpoint,
                        "Telemetry data could not be read",
                        cancellationToken);
            }

            return wasProcessed;
        }

        /*
         * FUNCTION    : SaveValidPacketAsync
         * DESCRIPTION :
         *     Saves one valid telemetry packet and updates statistics and
         *     subscribers only after the database save succeeds.
         * PARAMETERS :
         *     TelemetryPacket packet             : validated packet
         *     TelemetryRecord record             : parsed telemetry values
         *     CancellationToken cancellationToken : processing cancellation
         * RETURNS     :
         *     Task<bool> : true when the database save succeeds
         */
        private async Task<bool> SaveValidPacketAsync(
            TelemetryPacket packet,
            TelemetryRecord record,
            CancellationToken cancellationToken)
        {
            bool isSaved =
                await TrySaveTelemetryAsync(
                    packet.TailNumber,
                    packet.SequenceNumber,
                    record,
                    cancellationToken);

            if (isSaved)
            {
                sessionStatistics.RecordGoodPacket();

                sessionStatistics.UpdateLastPacketNumber(
                    packet.TailNumber,
                    packet.SequenceNumber);

                Action<TelemetryPacket, TelemetryRecord>? handler =
                    TelemetryProcessed;

                if (handler != null)
                {
                    handler(
                        packet,
                        record);
                }
            }

            return isSaved;
        }

        /*
         * FUNCTION    : SaveErrorAndRecordBadAsync
         * DESCRIPTION :
         *     Saves one error packet and increments the bad-packet count only
         *     after the error record has been stored successfully.
         * PARAMETERS :
         *     string rawPacket                  : original packet text
         *     string sourceEndpoint             : remote endpoint
         *     string reason                     : failure reason
         *     CancellationToken cancellationToken : processing cancellation
         * RETURNS     :
         *     Task<bool> : true when the error record is stored
         */
        private async Task<bool> SaveErrorAndRecordBadAsync(
            string rawPacket,
            string sourceEndpoint,
            string reason,
            CancellationToken cancellationToken)
        {
            bool isSaved =
                await TrySaveErrorPacketAsync(
                    rawPacket,
                    sourceEndpoint,
                    reason,
                    cancellationToken);

            if (isSaved)
            {
                sessionStatistics.RecordBadPacket();
            }

            return isSaved;
        }

        /*
         * FUNCTION    : TrySaveTelemetryAsync
         * DESCRIPTION :
         *     Attempts a telemetry database save a limited number of times.
         *     Database status is marked disconnected on availability failures
         *     and connected again after a successful save.
         * PARAMETERS :
         *     string tailNumber                  : aircraft tail number
         *     uint sequenceNumber                : packet sequence number
         *     TelemetryRecord record             : telemetry values
         *     CancellationToken cancellationToken : processing cancellation
         * RETURNS     :
         *     Task<bool> : true when the save succeeds within this retry cycle
         */
        private async Task<bool> TrySaveTelemetryAsync(
            string tailNumber,
            uint sequenceNumber,
            TelemetryRecord record,
            CancellationToken cancellationToken)
        {
            bool isSaved = false;
            int attempt = 1;

            while ((attempt <= MAX_DATABASE_RETRY_ATTEMPTS) &&
                   !isSaved)
            {
                try
                {
                    await telemetryRepository.SaveTelemetryAsync(
                        tailNumber,
                        sequenceNumber,
                        record);

                    sessionStatistics.SetDatabaseConnected(
                        true);

                    isSaved = true;
                }
                catch (DatabaseUnavailableException)
                {
                    sessionStatistics.SetDatabaseConnected(
                        false);

                    if (attempt < MAX_DATABASE_RETRY_ATTEMPTS)
                    {
                        await Task.Delay(
                            DATABASE_RETRY_DELAY_MS,
                            cancellationToken);
                    }
                }

                attempt++;
            }

            return isSaved;
        }

        /*
         * FUNCTION    : TrySaveErrorPacketAsync
         * DESCRIPTION :
         *     Attempts an error-packet database save a limited number of times.
         *     Database status is updated after failures and successful saves.
         * PARAMETERS :
         *     string rawPacket                   : original packet text
         *     string sourceEndpoint              : remote endpoint
         *     string reason                      : failure reason
         *     CancellationToken cancellationToken : processing cancellation
         * RETURNS     :
         *     Task<bool> : true when the save succeeds within this retry cycle
         */
        private async Task<bool> TrySaveErrorPacketAsync(
            string rawPacket,
            string sourceEndpoint,
            string reason,
            CancellationToken cancellationToken)
        {
            bool isSaved = false;
            int attempt = 1;

            while ((attempt <= MAX_DATABASE_RETRY_ATTEMPTS) &&
                   !isSaved)
            {
                try
                {
                    await telemetryRepository.SaveErrorPacketAsync(
                        rawPacket,
                        sourceEndpoint,
                        reason);

                    sessionStatistics.SetDatabaseConnected(
                        true);

                    isSaved = true;
                }
                catch (DatabaseUnavailableException)
                {
                    sessionStatistics.SetDatabaseConnected(
                        false);

                    if (attempt < MAX_DATABASE_RETRY_ATTEMPTS)
                    {
                        await Task.Delay(
                            DATABASE_RETRY_DELAY_MS,
                            cancellationToken);
                    }
                }

                attempt++;
            }

            return isSaved;
        }
    }
}
