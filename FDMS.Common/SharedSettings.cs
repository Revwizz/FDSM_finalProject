/*
 * FILE          : SharedSettings.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

namespace FDMS.Common
{
    /*
     * NAME    : SharedSettings
     * PURPOSE :
     *     Stores settings shared by the FDMS transmitter and ground terminal.
     */
    public static class SharedSettings
    {
        private const int kDefaultPort = 5000;
        private const char kPacketFieldSeparator = ';';

        public static int DefaultPort
        {
            get
            {
                return kDefaultPort;
            }
        }

        public static char PacketFieldSeparator
        {
            get
            {
                return kPacketFieldSeparator;
            }
        }
    }
}
