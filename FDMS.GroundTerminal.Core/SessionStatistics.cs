namespace FDMS.GroundTerminal.Core
{
    // Class to store statistics for the current ground terminal session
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

        // Properties to provide read-only access to packet statistics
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

        // Indicates whether the telemetry database is currently available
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

        // Increases the total number of received packets
        public void RecordReceivedPacket()
        {
            lock (syncLock)
            {
                receivedPackets++;
            }
        }

        // Increases the total number of good packets
        public void RecordGoodPacket()
        {
            lock (syncLock)
            {
                goodPackets++;
            }
        }

        // Increases the total number of bad packets
        public void RecordBadPacket()
        {
            lock (syncLock)
            {
                badPackets++;
            }
        }

        // Records an aircraft as connected
        public void AddConnectedAircraft(
            string tailNumber)
        {
            lock (syncLock)
            {
                connectedAircraft.Add(
                    tailNumber);
            }
        }

        // Removes an aircraft from the connected aircraft list
        public void RemoveConnectedAircraft(
            string tailNumber)
        {
            lock (syncLock)
            {
                connectedAircraft.Remove(
                    tailNumber);
            }
        }

        // Gets the currently connected aircraft
        public List<string> GetConnectedAircraft()
        {
            lock (syncLock)
            {
                return new List<string>(
                    connectedAircraft);
            }
        }

        // Stores the latest packet sequence number for an aircraft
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

        // Gets the latest packet sequence number for an aircraft
        public bool TryGetLastPacketNumber(
            string tailNumber,
            out uint sequenceNumber)
        {
            lock (syncLock)
            {
                return lastPacketNumbers.TryGetValue(
                    tailNumber,
                    out sequenceNumber);
            }
        }

        // Updates the current database connection status
        public void SetDatabaseConnected(
            bool isConnected)
        {
            lock (syncLock)
            {
                isDatabaseConnected =
                    isConnected;
            }
        }
    }
}