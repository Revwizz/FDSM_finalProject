/*
 * FILE          : IPacketSender.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Interface for anything that sends packets to the ground terminal, lets TransmissionService use the real TCP sender or a fake sender in tests.
 */

namespace FDMS.Transmitter.Core
{
    public interface IPacketSender : IDisposable
    {
        //
        // FUNCTION    : ConnectAsync
        // DESCRIPTION : Closes any old connection first, then connects to the ground terminal, and prepares a writer that sends each packet straight away.
        //               Gives up after 5 seconds so the window never looks frozen.
        // PARAMETERS  : string ipAddress - ground terminal IP address
        //               int port - ground terminal port
        // RETURNS     : Task, Throws IOException if the connection failed
        //
        Task ConnectAsync(string ipAddress, int port);

        //
        // FUNCTION    : SendAsync
        // DESCRIPTION : Sends one packet followed by a newline.
        // PARAMETERS  : string packet - packet text built by PacketSerializer
        // RETURNS     : Task, Throws InvalidOperationException if not connected, IOException if the connection is lost
        //
        Task SendAsync(string packet);
    }
}
