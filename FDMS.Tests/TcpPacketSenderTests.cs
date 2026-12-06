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

                        byte[] buffer = new byte[100];
                        int byteCount = await fakeGroundTerminal.GetStream().ReadAsync(buffer, 0, buffer.Length);
                        string received = Encoding.UTF8.GetString(buffer, 0, byteCount);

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
            int port = GetFreePort();
            bool threwIOException = false;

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

            Assert.IsTrue(threwIOException);
        }
    }
}
