/*
 * FILE          : TelemetryListenerTests.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Ngoc Hai Nguyen
 * FIRST VERSION : 2026-12-05
 */

using FDMS.Common;
using FDMS.GroundTerminal.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;

namespace FDMS.Tests
{
    /*
     * NAME    : TelemetryListenerTests
     * PURPOSE :
     *     Verifies that TelemetryListener keeps every line it receives from a
     *     transmitter, including lines that PacketSerializer cannot parse. Each
     *     unparseable line must reach the processing channel with its original
     *     text, the sender endpoint, and a reason, so that TelemetryProcessor
     *     can store it in ErrorPackets (TC-14). The listener owns a real socket,
     *     so these tests drive it over a loopback TCP connection.
     */
    [TestClass]
    public class TelemetryListenerTests
    {
        private const string TAIL_NUMBER = "C-CHEW";
        private const string SECOND_TAIL_NUMBER = "C-FGAX";

        private const string VALID_DATA =
            "2026-12-03,12:00:00,0.1,0.2,0.3,100," +
            "1124.106079,0.022695,0.001006";

        private const int VALID_CHECKSUM = 374;

        private const string WRONG_FIELD_COUNT_LINE =
            "C-CHEW;1;only-three-fields";

        private const string WORD_FOR_PACKET_NUMBER_LINE =
            "C-CHEW;SEVEN;2026-12-03,12:00:00,0.1,0.2,0.3,100," +
            "1124.106079,0.022695,0.001006;374";

        private const string GARBAGE_TEXT_LINE =
            "this is not a packet at all";

        private const string LONG_TAIL_NUMBER_LINE =
            "C-WAY-TOO-LONG;1;2026-12-03,12:00:00,0.1,0.2,0.3,100," +
            "1124.106079,0.022695,0.001006;374";

        private const string ODD_SPACING_LINE =
            "C-CHEW ;  7  ; not really data ;  ";

        private const string FIELD_COUNT_REASON =
            "Packet does not contain exactly four fields";

        private const string SEQUENCE_REASON =
            "Packet sequence number is invalid";

        private const string TAIL_NUMBER_REASON =
            "Aircraft tail number is invalid";

        private const string LINE_TERMINATOR = "\n";
        private const int ANY_FREE_PORT = 0;
        private const int READ_TIMEOUT_MS = 10000;
        private const int CONDITION_TIMEOUT_MS = 10000;
        private const int CONDITION_POLL_MS = 20;
        private const int CONNECT_ATTEMPT_LIMIT = 50;
        private const int CONNECT_RETRY_DELAY_MS = 20;
        private const int SINGLE_PACKET = 1;
        private const int TWO_PACKETS = 2;
        private const int THREE_PACKETS = 3;
        private const int NO_CONNECTED_AIRCRAFT = 0;
        private const int ONE_CONNECTED_AIRCRAFT = 1;

