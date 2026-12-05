/*
 * FILE          : PacketSerializerTests.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

using FDMS.Common;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FDMS.Tests
{
    /*
     * NAME    : PacketSerializerTests
     * PURPOSE :
     *     Verifies packet serialization and validation for valid, malformed,
     *     and hostile-looking telemetry packet input.
     */
    [TestClass]
    public class PacketSerializerTests
    {
        private const string kTailNumber = "C-CHEW";

        private const string kValidData =
            "2026-09-05,9:40:57,-0.022142,0.058109,0.345075," +
            "2252.778320,3987.080566,-0.072016,-0.006201";

        private const int kValidChecksum = 1329;

        /*
         * FUNCTION    : BuildReturnsExpectedPacket
         * DESCRIPTION :
         *     Verifies that Build creates the expected FDMS packet string.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void BuildReturnsExpectedPacket()
        {
            TelemetryPacket packet =
                new TelemetryPacket(
                    kTailNumber,
                    1,
                    kValidData,
                    kValidChecksum);

            string result =
                PacketSerializer.Build(packet);

            string expected =
                kTailNumber +
                ";1;" +
                kValidData +
                ";" +
                kValidChecksum;

            Assert.AreEqual(
                expected,
                result);
        }

        /*
         * FUNCTION    : ValidPacketParsesSuccessfully
         * DESCRIPTION :
         *     Verifies that a correctly formatted packet is accepted.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void ValidPacketParsesSuccessfully()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            string packetData =
                kTailNumber +
                ";1;" +
                kValidData +
                ";" +
                kValidChecksum;

            TelemetryPacket? packet = null;
            string reason = string.Empty;

            bool result =
                PacketSerializer.TryParse(
                    packetData,
                    calculator,
                    out packet,
                    out reason);

            Assert.IsTrue(result);
            Assert.IsNotNull(packet);

            Assert.AreEqual(
                string.Empty,
                reason);
        }

        /*
         * FUNCTION    : WrongChecksumIsRejected
         * DESCRIPTION :
         *     Verifies that a packet with an incorrect checksum is rejected.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void WrongChecksumIsRejected()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            string packetData =
                kTailNumber +
                ";1;" +
                kValidData +
                ";1330";

            TelemetryPacket? packet = null;
            string reason = string.Empty;

            bool result =
                PacketSerializer.TryParse(
                    packetData,
                    calculator,
                    out packet,
                    out reason);

            Assert.IsFalse(result);
            Assert.IsNull(packet);
            Assert.IsFalse(string.IsNullOrEmpty(reason));
        }

        /*
         * FUNCTION    : ThreeFieldsAreRejected
         * DESCRIPTION :
         *     Verifies that a packet containing only three fields is rejected.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void ThreeFieldsAreRejected()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            string packetData =
                kTailNumber +
                ";1;" +
                kValidData;

            TelemetryPacket? packet = null;
            string reason = string.Empty;

            bool result =
                PacketSerializer.TryParse(
                    packetData,
                    calculator,
                    out packet,
                    out reason);

            Assert.IsFalse(result);
            Assert.IsNull(packet);
            Assert.IsFalse(string.IsNullOrEmpty(reason));
        }

        /*
         * FUNCTION    : InvalidSequenceIsRejected
         * DESCRIPTION :
         *     Verifies that a non-numeric sequence number is rejected.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void InvalidSequenceIsRejected()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            string packetData =
                kTailNumber +
                ";two;" +
                kValidData +
                ";" +
                kValidChecksum;

            TelemetryPacket? packet = null;
            string reason = string.Empty;

            bool result =
                PacketSerializer.TryParse(
                    packetData,
                    calculator,
                    out packet,
                    out reason);

            Assert.IsFalse(result);
            Assert.IsNull(packet);
            Assert.IsFalse(string.IsNullOrEmpty(reason));
        }

        /*
         * FUNCTION    : EightValuesAreRejected
         * DESCRIPTION :
         *     Verifies that telemetry data containing only eight values is
         *     rejected.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void EightValuesAreRejected()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            string shortData =
                "2026-09-05,9:40:57,-0.022142,0.058109,0.345075," +
                "2252.778320,3987.080566,-0.072016";

            string packetData =
                kTailNumber +
                ";3;" +
                shortData +
                ";" +
                kValidChecksum;

            TelemetryPacket? packet = null;
            string reason = string.Empty;

            bool result =
                PacketSerializer.TryParse(
                    packetData,
                    calculator,
                    out packet,
                    out reason);

            Assert.IsFalse(result);
            Assert.IsNull(packet);
            Assert.IsFalse(string.IsNullOrEmpty(reason));
        }

        /*
         * FUNCTION    : GarbageTextIsRejected
         * DESCRIPTION :
         *     Verifies that arbitrary text is rejected without an exception.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void GarbageTextIsRejected()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            string packetData = "hello world";

            TelemetryPacket? packet = null;
            string reason = string.Empty;

            bool result =
                PacketSerializer.TryParse(
                    packetData,
                    calculator,
                    out packet,
                    out reason);

            Assert.IsFalse(result);
            Assert.IsNull(packet);
            Assert.IsFalse(string.IsNullOrEmpty(reason));
        }

        /*
         * FUNCTION    : LongTailNumberIsRejected
         * DESCRIPTION :
         *     Verifies that a tail number longer than the permitted database
         *     field length is rejected.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void LongTailNumberIsRejected()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            string packetData =
                "C-TOO-LONG-TAIL;1;" +
                kValidData +
                ";" +
                kValidChecksum;

            TelemetryPacket? packet = null;
            string reason = string.Empty;

            bool result =
                PacketSerializer.TryParse(
                    packetData,
                    calculator,
                    out packet,
                    out reason);

            Assert.IsFalse(result);
            Assert.IsNull(packet);

            Assert.AreEqual(
                "Aircraft tail number is invalid",
                reason);
        }

        /*
         * FUNCTION    : FiveFieldsAreRejected
         * DESCRIPTION :
         *     Verifies that a packet containing an extra field is rejected.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void FiveFieldsAreRejected()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            string packetData =
                kTailNumber +
                ";1;" +
                kValidData +
                ";" +
                kValidChecksum +
                ";EXTRA";

            TelemetryPacket? packet = null;
            string reason = string.Empty;

            bool result =
                PacketSerializer.TryParse(
                    packetData,
                    calculator,
                    out packet,
                    out reason);

            Assert.IsFalse(result);
            Assert.IsNull(packet);

            Assert.AreEqual(
                "Packet does not contain exactly four fields",
                reason);
        }

        /*
         * FUNCTION    : SpacesOnlyAreRejected
         * DESCRIPTION :
         *     Verifies that whitespace-only packet data is rejected.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void SpacesOnlyAreRejected()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            string packetData = "     ";

            TelemetryPacket? packet = null;
            string reason = string.Empty;

            bool result =
                PacketSerializer.TryParse(
                    packetData,
                    calculator,
                    out packet,
                    out reason);

            Assert.IsFalse(result);
            Assert.IsNull(packet);

            Assert.AreEqual(
                "Packet does not contain exactly four fields",
                reason);
        }

        /*
         * FUNCTION    : SqlLikeTextIsRejected
         * DESCRIPTION :
         *     Verifies that SQL-like text is safely rejected as malformed
         *     packet data before it can reach the repository.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void SqlLikeTextIsRejected()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            string packetData =
                "C-CHEW';DROP TABLE Aircraft;--";

            TelemetryPacket? packet = null;
            string reason = string.Empty;

            bool result =
                PacketSerializer.TryParse(
                    packetData,
                    calculator,
                    out packet,
                    out reason);

            Assert.IsFalse(result);
            Assert.IsNull(packet);

            Assert.AreEqual(
                "Packet does not contain exactly four fields",
                reason);
        }
    }
}
