/*
 * FILE          : TelemetryRecordTests.cs
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * PROGRAMMER    : Ritik Vyas
 * FIRST VERSION : 2026-12-05
 * DESCRIPTION   :
 *   Unit tests for TelemetryRecord.TryParse time handling. The .dat files don't
 *   always pad the seconds (C-CHEW writes 9:41:6 for 9:41:06), so those lines
 *   must be accepted, while real bad times must still be rejected.
 */

using FDMS.Common;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FDMS.Tests
{
    /*
     * NAME    : TelemetryRecordTests
     * PURPOSE : Checks which time formats TelemetryRecord.TryParse accepts.
     */
    [TestClass]
    public class TelemetryRecordTests
    {
        // The nine values after the date and time, copied from C-CHEW line 64
        private const string VALUES = "0.305802,0.033366,0.536286,2252.666504,4008.844727,-0.053904,-0.002191";
        private const string DATE = "2026-09-05";

        // C-CHEW line 64 exactly as it is in the file (spaces and trailing comma)
        private const string CHEW_LINE_64 =
            "2026-09-05, 9:41:6, 0.305802, 0.033366, 0.536286, 2252.666504, 4008.844727, -0.053904, -0.002191, ";

        /*
         * METHOD      : SingleDigitSeconds_IsAccepted
         * DESCRIPTION : 9:41:6 is read as 09:41:06 instead of being rejected.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        [TestMethod]
        public void SingleDigitSeconds_IsAccepted()
        {
            bool isValid = TelemetryRecord.TryParse(DATE + ",9:41:6," + VALUES, out TelemetryRecord? record);

            Assert.IsTrue(isValid);
            Assert.IsNotNull(record);
            Assert.AreEqual(new TimeOnly(9, 41, 6), record.Time);
        }

        /*
         * METHOD      : TwoDigitSeconds_StillAccepted
         * DESCRIPTION : The normal format 9:40:57 still works after the change.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        [TestMethod]
        public void TwoDigitSeconds_StillAccepted()
        {
            bool isValid = TelemetryRecord.TryParse(DATE + ",9:40:57," + VALUES, out TelemetryRecord? record);

            Assert.IsTrue(isValid);
            Assert.IsNotNull(record);
            Assert.AreEqual(new TimeOnly(9, 40, 57), record.Time);
        }

        /*
         * METHOD      : SingleDigitMinutes_IsAccepted
         * DESCRIPTION : 10:5:30 is read as 10:05:30, the same rule for minutes.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        [TestMethod]
        public void SingleDigitMinutes_IsAccepted()
        {
            bool isValid = TelemetryRecord.TryParse(DATE + ",10:5:30," + VALUES, out TelemetryRecord? record);

            Assert.IsTrue(isValid);
            Assert.IsNotNull(record);
            Assert.AreEqual(new TimeOnly(10, 5, 30), record.Time);
        }

        /*
         * METHOD      : ChewLine64_FromFile_IsAccepted
         * DESCRIPTION : The real C-CHEW line that was being skipped, with its spaces
         *               and trailing comma, now parses.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        [TestMethod]
        public void ChewLine64_FromFile_IsAccepted()
        {
            bool isValid = TelemetryRecord.TryParse(CHEW_LINE_64, out TelemetryRecord? record);

            Assert.IsTrue(isValid);
            Assert.IsNotNull(record);
            Assert.AreEqual(new TimeOnly(9, 41, 6), record.Time);
        }

        /*
         * METHOD      : ImpossibleTime_IsRejected
         * DESCRIPTION : Bad times like 9:61:6 and words are still rejected.
         * PARAMETERS  : none
         * RETURNS     : void
         */
        [TestMethod]
        public void ImpossibleTime_IsRejected()
        {
            bool isBadMinuteValid = TelemetryRecord.TryParse(DATE + ",9:61:6," + VALUES, out TelemetryRecord? badMinuteRecord);
            bool isWordValid = TelemetryRecord.TryParse(DATE + ",noon," + VALUES, out TelemetryRecord? wordRecord);

            Assert.IsFalse(isBadMinuteValid);
            Assert.IsFalse(isWordValid);
        }
    }
}