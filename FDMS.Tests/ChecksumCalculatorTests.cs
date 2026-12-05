/*
 * FILE          : ChecksumCalculatorTests.cs
 * PROJECT       : SENG3020 - Group 10 - Milestone 2 - Flight Data Management System
 * PROGRAMMER    : Donggyu Kim
 * FIRST VERSION : 2026-12-03
 */

using FDMS.Common;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FDMS.Tests
{
    /*
     * NAME    : ChecksumCalculatorTests
     * PURPOSE :
     *     Verifies checksum calculations required by the FDMS packet format.
     */
    [TestClass]
    public class ChecksumCalculatorTests
    {
        private const int kSpecificationChecksum = 374;
        private const int kChewChecksum = 1329;
        private const int kNegativeChecksum = -1;

        /*
         * FUNCTION    : SpecificationChecksumIs374
         * DESCRIPTION :
         *     Verifies the checksum using the specification example values.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void SpecificationChecksumIs374()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            TelemetryRecord record =
                new TelemetryRecord(
                    new DateOnly(2026, 1, 1),
                    new TimeOnly(0, 0, 0),
                    0.0,
                    0.0,
                    0.0,
                    0.0,
                    1124.106079,
                    0.022695,
                    0.001006);

            int checksum =
                calculator.Calculate(record);

            Assert.AreEqual(
                kSpecificationChecksum,
                checksum);
        }

        /*
         * FUNCTION    : ChewFirstLineReturns1329
         * DESCRIPTION :
         *     Verifies the checksum using the first C-CHEW telemetry line.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void ChewFirstLineReturns1329()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            TelemetryRecord record =
                new TelemetryRecord(
                    new DateOnly(2026, 9, 5),
                    new TimeOnly(9, 40, 57),
                    0.0,
                    0.0,
                    0.0,
                    0.0,
                    3987.080566,
                    -0.072016,
                    -0.006201);

            int checksum =
                calculator.Calculate(record);

            Assert.AreEqual(
                kChewChecksum,
                checksum);
        }

        /*
         * FUNCTION    : NegativeValueTruncatesToZero
         * DESCRIPTION :
         *     Verifies that a negative fractional checksum is truncated toward
         *     zero when converted to an integer.
         * PARAMETERS :
         *     None
         * RETURNS     :
         *     None
         */
        [TestMethod]
        public void NegativeValueTruncatesToZero()
        {
            ChecksumCalculator calculator =
                new ChecksumCalculator();

            TelemetryRecord record =
                new TelemetryRecord(
                    new DateOnly(2026, 1, 1),
                    new TimeOnly(0, 0, 0),
                    0.0,
                    0.0,
                    0.0,
                    0.0,
                    1.0,
                    -5.0,
                    -0.5);

            int checksum =
                calculator.Calculate(record);

            Assert.AreEqual(
                kNegativeChecksum,
                checksum);
        }
    }
}