        /*
         * FUNCTION    : WrongFieldCountLineIsKeptAsError
         * DESCRIPTION :
         *     Verifies that a line with the wrong number of fields is not
         *     dropped, but reaches the channel as an error carrying its original
         *     text, the sender endpoint, and a reason.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task WrongFieldCountLineIsKeptAsError()
        {
            await AssertLineIsKeptAsErrorAsync(
                WRONG_FIELD_COUNT_LINE,
                FIELD_COUNT_REASON);
        }

        /*
         * FUNCTION    : WordForPacketNumberLineIsKeptAsError
         * DESCRIPTION :
         *     Verifies that a packet whose sequence field holds a word instead
         *     of a number is not dropped, but reaches the channel as an error.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task WordForPacketNumberLineIsKeptAsError()
        {
            await AssertLineIsKeptAsErrorAsync(
                WORD_FOR_PACKET_NUMBER_LINE,
                SEQUENCE_REASON);
        }

        /*
         * FUNCTION    : GarbageTextLineIsKeptAsError
         * DESCRIPTION :
         *     Verifies that a line of plain text with no packet structure at all
         *     is not dropped, but reaches the channel as an error.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task GarbageTextLineIsKeptAsError()
        {
            await AssertLineIsKeptAsErrorAsync(
                GARBAGE_TEXT_LINE,
                FIELD_COUNT_REASON);
        }

        /*
         * FUNCTION    : LongTailNumberLineIsKeptAsError
         * DESCRIPTION :
         *     Verifies that a packet whose tail number is longer than the ten
         *     characters the database allows is kept as an error and is never
         *     presented as a parsed packet.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task LongTailNumberLineIsKeptAsError()
        {
            await AssertLineIsKeptAsErrorAsync(
                LONG_TAIL_NUMBER_LINE,
                TAIL_NUMBER_REASON);
        }

        /*
         * FUNCTION    : RawPacketTextIsPreservedExactly
         * DESCRIPTION :
         *     Verifies that the text kept for an unparseable line is the line
         *     exactly as it arrived, including its unusual spacing, so that the
         *     ErrorPackets row matches what the transmitter actually sent.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task RawPacketTextIsPreservedExactly()
        {
            Channel<ReceivedTelemetry> channel = CreateChannel();
            SessionStatistics statistics = new SessionStatistics();
            int port = FindFreePort();

            TelemetryListener listener =
                CreateListener(
                    port,
                    channel,
                    statistics);

            List<ReceivedTelemetry> received =
                new List<ReceivedTelemetry>();

            try
            {
                StartListening(listener);

                using (TcpClient client = await ConnectAsync(port))
                {
                    await SendLineAsync(
                        client,
                        ODD_SPACING_LINE);

                    received =
                        await ReadTelemetryAsync(
                            channel,
                            SINGLE_PACKET);
                }
            }
            finally
            {
                listener.StopListening();
            }

            Assert.AreEqual(
                ODD_SPACING_LINE,
                received[0].RawPacket);
        }

        /*
         * FUNCTION    : ValidPacketIsParsedAndAircraftIsRegistered
         * DESCRIPTION :
         *     Verifies that a well-formed packet arrives parsed, with no parse
         *     error, and that its aircraft is added to the session statistics
         *     while the transmitter stays connected.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task ValidPacketIsParsedAndAircraftIsRegistered()
        {
            Channel<ReceivedTelemetry> channel = CreateChannel();
            SessionStatistics statistics = new SessionStatistics();
            int port = FindFreePort();

            TelemetryListener listener =
                CreateListener(
                    port,
                    channel,
                    statistics);

            List<ReceivedTelemetry> received =
                new List<ReceivedTelemetry>();

            int connectedWhileOpen = NO_CONNECTED_AIRCRAFT;

            try
            {
                StartListening(listener);

                using (TcpClient client = await ConnectAsync(port))
                {
                    await SendLineAsync(
                        client,
                        BuildValidPacket(
                            TAIL_NUMBER,
                            SINGLE_PACKET));

                    received =
                        await ReadTelemetryAsync(
                            channel,
                            SINGLE_PACKET);

                    connectedWhileOpen =
                        statistics.ConnectedAircraftCount;
                }
            }
            finally
            {
                listener.StopListening();
            }

            Assert.IsNotNull(
                received[0].Packet);

            Assert.AreEqual(
                TAIL_NUMBER,
                received[0].Packet!.TailNumber);

            Assert.AreEqual(
                string.Empty,
                received[0].ParseError);

            Assert.AreEqual(
                ONE_CONNECTED_AIRCRAFT,
                connectedWhileOpen);
        }

        /*
         * FUNCTION    : MixedValidAndInvalidLinesAreAllDelivered
         * DESCRIPTION :
         *     Verifies the central TC-14 requirement: when a transmitter sends a
         *     bad line, a good line, and another bad line, all three reach the
         *     channel in the order they were sent and none of them is dropped.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task MixedValidAndInvalidLinesAreAllDelivered()
        {
            Channel<ReceivedTelemetry> channel = CreateChannel();
            SessionStatistics statistics = new SessionStatistics();
            int port = FindFreePort();

            TelemetryListener listener =
                CreateListener(
                    port,
                    channel,
                    statistics);

            List<ReceivedTelemetry> received =
                new List<ReceivedTelemetry>();

            try
            {
                StartListening(listener);

                using (TcpClient client = await ConnectAsync(port))
                {
                    await SendLineAsync(
                        client,
                        GARBAGE_TEXT_LINE);

                    await SendLineAsync(
                        client,
                        BuildValidPacket(
                            TAIL_NUMBER,
                            SINGLE_PACKET));

                    await SendLineAsync(
                        client,
                        WORD_FOR_PACKET_NUMBER_LINE);

                    received =
                        await ReadTelemetryAsync(
                            channel,
                            THREE_PACKETS);
                }
            }
            finally
            {
                listener.StopListening();
            }

            Assert.AreEqual(
                THREE_PACKETS,
                received.Count);

            // The bad line sent before the good one survived.
            Assert.IsNull(
                received[0].Packet);

            Assert.AreEqual(
                GARBAGE_TEXT_LINE,
                received[0].RawPacket);

            // The good line between them was still parsed normally.
            Assert.IsNotNull(
                received[1].Packet);

            // The bad line sent after the good one survived as well.
            Assert.IsNull(
                received[2].Packet);

            Assert.AreEqual(
                WORD_FOR_PACKET_NUMBER_LINE,
                received[2].RawPacket);
        }

        /*
         * FUNCTION    : TwoTransmittersAreBothDelivered
         * DESCRIPTION :
         *     Verifies that two aircraft connected at the same time are handled
         *     independently, so a bad line from one transmitter does not stop
         *     the packets of the other.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task TwoTransmittersAreBothDelivered()
        {
            Channel<ReceivedTelemetry> channel = CreateChannel();
            SessionStatistics statistics = new SessionStatistics();
            int port = FindFreePort();

            TelemetryListener listener =
                CreateListener(
                    port,
                    channel,
                    statistics);

            List<ReceivedTelemetry> received =
                new List<ReceivedTelemetry>();

            try
            {
                StartListening(listener);

                using (TcpClient firstClient = await ConnectAsync(port))
                {
                    using (TcpClient secondClient = await ConnectAsync(port))
                    {
                        await SendLineAsync(
                            firstClient,
                            GARBAGE_TEXT_LINE);

                        await SendLineAsync(
                            secondClient,
                            BuildValidPacket(
                                SECOND_TAIL_NUMBER,
                                SINGLE_PACKET));

                        received =
                            await ReadTelemetryAsync(
                                channel,
                                TWO_PACKETS);
                    }
                }
            }
            finally
            {
                listener.StopListening();
            }

            bool hasGarbageLine =
                received.Exists(
                    item => item.RawPacket == GARBAGE_TEXT_LINE);

            bool hasSecondAircraft =
                received.Exists(
                    item => (item.Packet != null) &&
                            (item.Packet.TailNumber == SECOND_TAIL_NUMBER));

            Assert.IsTrue(hasGarbageLine);
            Assert.IsTrue(hasSecondAircraft);
        }

        /*
         * FUNCTION    : DisconnectRemovesConnectedAircraft
         * DESCRIPTION :
         *     Verifies that an aircraft is removed from the session statistics
         *     once its transmitter closes the connection.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task DisconnectRemovesConnectedAircraft()
        {
            Channel<ReceivedTelemetry> channel = CreateChannel();
            SessionStatistics statistics = new SessionStatistics();
            int port = FindFreePort();

            TelemetryListener listener =
                CreateListener(
                    port,
                    channel,
                    statistics);

            bool wasRemoved = false;

            try
            {
                StartListening(listener);

                using (TcpClient client = await ConnectAsync(port))
                {
                    await SendLineAsync(
                        client,
                        BuildValidPacket(
                            TAIL_NUMBER,
                            SINGLE_PACKET));

                    await ReadTelemetryAsync(
                        channel,
                        SINGLE_PACKET);
                }

                wasRemoved =
                    await WaitForConditionAsync(
                        () => statistics.ConnectedAircraftCount ==
                              NO_CONNECTED_AIRCRAFT);
            }
            finally
            {
                listener.StopListening();
            }

            Assert.IsTrue(wasRemoved);
        }

        /*
         * FUNCTION    : StopListeningRefusesNewConnections
         * DESCRIPTION :
         *     Verifies that the listener stops accepting transmitters once
         *     StopListening has been called.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task : asynchronous test operation
         */
        [TestMethod]
        public async Task StopListeningRefusesNewConnections()
        {
            Channel<ReceivedTelemetry> channel = CreateChannel();
            SessionStatistics statistics = new SessionStatistics();
            int port = FindFreePort();

            TelemetryListener listener =
                CreateListener(
                    port,
                    channel,
                    statistics);

            StartListening(listener);

            using (TcpClient client = await ConnectAsync(port))
            {
                Assert.IsTrue(client.Connected);
            }

            listener.StopListening();

            bool isRefused =
                await WaitForConnectionRefusedAsync(port);

            Assert.IsTrue(isRefused);
        }

