/*
 * FILE          : FakeTelemetrySource.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-05
 * DESCRIPTION   : Fake telemetry source for unit tests. It hands out lines from memory instead of reading a .dat file.
 */
using FDMS.Transmitter.Core;

namespace FDMS.Tests.Fakes
{
    public class FakeTelemetrySource : ITelemetrySource
    {
        private readonly string tailNumber = string.Empty;
        private readonly List<string> lines = new List<string>();

        public string TailNumber
        {
            get { return tailNumber; }
        }

        //
        // FUNCTION    : FakeTelemetrySource
        // DESCRIPTION : Stores the tail number and the lines to hand out.
        // PARAMETERS  : string tailNumber - the aircraft tail number
        //               params string[] lines - the telemetry lines
        // RETURNS     : None
        //
        public FakeTelemetrySource(string tailNumber, params string[] lines)
        {
            this.tailNumber = tailNumber;
            this.lines.AddRange(lines);
        }

        //
        // FUNCTION    : ReadLines
        // DESCRIPTION : Returns the stored lines in order.
        // PARAMETERS  : None
        // RETURNS     : IEnumerable<string> - the telemetry lines
        //
        public IEnumerable<string> ReadLines()
        {
            return lines;
        }
    }
}
