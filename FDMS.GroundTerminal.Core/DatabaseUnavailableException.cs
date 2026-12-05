/*
 * FILE          : DatabaseUnavailableException.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

namespace FDMS.GroundTerminal.Core
{
    /*
     * NAME    : DatabaseUnavailableException
     * PURPOSE :
     *     Represents a temporary telemetry database availability failure so the
     *     processor can distinguish recoverable database outages from other
     *     processing errors.
     */
    public class DatabaseUnavailableException : Exception
    {
        /*
         * FUNCTION    : DatabaseUnavailableException
         * DESCRIPTION :
         *     Initializes the exception without an error message.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        public DatabaseUnavailableException()
        {
        }

        /*
         * FUNCTION    : DatabaseUnavailableException
         * DESCRIPTION :
         *     Initializes the exception with an error message.
         * PARAMETERS :
         *     string message : description of the database failure
         * RETURNS     :
         *     None
         */
        public DatabaseUnavailableException(string message)
            : base(message)
        {
        }

        /*
         * FUNCTION    : DatabaseUnavailableException
         * DESCRIPTION :
         *     Initializes the exception with an error message and the original
         *     exception that caused the database failure.
         * PARAMETERS :
         *     string message             : description of the database failure
         *     Exception innerException   : original exception
         * RETURNS     :
         *     None
         */
        public DatabaseUnavailableException(
            string message,
            Exception innerException)
            : base(
                message,
                innerException)
        {
        }
    }
}