        /*
         * FUNCTION    : AssertLineIsKeptAsErrorAsync
         * DESCRIPTION :
         *     Sends one line that PacketSerializer cannot parse and checks that
         *     it reaches the channel unparsed, with its original text, a sender
         *     endpoint, and the expected reason.
         * PARAMETERS :
         *     string packetLine     : line to send to the listener
         *     string expectedReason : reason the parser is expected to give
         * RETURNS     :
         *     Task : asynchronous assertion operation
         */
        private static async Task AssertLineIsKeptAsErrorAsync(
            string packetLine,
            string expectedReason)
        {
            Channel<ReceivedTelemetry> channel = CreateChannel();
            SessionStatistics statistics = new SessionStatistics();
            int port = FindFreePort();

            TelemetryListener listener =
                CreateListener(
                    port,
                    channel,
                    statistics);

            List<ReceivedTelemetry> received =
                new List<ReceivedTelemetry>();

            try
            {
                StartListening(listener);

                using (TcpClient client = await ConnectAsync(port))
                {
                    await SendLineAsync(
                        client,
                        packetLine);

                    received =
                        await ReadTelemetryAsync(
                            channel,
                            SINGLE_PACKET);
                }
            }
            finally
            {
                listener.StopListening();
            }

            // The line was kept rather than dropped.
            Assert.AreEqual(
                SINGLE_PACKET,
                received.Count);

            // It is reported unparsed, so the processor stores it as an error.
            Assert.IsNull(
                received[0].Packet);

            // The text is exactly what the transmitter sent.
            Assert.AreEqual(
                packetLine,
                received[0].RawPacket);

            Assert.AreEqual(
                expectedReason,
                received[0].ParseError);

            // The sender endpoint is recorded for the ErrorPackets row.
            Assert.AreNotEqual(
                string.Empty,
                received[0].SourceEndpoint);
        }

