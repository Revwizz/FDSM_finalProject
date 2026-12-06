/*
 * FILE          : FileTelemetrySourceTests.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-05
 * DESCRIPTION   : Unit tests for FileTelemetrySource:
 *                 The tail number is taken from the file name.
 *                 Blank and spaces-only lines are skipped, and lines stay in file order.
 *                 A missing file throws FileNotFoundException.
 *                 Each test writes a small temporary .dat file and deletes it after the test.
 */

using FDMS.Transmitter.Core;

namespace FDMS.Tests
{
    [TestClass]
    public class FileTelemetrySourceTests
    {
        // Temp folder for the test files, different for every test
        private string tempFolder = string.Empty;

        //
        // FUNCTION    : Setup
        // DESCRIPTION : Creates a new empty temporary folder before each test.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        [TestInitialize]
        public void Setup()
        {
            // No dash just the number for random ID
            tempFolder = Path.Combine(Path.GetTempPath(), "FdmsTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempFolder);
        }

        //
        // FUNCTION    : Cleanup
        // DESCRIPTION : Deletes the temporary folder after each test.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        [TestCleanup]
        public void Cleanup()
        {
            if (Directory.Exists(tempFolder))
            {
                Directory.Delete(tempFolder, true);
            }
        }

        //
        // FUNCTION    : CreateFile
        // DESCRIPTION : Writes a test file with the given lines in the temporary folder.
        // PARAMETERS  : string fileName - name of the file like C-CHEW
        //               params string[] lines - the lines to write
        // RETURNS     : string, full path of the new file
        //
        private string CreateFile(string fileName, params string[] lines)
        {
            string path = Path.Combine(tempFolder, fileName);
            File.WriteAllLines(path, lines);

            return path;
        }

        //
        // FUNCTION    : TailNumber_ComesFromFileName
        // DESCRIPTION : Checks that C-CHEW.dat gives the tail number "C-CHEW".
        // PARAMETERS  : None
        // RETURNS     : None
        //
        [TestMethod]
        public void TailNumber_ComesFromFileName()
        {
            string path = CreateFile("C-CHEW.dat", "line 1");

            FileTelemetrySource source = new FileTelemetrySource(path);

            Assert.AreEqual("C-CHEW", source.TailNumber);
        }

        //
        // FUNCTION    : ReadLines_SkipsBlankLinesAndKeepsOrder
        // DESCRIPTION : Checks that empty and spaces-only lines are skipped and the remaining lines come out in the same order as the file.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        [TestMethod]
        public void ReadLines_SkipsBlankLinesAndKeepsOrder()
        {
            string path = CreateFile("C-BLANKS.dat", "first", "", "second", "   ", "third");

            FileTelemetrySource source = new FileTelemetrySource(path);
            List<string> lines = source.ReadLines().ToList();

            CollectionAssert.AreEqual(new List<string> { "first", "second", "third" }, lines);
        }

        //
        // FUNCTION    : Constructor_MissingFile_ThrowsFileNotFoundException
        // DESCRIPTION : Checks that a file path that does not exist gives FileNotFoundException, so the window can show a message.
        // PARAMETERS  : None
        // RETURNS     : None
        //
        [TestMethod]
        public void Constructor_MissingFile_ThrowsFileNotFoundException()
        {
            string path = Path.Combine(tempFolder, "does-not-exist.dat");
            bool threwException = false;

            try
            {
                FileTelemetrySource source = new FileTelemetrySource(path);
            }
            catch (FileNotFoundException)
            {
                threwException = true;
            }

            Assert.IsTrue(threwException);
        }
    }
}
