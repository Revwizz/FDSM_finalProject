/*
 * FILE          : TelemetryPacket.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

namespace FDMS.Common
{
    /*
     * NAME    : TelemetryPacket
     * PURPOSE :
     *     Represents one telemetry packet exchanged between an aircraft
     *     transmitter and the ground terminal.
     */
    public class TelemetryPacket
    {
        private readonly string tailNumber = string.Empty;
        private readonly uint sequenceNumber = 0;
        private readonly string data = string.Empty;
        private readonly int checksum = 0;

        public string TailNumber
        {
            get
            {
                return tailNumber;
            }
        }

        public uint SequenceNumber
        {
            get
            {
                return sequenceNumber;
            }
        }

        public string Data
        {
            get
            {
                return data;
            }
        }

        public int Checksum
        {
            get
            {
                return checksum;
            }
        }

        /*
         * FUNCTION    : TelemetryPacket
         * DESCRIPTION :
         *     Initializes one telemetry packet.
         * PARAMETERS :
         *     string tailNumber       : aircraft tail number
         *     uint sequenceNumber     : packet sequence number
         *     string data             : comma-separated telemetry payload
         *     int checksum            : checksum supplied with the packet
         * RETURNS     :
         *     None
         */
        public TelemetryPacket(
            string tailNumber,
            uint sequenceNumber,
            string data,
            int checksum)
        {
            this.tailNumber = tailNumber;
            this.sequenceNumber = sequenceNumber;
            this.data = data;
            this.checksum = checksum;
        }
    }
}