        /*
         * FUNCTION    : BuildValidPacket
         * DESCRIPTION :
         *     Builds a packet string that PacketSerializer accepts, including a
         *     checksum that matches its telemetry values.
         * PARAMETERS :
         *     string tailNumber  : aircraft tail number to use
         *     int sequenceNumber : packet sequence number to use
         * RETURNS     :
         *     string : a valid packet without a line terminator
         */
        private static string BuildValidPacket(
            string tailNumber,
            int sequenceNumber)
        {
            string separator =
                SharedSettings.PacketFieldSeparator.ToString();

            string packetLine =
                tailNumber +
                separator +
                sequenceNumber +
                separator +
                VALID_DATA +
                separator +
                VALID_CHECKSUM;

            return packetLine;
        }

        /*
         * FUNCTION    : CreateChannel
         * DESCRIPTION :
         *     Creates the unbounded channel the listener writes received
         *     telemetry into.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Channel<ReceivedTelemetry> : a new empty channel
         */
        private static Channel<ReceivedTelemetry> CreateChannel()
        {
            return Channel.CreateUnbounded<ReceivedTelemetry>();
        }

        /*
         * FUNCTION    : CreateListener
         * DESCRIPTION :
         *     Creates a listener bound to the given port with the real checksum
         *     calculator, so the tests exercise the production parsing path.
         * PARAMETERS :
         *     int port                                 : TCP port to listen on
         *     Channel<ReceivedTelemetry> packetChannel : channel to write into
         *     SessionStatistics statistics             : statistics to update
         * RETURNS     :
         *     TelemetryListener : the listener under test
         */
        private static TelemetryListener CreateListener(
            int port,
            Channel<ReceivedTelemetry> packetChannel,
            SessionStatistics statistics)
        {
            return new TelemetryListener(
                port,
                packetChannel,
                statistics,
                new ChecksumCalculator());
        }

        /*
         * FUNCTION    : StartListening
         * DESCRIPTION :
         *     Starts the listener in the background. StartListeningAsync binds
         *     the socket before its first await, so the port is already open
         *     when this method returns.
         * PARAMETERS :
         *     TelemetryListener listener : the listener to start
         * RETURNS     :
         *     None
         */
        private static void StartListening(TelemetryListener listener)
        {
            _ = listener.StartListeningAsync();
        }

        /*
         * FUNCTION    : FindFreePort
         * DESCRIPTION :
         *     Asks the operating system for an unused loopback port, so the
         *     tests never collide with the port 5000 the real ground terminal
         *     uses, or with another test running beside them.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     int : a port number that was free a moment ago
         */
        private static int FindFreePort()
        {
            TcpListener portProbe =
                new TcpListener(
                    IPAddress.Loopback,
                    ANY_FREE_PORT);

            portProbe.Start();

            int port =
                ((IPEndPoint)portProbe.LocalEndpoint).Port;

            portProbe.Stop();

            return port;
        }

