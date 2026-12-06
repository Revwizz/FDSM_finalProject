/*
 * FILE          : TcpPacketSenderTests.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-05
 * DESCRIPTION   : Unit tests for TcpPacketSender:
 *                 A sent packet arrives exactly as "packet\n".
 *                 If nothing is listening, ConnectAsync throws IOException.
 */
using System.Net;
using System.Net.Sockets;
using System.Text;
using FDMS.Transmitter.Core;

namespace FDMS.Tests
{
    [TestClass]
    public class TcpPacketSenderTests
    {
        // Longest time a single read may wait, so a test can never hang
        private const int READ_TIMEOUT_SECONDS = 5;

        // How many free ports to try in the refusal test
        private const int MAX_PORT_ATTEMPTS = 3;

        //
        // FUNCTION    : GetFreePort
        // DESCRIPTION : Finds a port that nothing is listening on.
        // PARAMETERS  : None
        // RETURNS     : int, a free port number
        //
        private static int GetFreePort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();

            return port;
        }

        //
        // FUNCTION    : SendAsync_PacketArrivesWithNewlineAndNoExtraBytes
        // DESCRIPTION : Connects to a local listener - fake ground terminal, sends one packet and checks the bytes received are exactly the packet + "\n".
        // PARAMETERS  : None
        // RETURNS     : Task
        //
        [TestMethod]
        public async Task SendAsync_PacketArrivesWithNewlineAndNoExtraBytes()
        {
            // Port 0 = let Windows pick any free port
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;

            try
            {
                using (TcpPacketSender sender = new TcpPacketSender())
                {
                    Task<TcpClient> acceptTask = listener.AcceptTcpClientAsync();
                    await sender.ConnectAsync("127.0.0.1", port);

                    using (TcpClient fakeGroundTerminal = await acceptTask)
                    {
                        await sender.SendAsync("C-CHEW;1;data;1329");

                        NetworkStream stream = fakeGroundTerminal.GetStream();
                        byte[] buffer = new byte[100];
                        string received = string.Empty;
                        bool isConnectionClosed = false;

                        // TCP may deliver the packet in pieces, so keep reading until the newline arrives.
                        // Each read waits at most READ_TIMEOUT_SECONDS; if nothing comes, throws TimeoutException and the test fails instead of hanging.
                        while (!received.Contains('\n') && !isConnectionClosed)
                        {
                            int byteCount = await stream.ReadAsync(buffer, 0, buffer.Length).WaitAsync(TimeSpan.FromSeconds(READ_TIMEOUT_SECONDS));

                            if (byteCount == 0)
                            {
                                isConnectionClosed = true;
                            }
                            else
                            {
                                received += Encoding.UTF8.GetString(buffer, 0, byteCount);
                            }
                        }

                        // Exactly the packet + "\n": no "\r\n" and no hidden BOM bytes at the start
                        Assert.AreEqual("C-CHEW;1;data;1329\n", received);
                    }
                }
            }
            finally
            {
                listener.Stop();
            }
        }

        //
        // FUNCTION    : ConnectAsync_NothingListening_ThrowsIOException
        // DESCRIPTION : Connects to a port with nothing listening - ground terminal not running and checks that IOException is thrown.
        // PARAMETERS  : None
        // RETURNS     : Task
        //
        [TestMethod]
        public async Task ConnectAsync_NothingListening_ThrowsIOException()
        {
            bool threwIOException = false;
            int attempt = 0;

            while(!threwIOException && attempt < MAX_PORT_ATTEMPTS)
            {
                attempt++;
                int port = GetFreePort();

                using (TcpPacketSender sender = new TcpPacketSender())
                {
                    try
                    {
                        await sender.ConnectAsync("127.0.0.1", port);
                    }
                    catch (IOException)
                    {
                        threwIOException = true;
                    }
                }
            }


            Assert.IsTrue(threwIOException);
        }
    }
}
