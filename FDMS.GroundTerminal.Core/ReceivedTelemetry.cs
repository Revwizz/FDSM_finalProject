/*
 * FILE          : ReceivedTelemetry.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

using FDMS.Common;

namespace FDMS.GroundTerminal.Core
{
    /*
     * NAME    : ReceivedTelemetry
     * PURPOSE :
     *     Represents one message received by the ground terminal, including
     *     the original packet text, parsed packet, source endpoint, and any
     *     parsing error.
     */
    public class ReceivedTelemetry
    {
        private readonly string rawPacket = string.Empty;
        private readonly TelemetryPacket? packet = null;
        private readonly string sourceEndpoint = string.Empty;
        private readonly string parseError = string.Empty;

        public string RawPacket
        {
            get
            {
                return rawPacket;
            }
        }

        public TelemetryPacket? Packet
        {
            get
            {
                return packet;
            }
        }

        public string SourceEndpoint
        {
            get
            {
                return sourceEndpoint;
            }
        }

        public string ParseError
        {
            get
            {
                return parseError;
            }
        }

        /*
         * FUNCTION    : ReceivedTelemetry
         * DESCRIPTION :
         *     Initializes one received telemetry message.
         * PARAMETERS :
         *     string rawPacket          : original packet text
         *     TelemetryPacket? packet   : parsed packet or null when invalid
         *     string sourceEndpoint     : remote network endpoint
         *     string parseError         : packet validation failure reason
         * RETURNS     :
         *     None
         */
        public ReceivedTelemetry(
            string rawPacket,
            TelemetryPacket? packet,
            string sourceEndpoint,
            string parseError)
        {
            this.rawPacket = rawPacket;
            this.packet = packet;
            this.sourceEndpoint = sourceEndpoint;
            this.parseError = parseError;
        }
    }
}