        /*
         * FUNCTION    : ConnectAsync
         * DESCRIPTION :
         *     Connects a test transmitter to the listener, retrying briefly so
         *     the test does not depend on how quickly the socket becomes ready.
         * PARAMETERS :
         *     int port : port the listener is using
         * RETURNS     :
         *     Task<TcpClient> : the connected client
         */
        private static async Task<TcpClient> ConnectAsync(int port)
        {
            TcpClient? client = null;
            int attempt = 0;

            while ((client == null) &&
                   (attempt < CONNECT_ATTEMPT_LIMIT))
            {
                attempt++;

                try
                {
                    TcpClient candidate = new TcpClient();

                    await candidate.ConnectAsync(
                        IPAddress.Loopback,
                        port);

                    client = candidate;
                }
                catch (SocketException)
                {
                    // The listener has not finished opening the port yet.
                    await Task.Delay(CONNECT_RETRY_DELAY_MS);
                }
            }

            Assert.IsNotNull(
                client,
                "The listener never accepted a connection.");

            return client;
        }

        /*
         * FUNCTION    : SendLineAsync
         * DESCRIPTION :
         *     Sends one newline-terminated line to the listener, exactly as a
         *     transmitter would.
         * PARAMETERS :
         *     TcpClient client  : connected test transmitter
         *     string packetLine : line to send, without its terminator
         * RETURNS     :
         *     Task : asynchronous send operation
         */
        private static async Task SendLineAsync(
            TcpClient client,
            string packetLine)
        {
            byte[] lineBytes =
                Encoding.UTF8.GetBytes(
                    packetLine + LINE_TERMINATOR);

            NetworkStream networkStream = client.GetStream();

            await networkStream.WriteAsync(
                lineBytes,
                CancellationToken.None);

            await networkStream.FlushAsync();
        }

        /*
         * FUNCTION    : ReadTelemetryAsync
         * DESCRIPTION :
         *     Reads the expected number of messages from the channel, failing
         *     the test if they do not arrive before the timeout. Waiting on the
         *     messages themselves keeps these tests free of fixed delays.
         * PARAMETERS :
         *     Channel<ReceivedTelemetry> channel : channel the listener writes to
         *     int expectedCount                  : number of messages to wait for
         * RETURNS     :
         *     Task<List<ReceivedTelemetry>> : the messages in arrival order
         */
        private static async Task<List<ReceivedTelemetry>> ReadTelemetryAsync(
            Channel<ReceivedTelemetry> channel,
            int expectedCount)
        {
            List<ReceivedTelemetry> received =
                new List<ReceivedTelemetry>();

            using (CancellationTokenSource timeout =
                new CancellationTokenSource(READ_TIMEOUT_MS))
            {
                try
                {
                    while (received.Count < expectedCount)
                    {
                        ReceivedTelemetry item =
                            await channel.Reader.ReadAsync(
                                timeout.Token);

                        received.Add(item);
                    }
                }
                catch (OperationCanceledException)
                {
                    Assert.Fail(
                        "Expected " +
                        expectedCount +
                        " message(s) but only " +
                        received.Count +
                        " arrived before the timeout.");
                }
            }

            return received;
        }

        /*
         * FUNCTION    : WaitForConditionAsync
         * DESCRIPTION :
         *     Waits until a condition becomes true or the timeout expires, so a
         *     test that watches background work needs no fixed delay.
         * PARAMETERS :
         *     Func<bool> condition : the condition to watch
         * RETURNS     :
         *     Task<bool> : true when the condition became true in time
         */
        private static async Task<bool> WaitForConditionAsync(
            Func<bool> condition)
        {
            bool isMet = false;
            int waited = 0;

            while (!isMet &&
                   (waited < CONDITION_TIMEOUT_MS))
            {
                isMet = condition();

                if (!isMet)
                {
                    await Task.Delay(CONDITION_POLL_MS);

                    waited = waited + CONDITION_POLL_MS;
                }
            }

            return isMet;
        }

        /*
         * FUNCTION    : WaitForConnectionRefusedAsync
         * DESCRIPTION :
         *     Waits until the port stops accepting connections, which is how a
         *     stopped listener behaves.
         * PARAMETERS :
         *     int port : port the listener was using
         * RETURNS     :
         *     Task<bool> : true when a connection attempt was refused in time
         */
        private static async Task<bool> WaitForConnectionRefusedAsync(int port)
        {
            bool isRefused = false;
            int attempt = 0;

            while (!isRefused &&
                   (attempt < CONNECT_ATTEMPT_LIMIT))
            {
                attempt++;

                try
                {
                    using (TcpClient client = new TcpClient())
                    {
                        await client.ConnectAsync(
                            IPAddress.Loopback,
                            port);
                    }

                    await Task.Delay(CONNECT_RETRY_DELAY_MS);
                }
                catch (SocketException)
                {
                    isRefused = true;
                }
            }

            return isRefused;
        }
    }
}
