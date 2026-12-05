/*
 * FILE          : SearchCriteria.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

namespace FDMS.GroundTerminal.Core
{
    /*
     * NAME    : SearchCriteria
     * PURPOSE :
     *     Stores the filters used when the ground terminal requests telemetry
     *     search results from the repository.
     */
    public class SearchCriteria
    {
        private readonly string tailNumber = string.Empty;
        private readonly DateTime fromTime = default;
        private readonly DateTime toTime = default;
        private readonly string dataType = string.Empty;

        public string TailNumber
        {
            get
            {
                return tailNumber;
            }
        }

        public DateTime FromTime
        {
            get
            {
                return fromTime;
            }
        }

        public DateTime ToTime
        {
            get
            {
                return toTime;
            }
        }

        public string DataType
        {
            get
            {
                return dataType;
            }
        }

        /*
         * FUNCTION    : SearchCriteria
         * DESCRIPTION :
         *     Initializes one set of telemetry search criteria.
         * PARAMETERS :
         *     string tailNumber  : aircraft tail number filter
         *     DateTime fromTime  : beginning of the search time range
         *     DateTime toTime    : end of the search time range
         *     string dataType    : requested telemetry data type
         * RETURNS     :
         *     None
         */
        public SearchCriteria(
            string tailNumber,
            DateTime fromTime,
            DateTime toTime,
            string dataType)
        {
            this.tailNumber = tailNumber;
            this.fromTime = fromTime;
            this.toTime = toTime;
            this.dataType = dataType;
        }
    }
}
