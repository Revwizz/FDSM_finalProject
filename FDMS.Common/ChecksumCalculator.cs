/*
 * FILE          : ChecksumCalculator.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

namespace FDMS.Common
{
    /*
     * NAME    : ChecksumCalculator
     * PURPOSE :
     *     Calculates telemetry packet checksums from altitude, pitch, and bank
     *     values using the checksum rule defined by the FDMS requirements.
     */
    public class ChecksumCalculator : IChecksumCalculator
    {
        private const double kChecksumValueCount = 3.0;

        /*
         * FUNCTION    : Calculate
         * DESCRIPTION :
         *     Calculates the checksum for one telemetry record.
         * PARAMETERS :
         *     TelemetryRecord record : telemetry values used in the calculation
         * RETURNS     :
         *     int : checksum truncated toward zero
         */
        public int Calculate(TelemetryRecord record)
        {
            double checksumValue =
                (record.Altitude + record.Pitch + record.Bank) /
                kChecksumValueCount;

            int checksum = (int)checksumValue;

            return checksum;
        }
    }
}
