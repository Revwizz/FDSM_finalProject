/*
 * FILE          : TelemetryRow.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

namespace FDMS.GroundTerminal.Core
{
    /*
     * NAME    : TelemetryRow
     * PURPOSE :
     *     Represents one telemetry row returned by a repository search.
     */
    public class TelemetryRow
    {
        private readonly string tailNumber = string.Empty;
        private readonly uint packetSequence = 0;
        private readonly DateTime telemetryTime = default;
        private readonly double accelX = 0.0;
        private readonly double accelY = 0.0;
        private readonly double accelZ = 0.0;
        private readonly double weight = 0.0;
        private readonly double altitude = 0.0;
        private readonly double pitch = 0.0;
        private readonly double bank = 0.0;
        private readonly DateTime storedAt = default;

        public string TailNumber
        {
            get
            {
                return tailNumber;
            }
        }

        public uint PacketSequence
        {
            get
            {
                return packetSequence;
            }
        }

        public DateTime TelemetryTime
        {
            get
            {
                return telemetryTime;
            }
        }

        public double AccelX
        {
            get
            {
                return accelX;
            }
        }

        public double AccelY
        {
            get
            {
                return accelY;
            }
        }

        public double AccelZ
        {
            get
            {
                return accelZ;
            }
        }

        public double Weight
        {
            get
            {
                return weight;
            }
        }

        public double Altitude
        {
            get
            {
                return altitude;
            }
        }

        public double Pitch
        {
            get
            {
                return pitch;
            }
        }

        public double Bank
        {
            get
            {
                return bank;
            }
        }

        public DateTime StoredAt
        {
            get
            {
                return storedAt;
            }
        }

        /*
         * FUNCTION    : TelemetryRow
         * DESCRIPTION :
         *     Initializes one telemetry search result row.
         * PARAMETERS :
         *     string tailNumber       : aircraft tail number
         *     uint packetSequence     : packet sequence number
         *     DateTime telemetryTime  : timestamp from the telemetry record
         *     double accelX           : X-axis acceleration
         *     double accelY           : Y-axis acceleration
         *     double accelZ           : Z-axis acceleration
         *     double weight           : aircraft weight
         *     double altitude         : aircraft altitude
         *     double pitch            : aircraft pitch
         *     double bank             : aircraft bank
         *     DateTime storedAt       : database storage timestamp
         * RETURNS     :
         *     None
         */
        public TelemetryRow(
            string tailNumber,
            uint packetSequence,
            DateTime telemetryTime,
            double accelX,
            double accelY,
            double accelZ,
            double weight,
            double altitude,
            double pitch,
            double bank,
            DateTime storedAt)
        {
            this.tailNumber = tailNumber;
            this.packetSequence = packetSequence;
            this.telemetryTime = telemetryTime;
            this.accelX = accelX;
            this.accelY = accelY;
            this.accelZ = accelZ;
            this.weight = weight;
            this.altitude = altitude;
            this.pitch = pitch;
            this.bank = bank;
            this.storedAt = storedAt;
        }
    }
}
