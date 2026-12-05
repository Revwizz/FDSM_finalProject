/*
 * FILE          : TcpPacketSender.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Sends telemetry packets to the ground terminal over a TCP connection, each packet ends with a newline so the ground terminal
 *   can read one packet per line.
 */
using System.Net.Sockets;
using System.Text;

namespace FDMS.Transmitter.Core
{
    public class TcpPacketSender : IPacketSender
    {
        // Connection timeout for 5 sec
        private const int CONNECT_TIMEOUT_SECONDS = 5;

        // Private fields for the TCP connection 
        private TcpClient? client = null;
        private StreamWriter? writer = null;

        //
        // FUNCTION    : ConnectAsync
        // DESCRIPTION : Closes any old connection first, then connects to the ground terminal, and prepares a writer that sends each packet straight away.
        //               Gives up after 5 seconds so the window never looks frozen.
        // PARAMETERS  : string ipAddress - ground terminal IP address
        //               int port - ground terminal port
        // RETURNS     : Task, Throws IOException if the connection failed
        //
        public async Task ConnectAsync(string ipAddress, int port)
        {
            Disconnect();

            client = new TcpClient();

            // Send small packets immediately instead of waiting to group them
            client.NoDelay = true;

            try
            {
                await client.ConnectAsync(ipAddress, port).WaitAsync(TimeSpan.FromSeconds(CONNECT_TIMEOUT_SECONDS));
            }
            catch (SocketException ex)
            {
                Disconnect();

                throw new IOException($"Could not connect to the ground terminal at {ipAddress}: {port}", ex);
            }
            catch (TimeoutException ex)
            {
                Disconnect();

                throw new IOException($"Connection to {ipAddress}:{port} timed out.", ex);
            }

            writer = new StreamWriter(client.GetStream(), new UTF8Encoding(false));
            writer.NewLine = "\n";
            writer.AutoFlush = true;
        }


        //
        // FUNCTION    : SendAsync
        // DESCRIPTION : Sends one packet followed by a newline.
        // PARAMETERS  : string packet - packet text built by PacketSerializer
        // RETURNS     : Task, Throws InvalidOperationException if not connected, IOException if the connection is lost
        //
        public async Task SendAsync(string packet)
        {
            if (writer == null)
            {
                throw new InvalidOperationException("Not connected to the ground terminal.");
            }

            await writer.WriteLineAsync(packet);
        }

        //
        // FUNCTION    : Disconnect
        // DESCRIPTION : Closes the writer and the TCP connection if they are open.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        public void Disconnect()
        {
            if (writer != null)
            {
                try
                {
                    writer.Dispose();
                }
                catch (IOException)
                {

                }

                writer = null;
            }

            if (client != null)
            {
                client.Dispose();
                client = null;
            }
        }

        //
        // FUNCTION    : Dispose
        // DESCRIPTION : Releases the connection when the sender is no longer used
        // PARAMETERS  : None
        // RETURNS     : None
        //
        public void Dispose()
        {
            Disconnect();
        }
    }
}
