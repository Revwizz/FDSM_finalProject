/*
 * FILE          : TransmissionServiceTests.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-05
 * DESCRIPTION   : Unit tests for TransmissionService: 
 *                 Valid lines are sent as packets in correct format in M1.
 *                 A bad line is skipped, counted , and does notuse a seqence num
 *                 If GT cannot be reached, the status shows Disconnected
 */
using FDMS.Transmitter.Core;
using FDMS.Tests.Fakes;

namespace FDMS.Tests
{
    [TestClass]
    public class TransmissionServiceTests
    {
        // Line 1 of C_CHEW.dat, valid line
        private const string VALID_LINE = "2026-09-05, 9:40:57, -0.022142, 0.058109, 0.345075, 2252.778320, 3987.080566, -0.072016, -0.006201,";

        // A line with only 5 values
        private const string BAD_LINE = "2026-09-05, 9:40:57, 1.0, 2.0, 3.0,";

        // Expectexd result
        private const string EXPECTED_FIRST_PACKET = "C-CHEW;1;2026-09-05,9:40:57,-0.022142,0.058109,0.345075,2252.778320,3987.080566,-0.072016,-0.006201;1329";

        //
        // FUNCTION    : GetSequence
        // DESCRIPTION : Returns the sequence number field of a packet.
        // PARAMETERS  : string packet - packet text "Tail;Seq;Data;Checksum"
        // RETURNS     : string - the sequence number
        //
        private static string GetSequence(string packet)
        {
            return packet.Split(';')[1];
        }

        //
        // FUNCTION    : StartAsync_ValidLines_SendsPacketsInM1Format
        // DESCRIPTION : Sends two valid lines and checks the first packet is exactly same format from M1 and the second has sequence number 2.
        // PARAMETERS  : None
        // RETURNS     : Task
        //
        [TestMethod]
        public async Task StartAsync_ValidLines_SendsPacketsInM1Format()
        {
            FakePacketSender sender = new FakePacketSender();
            TransmissionService service = new TransmissionService(sender, 0);
            service.LoadSource(new FakeTelemetrySource("C-CHEW", VALID_LINE, VALID_LINE));

            await service.StartAsync("127.0.0.1", 5000);

            Assert.AreEqual(2, sender.SentPackets.Count);
            Assert.AreEqual(EXPECTED_FIRST_PACKET, sender.SentPackets[0]);
            Assert.AreEqual("2", GetSequence(sender.SentPackets[1]));
            Assert.IsTrue(service.StatusText.StartsWith("Done"));
        }

        //
        // FUNCTION    : StartAsync_BadLine_IsSkippedAndCounted
        // DESCRIPTION : Sends 2 valid lines and one bad lines and checks the bad line is not sent, is counted once, and does not use a sequence number.
        // PARAMETERS  : None
        // RETURNS     : Task
        //
        [TestMethod]
        public async Task StartAsync_BadLine_IsSkippedAndCounted()
        {
            FakePacketSender sender = new FakePacketSender();
            TransmissionService service = new TransmissionService(sender, 0);
            service.LoadSource(new FakeTelemetrySource("C-CHEW", VALID_LINE, BAD_LINE, VALID_LINE));

            await service.StartAsync("127.0.0.1", 5000);

            Assert.AreEqual(2, sender.SentPackets.Count);
            Assert.AreEqual(1, service.ErrorCount);

            // The bad line does not use up a sequence number
            Assert.AreEqual("2", GetSequence(sender.SentPackets[1]));
        }

        //
        // FUNCTION    : StartAsync_ConnectFails_ShowsDisconnectedAndSendsNothing
        // DESCRIPTION : Makes the fake sender fail to connect and checks the status is Disconnected, nothing is sent.
        // PARAMETERS  : None
        // RETURNS     : Task
        //
        [TestMethod]
        public async Task StartAsync_ConnectFails_ShowsDisconnectedAndSendsNothing()
        {
            FakePacketSender sender = new FakePacketSender();
            sender.FailConnect = true;
            TransmissionService service = new TransmissionService(sender, 0);
            service.LoadSource(new FakeTelemetrySource("C-CHEW", VALID_LINE));

            await service.StartAsync("127.0.0.1", 5000);

            Assert.AreEqual(0, sender.SentPackets.Count);
            Assert.IsTrue(service.StatusText.StartsWith("Disconnected"));
            Assert.IsFalse(service.IsRunning);

            // Proves the service really tried to connect 
            Assert.AreEqual(1, sender.ConnectAttempts);
        }
    }
}

