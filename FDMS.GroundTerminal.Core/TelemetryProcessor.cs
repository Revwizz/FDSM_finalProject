using FDMS.Common;
using System.Threading.Channels;

namespace FDMS.GroundTerminal.Core
{
    // Class to process telemetry packets received by the ground terminal
    public class TelemetryProcessor
    {
        private readonly ITelemetryRepository telemetryRepository;
        private readonly SessionStatistics sessionStatistics;
        private readonly Channel<ReceivedTelemetry> packetChannel;

        private readonly Queue<ReceivedTelemetry> pendingPackets =
            new Queue<ReceivedTelemetry>();

        private const int DatabaseRetryDelayMilliseconds = 1000;
        private const int MaximumDatabaseRetryAttempts = 3;

        // Event to notify subscribers when valid telemetry has been processed
        public event Action<TelemetryPacket, TelemetryRecord>? TelemetryProcessed;

        // Constructor to initialize the telemetry processor
        public TelemetryProcessor(
            ITelemetryRepository telemetryRepository,
            SessionStatistics sessionStatistics,
            Channel<ReceivedTelemetry> packetChannel)
        {
            this.telemetryRepository =
                telemetryRepository;

            this.sessionStatistics =
                sessionStatistics;

            this.packetChannel =
                packetChannel;
        }

        // Processes telemetry messages from the packet channel
        public async Task ProcessPacketsAsync(
            CancellationToken cancellationToken = default)
        {
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    // Move newly received packets into the pending queue
                    while (packetChannel.Reader.TryRead(
                        out ReceivedTelemetry? newPacket))
                    {
                        if (newPacket != null)
                        {
                            sessionStatistics.RecordReceivedPacket();

                            pendingPackets.Enqueue(
                                newPacket);
                        }
                    }

                    // Wait for a new packet when there is nothing to process
                    if (pendingPackets.Count == 0)
                    {
                        bool hasMorePackets =
                            await packetChannel.Reader.WaitToReadAsync(
                                cancellationToken);

                        if (!hasMorePackets)
                        {
                            break;
                        }

                        continue;
                    }

                    // Always process the oldest packet first
                    ReceivedTelemetry receivedTelemetry =
                        pendingPackets.Peek();

                    bool wasProcessed =
                        await ProcessTelemetryAsync(
                            receivedTelemetry,
                            cancellationToken);

                    if (wasProcessed)
                    {
                        // Remove the packet only after processing succeeds
                        pendingPackets.Dequeue();
                    }
                    else
                    {
                        // Keep the packet and try again later
                        await Task.Delay(
                            DatabaseRetryDelayMilliseconds,
                            cancellationToken);
                    }
                }
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                // Processing was stopped by the application
            }
        }

        // Processes one telemetry message
        private async Task<bool> ProcessTelemetryAsync(
            ReceivedTelemetry receivedTelemetry,
            CancellationToken cancellationToken)
        {
            try
            {
                if (receivedTelemetry.Packet != null)
                {
                    bool isDataValid =
                        TelemetryRecord.TryParse(
                            receivedTelemetry.Packet.Data,
                            out TelemetryRecord? record);

                    if (isDataValid &&
                        record != null)
                    {
                        bool isSaved =
                            await TrySaveTelemetryAsync(
                                receivedTelemetry.Packet.TailNumber,
                                receivedTelemetry.Packet.SequenceNumber,
                                record,
                                cancellationToken);

                        if (!isSaved)
                        {
                            return false;
                        }

                        sessionStatistics.RecordGoodPacket();

                        sessionStatistics.UpdateLastPacketNumber(
                            receivedTelemetry.Packet.TailNumber,
                            receivedTelemetry.Packet.SequenceNumber);

                        Action<TelemetryPacket, TelemetryRecord>? handler =
                            TelemetryProcessed;

                        if (handler != null)
                        {
                            handler(
                                receivedTelemetry.Packet,
                                record);
                        }
                    }
                    else
                    {
                        bool isSaved =
                            await TrySaveErrorPacketAsync(
                                receivedTelemetry.RawPacket,
                                receivedTelemetry.SourceEndpoint,
                                "Telemetry data could not be read",
                                cancellationToken);

                        if (!isSaved)
                        {
                            return false;
                        }

                        sessionStatistics.RecordBadPacket();
                    }
                }
                else
                {
                    bool isSaved =
                        await TrySaveErrorPacketAsync(
                            receivedTelemetry.RawPacket,
                            receivedTelemetry.SourceEndpoint,
                            receivedTelemetry.ParseError,
                            cancellationToken);

                    if (!isSaved)
                    {
                        return false;
                    }

                    sessionStatistics.RecordBadPacket();
                }
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                bool isSaved =
                    await TrySaveErrorPacketAsync(
                        receivedTelemetry.RawPacket,
                        receivedTelemetry.SourceEndpoint,
                        "Unexpected processing error: " +
                        exception.Message,
                        cancellationToken);

                if (!isSaved)
                {
                    return false;
                }

                sessionStatistics.RecordBadPacket();
            }

            return true;
        }

        // Tries to save telemetry a limited number of times
        private async Task<bool> TrySaveTelemetryAsync(
            string tailNumber,
            uint sequenceNumber,
            TelemetryRecord record,
            CancellationToken cancellationToken)
        {
            for (int attempt = 1;
                 attempt <= MaximumDatabaseRetryAttempts;
                 attempt++)
            {
                try
                {
                    await telemetryRepository.SaveTelemetryAsync(
                        tailNumber,
                        sequenceNumber,
                        record);

                    sessionStatistics.SetDatabaseConnected(
                        true);

                    return true;
                }
                catch (DatabaseUnavailableException)
                {
                    sessionStatistics.SetDatabaseConnected(
                        false);

                    if (attempt < MaximumDatabaseRetryAttempts)
                    {
                        await Task.Delay(
                            DatabaseRetryDelayMilliseconds,
                            cancellationToken);
                    }
                }
            }

            return false;
        }

        // Tries to save an error packet a limited number of times
        private async Task<bool> TrySaveErrorPacketAsync(
            string rawPacket,
            string sourceEndpoint,
            string reason,
            CancellationToken cancellationToken)
        {
            for (int attempt = 1;
                 attempt <= MaximumDatabaseRetryAttempts;
                 attempt++)
            {
                try
                {
                    await telemetryRepository.SaveErrorPacketAsync(
                        rawPacket,
                        sourceEndpoint,
                        reason);

                    sessionStatistics.SetDatabaseConnected(
                        true);

                    return true;
                }
                catch (DatabaseUnavailableException)
                {
                    sessionStatistics.SetDatabaseConnected(
                        false);

                    if (attempt < MaximumDatabaseRetryAttempts)
                    {
                        await Task.Delay(
                            DatabaseRetryDelayMilliseconds,
                            cancellationToken);
                    }
                }
            }

            return false;
        }
    }
}