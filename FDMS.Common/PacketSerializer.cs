/*
 * FILE          : PacketSerializer.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

using System.Globalization;

namespace FDMS.Common
{
    /*
     * NAME    : PacketSerializer
     * PURPOSE :
     *     Builds FDMS packet strings and validates packet strings received by
     *     the ground terminal.
     */
    public static class PacketSerializer
    {
        private const int kPacketFieldCount = 4;
        private const int kTailNumberFieldIndex = 0;
        private const int kSequenceFieldIndex = 1;
        private const int kDataFieldIndex = 2;
        private const int kChecksumFieldIndex = 3;
        private const int kMaxTailNumberLength = 10;

        /*
         * FUNCTION    : Build
         * DESCRIPTION :
         *     Builds a packet string in Tail;Sequence;Data;Checksum format.
         * PARAMETERS :
         *     TelemetryPacket packet : packet values to serialize
         * RETURNS     :
         *     string : serialized packet without a network line terminator
         */
        public static string Build(TelemetryPacket packet)
        {
            string sequenceNumber =
                packet.SequenceNumber.ToString(
                    CultureInfo.InvariantCulture);

            string checksum =
                packet.Checksum.ToString(
                    CultureInfo.InvariantCulture);

            string separator =
                SharedSettings.PacketFieldSeparator.ToString();

            string packetData =
                packet.TailNumber +
                separator +
                sequenceNumber +
                separator +
                packet.Data +
                separator +
                checksum;

            return packetData;
        }

        /*
         * FUNCTION    : TryParse
         * DESCRIPTION :
         *     Parses a packet string and validates its structure, tail number,
         *     sequence number, telemetry values, and checksum.
         * PARAMETERS :
         *     string packetData                    : packet text to validate
         *     IChecksumCalculator checksumCalculator : checksum implementation
         *     out TelemetryPacket? packet          : parsed packet on success
         *     out string reason                    : rejection reason on failure
         * RETURNS     :
         *     bool : true when the complete packet is valid
         */
        public static bool TryParse(
            string packetData,
            IChecksumCalculator checksumCalculator,
            out TelemetryPacket? packet,
            out string reason)
        {
            bool isValid = true;

            packet = null;
            reason = string.Empty;

            string tailNumber = string.Empty;
            uint sequenceNumber = 0;
            string data = string.Empty;
            int checksum = 0;
            TelemetryRecord? record = null;

            string cleanPacketData =
                packetData.TrimEnd(
                    '\r',
                    '\n');

            string[] packetFields =
                cleanPacketData.Split(
                    SharedSettings.PacketFieldSeparator);

            if (packetFields.Length != kPacketFieldCount)
            {
                isValid = false;
                reason =
                    "Packet does not contain exactly four fields";
            }

            if (isValid)
            {
                tailNumber =
                    packetFields[kTailNumberFieldIndex];

                if (string.IsNullOrWhiteSpace(tailNumber) ||
                    (tailNumber.Length > kMaxTailNumberLength))
                {
                    isValid = false;
                    reason =
                        "Aircraft tail number is invalid";
                }
            }

            if (isValid)
            {
                bool isSequenceValid =
                    uint.TryParse(
                        packetFields[kSequenceFieldIndex],
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out sequenceNumber);

                if (!isSequenceValid)
                {
                    isValid = false;
                    reason =
                        "Packet sequence number is invalid";
                }
            }

            if (isValid)
            {
                data =
                    packetFields[kDataFieldIndex];

                bool isChecksumValid =
                    int.TryParse(
                        packetFields[kChecksumFieldIndex],
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out checksum);

                if (!isChecksumValid)
                {
                    isValid = false;
                    reason =
                        "Checksum is invalid";
                }
            }

            if (isValid)
            {
                bool isDataValid =
                    TelemetryRecord.TryParse(
                        data,
                        out record);

                if (!isDataValid || (record == null))
                {
                    isValid = false;
                    reason =
                        "Telemetry data does not contain nine readable values";
                }
            }

            if (isValid && (record != null))
            {
                int calculatedChecksum =
                    checksumCalculator.Calculate(
                        record);

                if (calculatedChecksum != checksum)
                {
                    isValid = false;
                    reason =
                        "Checksum mismatch (got " +
                        checksum +
                        ", expected " +
                        calculatedChecksum +
                        ")";
                }
            }

            if (isValid)
            {
                packet =
                    new TelemetryPacket(
                        tailNumber,
                        sequenceNumber,
                        data,
                        checksum);
            }

            return isValid;
        }
    }
}
