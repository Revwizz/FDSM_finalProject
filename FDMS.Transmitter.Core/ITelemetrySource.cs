/*
 * FILE          : ITelemetrySource.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Interface for anything that supplies telemetry lines to the transmitter.
 */

namespace FDMS.Transmitter.Core
{
    public interface ITelemetrySource
    {
        // Identify the flight by Tail number 
        string TailNumber { get; }

        //Returns the telementry lines one at a time, in file order, skipping blank lines
        IEnumerable<string> ReadLines();
    }
}
