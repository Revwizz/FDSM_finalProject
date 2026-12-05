/*
 * FILE          : ITelemetryRepository.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

using FDMS.Common;

namespace FDMS.GroundTerminal.Core
{
    /*
     * NAME    : ITelemetryRepository
     * PURPOSE :
     *     Defines the data-access operations required by the ground terminal.
     *     The interface allows the processor and GUI to be tested with fake
     *     repositories without requiring a live database.
     */
    public interface ITelemetryRepository
    {
        /*
         * FUNCTION    : SaveTelemetryAsync
         * DESCRIPTION :
         *     Stores one validated telemetry record.
         * PARAMETERS :
         *     string tailNumber       : aircraft tail number
         *     uint sequenceNumber     : packet sequence number
         *     TelemetryRecord record  : validated telemetry values
         * RETURNS     :
         *     Task : asynchronous save operation
         */
        Task SaveTelemetryAsync(
            string tailNumber,
            uint sequenceNumber,
            TelemetryRecord record);

        /*
         * FUNCTION    : SaveErrorPacketAsync
         * DESCRIPTION :
         *     Stores one rejected packet and the reason it was rejected.
         * PARAMETERS :
         *     string rawPacket       : original packet text
         *     string sourceEndpoint  : network source of the packet
         *     string reason          : validation or processing failure reason
         * RETURNS     :
         *     Task : asynchronous save operation
         */
        Task SaveErrorPacketAsync(
            string rawPacket,
            string sourceEndpoint,
            string reason);

        /*
         * FUNCTION    : SearchAsync
         * DESCRIPTION :
         *     Requests telemetry rows that match the supplied search criteria.
         * PARAMETERS :
         *     SearchCriteria criteria : requested search filters
         * RETURNS     :
         *     Task<List<TelemetryRow>> : matching telemetry rows
         */
        Task<List<TelemetryRow>> SearchAsync(
            SearchCriteria criteria);

        /*
         * FUNCTION    : GetTailNumbersAsync
         * DESCRIPTION :
         *     Requests the aircraft tail numbers available for searching.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     Task<List<string>> : available aircraft tail numbers
         */
        Task<List<string>> GetTailNumbersAsync();
    }
}
