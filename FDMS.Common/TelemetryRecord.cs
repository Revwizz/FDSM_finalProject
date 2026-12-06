/*
 * FILE          : TelemetryRecord.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

using System.Globalization;

namespace FDMS.Common
{
    /*
     * NAME    : TelemetryRecord
     * PURPOSE :
     *     Represents one parsed line of aircraft telemetry data and provides
     *     conversion from the comma-separated FDMS telemetry format.
     */
    public class TelemetryRecord
    {
        private const int kTelemetryFieldCount = 9;
        private const int kFieldCountWithTrailingEmpty = 10;

        private const int kDateFieldIndex = 0;
        private const int kTimeFieldIndex = 1;
        private const int kAccelXFieldIndex = 2;
        private const int kAccelYFieldIndex = 3;
        private const int kAccelZFieldIndex = 4;
        private const int kWeightFieldIndex = 5;
        private const int kAltitudeFieldIndex = 6;
        private const int kPitchFieldIndex = 7;
        private const int kBankFieldIndex = 8;
        private const int kTrailingEmptyFieldIndex = 9;

        private static readonly string[] kTimeFormats = { "H:mm:ss", "H:mm:s", "H:m:ss", "H:m:s" };

        private readonly DateOnly date = default;
        private readonly TimeOnly time = default;
        private readonly double accelX = 0.0;
        private readonly double accelY = 0.0;
        private readonly double accelZ = 0.0;
        private readonly double weight = 0.0;
        private readonly double altitude = 0.0;
        private readonly double pitch = 0.0;
        private readonly double bank = 0.0;

        public DateOnly Date
        {
            get
            {
                return date;
            }
        }

        public TimeOnly Time
        {
            get
            {
                return time;
            }
        }

        public double AccelX
        {
            get
            {
                return accelX;
            }
        }

        public double AccelY
        {
            get
            {
                return accelY;
            }
        }

        public double AccelZ
        {
            get
            {
                return accelZ;
            }
        }

        public double Weight
        {
            get
            {
                return weight;
            }
        }

        public double Altitude
        {
            get
            {
                return altitude;
            }
        }

        public double Pitch
        {
            get
            {
                return pitch;
            }
        }

        public double Bank
        {
            get
            {
                return bank;
            }
        }

        /*
         * FUNCTION    : TelemetryRecord
         * DESCRIPTION :
         *     Initializes one telemetry record with already parsed values.
         * PARAMETERS :
         *     DateOnly date       : telemetry date
         *     TimeOnly time       : telemetry time
         *     double accelX       : X-axis acceleration
         *     double accelY       : Y-axis acceleration
         *     double accelZ       : Z-axis acceleration
         *     double weight       : aircraft weight
         *     double altitude     : aircraft altitude
         *     double pitch        : aircraft pitch
         *     double bank         : aircraft bank
         * RETURNS     :
         *     None
         */
        public TelemetryRecord(
            DateOnly date,
            TimeOnly time,
            double accelX,
            double accelY,
            double accelZ,
            double weight,
            double altitude,
            double pitch,
            double bank)
        {
            this.date = date;
            this.time = time;
            this.accelX = accelX;
            this.accelY = accelY;
            this.accelZ = accelZ;
            this.weight = weight;
            this.altitude = altitude;
            this.pitch = pitch;
            this.bank = bank;
        }

        /*
         * FUNCTION    : TryParse
         * DESCRIPTION :
         *     Converts comma-separated telemetry data into a TelemetryRecord.
         * PARAMETERS :
         *     string data                 : telemetry data to parse
         *     out TelemetryRecord? record : parsed record when successful
         * RETURNS     :
         *     bool : true when all nine telemetry fields are readable
         */
        public static bool TryParse(
            string data,
            out TelemetryRecord? record)
        {
            bool isValid = false;
            record = null;

            string[] dataFields =
                data.Split(
                    ',',
                    StringSplitOptions.TrimEntries);

            if ((dataFields.Length == kFieldCountWithTrailingEmpty) &&
                (dataFields[kTrailingEmptyFieldIndex] == string.Empty))
            {
                Array.Resize(
                    ref dataFields,
                    kTelemetryFieldCount);
            }

            if (dataFields.Length == kTelemetryFieldCount)
            {
                isValid =
                    TryCreateRecord(
                        dataFields,
                        out record);
            }

            return isValid;
        }

        /*
         * FUNCTION    : TryCreateRecord
         * DESCRIPTION :
         *     Parses each telemetry field and creates a record when all fields
         *     contain valid values.
         * PARAMETERS :
         *     string[] dataFields          : nine telemetry field strings
         *     out TelemetryRecord? record  : created record when successful
         * RETURNS     :
         *     bool : true when every telemetry field is valid
         */
        private static bool TryCreateRecord(
            string[] dataFields,
            out TelemetryRecord? record)
        {
            record = null;

            DateOnly parsedDate = default;
            TimeOnly parsedTime = default;

            double parsedAccelX = 0.0;
            double parsedAccelY = 0.0;
            double parsedAccelZ = 0.0;
            double parsedWeight = 0.0;
            double parsedAltitude = 0.0;
            double parsedPitch = 0.0;
            double parsedBank = 0.0;

            bool isDateValid =
                DateOnly.TryParse(
                    dataFields[kDateFieldIndex],
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out parsedDate);

            bool isTimeValid =
                TimeOnly.TryParseExact(
                    dataFields[kTimeFieldIndex],
                    kTimeFormats,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out parsedTime);

            bool isAccelXValid =
                double.TryParse(
                    dataFields[kAccelXFieldIndex],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out parsedAccelX);

            bool isAccelYValid =
                double.TryParse(
                    dataFields[kAccelYFieldIndex],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out parsedAccelY);

            bool isAccelZValid =
                double.TryParse(
                    dataFields[kAccelZFieldIndex],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out parsedAccelZ);

            bool isWeightValid =
                double.TryParse(
                    dataFields[kWeightFieldIndex],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out parsedWeight);

            bool isAltitudeValid =
                double.TryParse(
                    dataFields[kAltitudeFieldIndex],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out parsedAltitude);

            bool isPitchValid =
                double.TryParse(
                    dataFields[kPitchFieldIndex],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out parsedPitch);

            bool isBankValid =
                double.TryParse(
                    dataFields[kBankFieldIndex],
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out parsedBank);

            bool areFieldsValid =
                isDateValid &&
                isTimeValid &&
                isAccelXValid &&
                isAccelYValid &&
                isAccelZValid &&
                isWeightValid &&
                isAltitudeValid &&
                isPitchValid &&
                isBankValid;

            if (areFieldsValid)
            {
                record =
                    new TelemetryRecord(
                        parsedDate,
                        parsedTime,
                        parsedAccelX,
                        parsedAccelY,
                        parsedAccelZ,
                        parsedWeight,
                        parsedAltitude,
                        parsedPitch,
                        parsedBank);
            }

            return areFieldsValid;
        }
    }
}
