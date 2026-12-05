// FILE          : SearchDataTypes.cs
// PROJECT       : SENG3020 - FDMS Term Project
// DESCRIPTION   : The values SearchCriteria.DataType accepts, shared by the search screen's
//                 "Show" drop-down and by the repositories that run the search. Keeping them
//                 here stops the GUI and the database layer from drifting apart.

namespace FDMS.GroundTerminal.Core
{
    // NAME    : SearchDataTypes
    // PURPOSE : Names the three Show choices and answers which telemetry a choice asks for.
    //           Any other value, including an empty string, means both.
    public static class SearchDataTypes
    {
        public const string BOTH = "Both";
        public const string GFORCE = "G-Force";
        public const string ATTITUDE = "Attitude";

        // METHOD      : IsGForceOnly
        // DESCRIPTION : Says whether the choice asks for G-Force telemetry on its own.
        // PARAMETERS  : string? dataType : the value from SearchCriteria.DataType
        // RETURNS     : bool : true when only G-Force rows were asked for
        public static bool IsGForceOnly(string? dataType)
        {
            return string.Equals(dataType, GFORCE, StringComparison.OrdinalIgnoreCase);
        }

        // METHOD      : IsAttitudeOnly
        // DESCRIPTION : Says whether the choice asks for Attitude telemetry on its own.
        // PARAMETERS  : string? dataType : the value from SearchCriteria.DataType
        // RETURNS     : bool : true when only Attitude rows were asked for
        public static bool IsAttitudeOnly(string? dataType)
        {
            return string.Equals(dataType, ATTITUDE, StringComparison.OrdinalIgnoreCase);
        }

        // METHOD      : IncludesGForce
        // DESCRIPTION : Says whether the choice wants the G-Force values, which the search screen
        //               uses to decide if the Accel and Weight columns are shown.
        // PARAMETERS  : string? dataType : the value from SearchCriteria.DataType
        // RETURNS     : bool : true unless only Attitude rows were asked for
        public static bool IncludesGForce(string? dataType)
        {
            return !IsAttitudeOnly(dataType);
        }

        // METHOD      : IncludesAttitude
        // DESCRIPTION : Says whether the choice wants the Attitude values, which the search screen
        //               uses to decide if the Altitude, Pitch and Bank columns are shown.
        // PARAMETERS  : string? dataType : the value from SearchCriteria.DataType
        // RETURNS     : bool : true unless only G-Force rows were asked for
        public static bool IncludesAttitude(string? dataType)
        {
            return !IsGForceOnly(dataType);
        }
    }
}
