/*
 * FILE          : IChecksumCalculator.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

namespace FDMS.Common
{
    /*
     * NAME    : IChecksumCalculator
     * PURPOSE :
     *     Defines the checksum calculation contract used by FDMS components.
     */
    public interface IChecksumCalculator
    {
        /*
         * FUNCTION    : Calculate
         * DESCRIPTION :
         *     Calculates a checksum for one telemetry record.
         * PARAMETERS :
         *     TelemetryRecord record : telemetry values used in the calculation
         * RETURNS     :
         *     int : calculated checksum
         */
        int Calculate(TelemetryRecord record);
    }
}
