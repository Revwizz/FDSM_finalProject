/*
 * FILE          : FakePacketSender.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-05
 * DESCRIPTION   : Fake packet sender for unit tests, it keeps every packet in a list, and it can pretend the connection fails
 */
using FDMS.Transmitter.Core;

namespace FDMS.Tests.Fakes
{
    public class FakePacketSender : IPacketSender
    {
        private readonly List<string> sentPackets = new List<string>();
        private int connectAttempts = 0;

        // Every packet that was "sent" successfully, in order
        public List<string> SentPackets
        {
            get { return sentPackets; }
        }

        // How many times ConnectAsync was called - to prove the service really tried
        public int ConnectAttempts
        {
            get { return connectAttempts; }
        }

        // true = ConnectAsync throws IOException = GT not running
        public bool FailConnect { get; set; } = false;

        //
        // FUNCTION    : ConnectAsync
        // DESCRIPTION : Counts the attempt, then pretends to connect or throws IOException if FailConnect is true.
        // PARAMETERS  : string ipAddress - not used
        //               int port - not used
        // RETURNS     : Task
        //
        public Task ConnectAsync(string ipAddress, int port)
        {

            connectAttempts++;

            if (FailConnect)
            {
                throw new IOException("Fake connection failure");
            }

            return Task.CompletedTask;
        }

        //
        // FUNCTION    : SendAsync
        // DESCRIPTION : Stores the packet in the list instead of sending it.
        // PARAMETERS  : string packet - the packet text
        // RETURNS     : Task
        //
        public Task SendAsync(string packet)
        {
            sentPackets.Add(packet);

            return Task.CompletedTask;
        }

        //
        // FUNCTION    : Dispose
        // DESCRIPTION : Nothing to close in the fake.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        public void Dispose()
        {
        }
    }
}
