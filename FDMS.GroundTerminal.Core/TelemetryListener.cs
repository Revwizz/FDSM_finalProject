/*
 * FILE          : TelemetryListener.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

using FDMS.Common;
using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;

namespace FDMS.GroundTerminal.Core
{
    /*
     * NAME    : TelemetryListener
     * PURPOSE :
     *     Accepts TCP connections from aircraft transmitters, validates each
     *     line-oriented packet, and places received telemetry into the shared
     *     processing channel.
     */
    public class TelemetryListener
    {
        private readonly TcpListener tcpListener;
        private readonly Channel<ReceivedTelemetry> packetChannel;
        private readonly SessionStatistics sessionStatistics;
        private readonly IChecksumCalculator checksumCalculator;

        private bool isListening = false;

        /*
         * FUNCTION    : TelemetryListener
         * DESCRIPTION :
         *     Initializes the TCP listener and its processing dependencies.
         * PARAMETERS :
         *     int port                            : TCP listening port
         *     Channel<ReceivedTelemetry> packetChannel : packet channel
         *     SessionStatistics sessionStatistics : shared session statistics
         *     IChecksumCalculator checksumCalculator : checksum implementation
         * RETURNS     :
         *     None
         */
        public TelemetryListener(
            int port,
            Channel<ReceivedTelemetry> packetChannel,
            SessionStatistics sessionStatistics,
            IChecksumCalculator checksumCalculator)
        {
            tcpListener =
                new TcpListener(
                    IPAddress.Any,
                    port);

            this.packetChannel = packetChannel;
            this.sessionStatistics = sessionStatistics;
            this.checksumCalculator = checksumCalculator;
        }

        /*
         * FUNCTION    : StartListeningAsync
         * DESCRIPTION :
         *     Starts the TCP listener and accepts aircraft connections until
         *     StopListening is called.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous listener operation
         */
        public async Task StartListeningAsync()
        {
            tcpListener.Start();
            isListening = true;

            while (isListening)
            {
                try
                {
                    TcpClient client =
                        await tcpListener.AcceptTcpClientAsync();

                    // Handle each transmitter independently so new clients can connect.
                    _ = HandleClientAsync(client);
                }
                catch (SocketException)
                {
                    if (isListening)
                    {
                        throw;
                    }
                }
                catch (ObjectDisposedException)
                {
                    if (isListening)
                    {
                        throw;
                    }
                }
            }
        }

        /*
         * FUNCTION    : HandleClientAsync
         * DESCRIPTION :
         *     Reads newline-delimited packets from one connected transmitter
         *     and writes each result to the processing channel.
         * PARAMETERS :
         *     TcpClient client : connected aircraft transmitter
         * RETURNS     :
         *     Task : asynchronous client handling operation
         */
        private async Task HandleClientAsync(TcpClient client)
        {
            string tailNumber = string.Empty;

            try
            {
                using (client)
                {
                    NetworkStream networkStream =
                        client.GetStream();

                    using (StreamReader reader =
                        new StreamReader(networkStream))
                    {
                        string? packetData = null;

                        while ((packetData =
                            await reader.ReadLineAsync()) != null)
                        {
                            TelemetryPacket? packet = null;
                            string parseError = string.Empty;

                            bool isPacketValid =
                                PacketSerializer.TryParse(
                                    packetData,
                                    checksumCalculator,
                                    out packet,
                                    out parseError);

                            string sourceEndpoint =
                                GetSourceEndpoint(client);

                            if (isPacketValid &&
                                (packet != null) &&
                                (tailNumber == string.Empty))
                            {
                                tailNumber =
                                    packet.TailNumber;

                                sessionStatistics.AddConnectedAircraft(
                                    tailNumber);
                            }

                            ReceivedTelemetry receivedTelemetry =
                                new ReceivedTelemetry(
                                    packetData,
                                    packet,
                                    sourceEndpoint,
                                    parseError);

                            await packetChannel.Writer.WriteAsync(
                                receivedTelemetry);
                        }
                    }
                }
            }
            catch (IOException)
            {
                // The transmitter connection ended unexpectedly.
            }
            catch (SocketException)
            {
                // The transmitter socket connection ended unexpectedly.
            }
            catch (Exception)
            {
                /*
                 * This task is started without being awaited, so anything that
                 * escaped here would end up in a faulted task that nobody reads,
                 * and the reason this transmitter stopped would be lost. One
                 * transmitter must never disturb the listener or the other
                 * transmitters, so its connection is closed quietly here and the
                 * aircraft is removed from the statistics by the finally block.
                 */
            }
            finally
            {
                if (tailNumber != string.Empty)
                {
                    sessionStatistics.RemoveConnectedAircraft(
                        tailNumber);
                }
            }
        }

        /*
         * FUNCTION    : GetSourceEndpoint
         * DESCRIPTION :
         *     Converts the remote endpoint of a connected client to text.
         * PARAMETERS :
         *     TcpClient client : connected aircraft transmitter
         * RETURNS     :
         *     string : remote endpoint text or an empty string when unavailable
         */
        private static string GetSourceEndpoint(TcpClient client)
        {
            string sourceEndpoint = string.Empty;

            if (client.Client.RemoteEndPoint != null)
            {
                string? endpointText =
                    client.Client.RemoteEndPoint.ToString();

                if (endpointText != null)
                {
                    sourceEndpoint = endpointText;
                }
            }

            return sourceEndpoint;
        }

        /*
         * FUNCTION    : StopListening
         * DESCRIPTION :
         *     Stops accepting new transmitter connections.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        public void StopListening()
        {
            isListening = false;
            tcpListener.Stop();
        }
    }
}
