/*
 * FILE          : SessionStatistics.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

namespace FDMS.GroundTerminal.Core
{
    /*
     * NAME    : SessionStatistics
     * PURPOSE :
     *     Stores thread-safe statistics and status values for the current
     *     ground terminal session.
     */
    public class SessionStatistics
    {
        private int receivedPackets = 0;
        private int goodPackets = 0;
        private int badPackets = 0;

        private bool isDatabaseConnected = true;

        private readonly HashSet<string> connectedAircraft =
            new HashSet<string>();

        private readonly Dictionary<string, uint> lastPacketNumbers =
            new Dictionary<string, uint>();

        private readonly object syncLock =
            new object();

        public int ReceivedPackets
        {
            get
            {
                lock (syncLock)
                {
                    return receivedPackets;
                }
            }
        }

        public int GoodPackets
        {
            get
            {
                lock (syncLock)
                {
                    return goodPackets;
                }
            }
        }

        public int BadPackets
        {
            get
            {
                lock (syncLock)
                {
                    return badPackets;
                }
            }
        }

        public int ConnectedAircraftCount
        {
            get
            {
                lock (syncLock)
                {
                    return connectedAircraft.Count;
                }
            }
        }

        public bool IsDatabaseConnected
        {
            get
            {
                lock (syncLock)
                {
                    return isDatabaseConnected;
                }
            }
        }

        /*
         * FUNCTION    : RecordReceivedPacket
         * DESCRIPTION :
         *     Increases the total number of packets received in this session.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        public void RecordReceivedPacket()
        {
            lock (syncLock)
            {
                receivedPackets++;
            }
        }

        /*
         * FUNCTION    : RecordGoodPacket
         * DESCRIPTION :
         *     Increases the total number of valid packets in this session.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        public void RecordGoodPacket()
        {
            lock (syncLock)
            {
                goodPackets++;
            }
        }

        /*
         * FUNCTION    : RecordBadPacket
         * DESCRIPTION :
         *     Increases the total number of rejected packets in this session.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        public void RecordBadPacket()
        {
            lock (syncLock)
            {
                badPackets++;
            }
        }

        /*
         * FUNCTION    : AddConnectedAircraft
         * DESCRIPTION :
         *     Adds an aircraft tail number to the connected-aircraft set.
         * PARAMETERS :
         *     string tailNumber : aircraft tail number
         * RETURNS     :
         *     None
         */
        public void AddConnectedAircraft(string tailNumber)
        {
            lock (syncLock)
            {
                connectedAircraft.Add(tailNumber);
            }
        }

        /*
         * FUNCTION    : RemoveConnectedAircraft
         * DESCRIPTION :
         *     Removes an aircraft tail number from the connected-aircraft set.
         * PARAMETERS :
         *     string tailNumber : aircraft tail number
         * RETURNS     :
         *     None
         */
        public void RemoveConnectedAircraft(string tailNumber)
        {
            lock (syncLock)
            {
                connectedAircraft.Remove(tailNumber);
            }
        }

        /*
         * FUNCTION    : GetConnectedAircraft
         * DESCRIPTION :
         *     Returns a copy of the currently connected aircraft tail numbers.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     List<string> : connected aircraft tail numbers
         */
        public List<string> GetConnectedAircraft()
        {
            List<string> aircraft =
                new List<string>();

            lock (syncLock)
            {
                aircraft =
                    new List<string>(
                        connectedAircraft);
            }

            return aircraft;
        }

        /*
         * FUNCTION    : UpdateLastPacketNumber
         * DESCRIPTION :
         *     Stores the latest accepted sequence number for an aircraft.
         * PARAMETERS :
         *     string tailNumber       : aircraft tail number
         *     uint sequenceNumber     : latest packet sequence number
         * RETURNS     :
         *     None
         */
        public void UpdateLastPacketNumber(
            string tailNumber,
            uint sequenceNumber)
        {
            lock (syncLock)
            {
                lastPacketNumbers[tailNumber] =
                    sequenceNumber;
            }
        }

        /*
         * FUNCTION    : TryGetLastPacketNumber
         * DESCRIPTION :
         *     Attempts to retrieve the latest accepted sequence number for an
         *     aircraft.
         * PARAMETERS :
         *     string tailNumber        : aircraft tail number
         *     out uint sequenceNumber  : latest stored sequence number
         * RETURNS     :
         *     bool : true when a sequence number is stored for the aircraft
         */
        public bool TryGetLastPacketNumber(
            string tailNumber,
            out uint sequenceNumber)
        {
            bool wasFound = false;
            sequenceNumber = 0;

            lock (syncLock)
            {
                wasFound =
                    lastPacketNumbers.TryGetValue(
                        tailNumber,
                        out sequenceNumber);
            }

            return wasFound;
        }

        /*
         * FUNCTION    : SetDatabaseConnected
         * DESCRIPTION :
         *     Updates the current telemetry database connection status.
         * PARAMETERS :
         *     bool isConnected : true when the database is available
         * RETURNS     :
         *     None
         */
        public void SetDatabaseConnected(bool isConnected)
        {
            lock (syncLock)
            {
                isDatabaseConnected =
                    isConnected;
            }
        }
    }
}
