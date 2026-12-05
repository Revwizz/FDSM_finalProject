/*
 * FILE          : FileTelemetrySource.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-03
 * DESCRIPTION   :
 *   Reads telemetry lines from one aircraft .dat file for the Aircraft
 *   Transmission System. The tail number is taken from the file name, and
 *   lines are handed out one at a time.
 */
namespace FDMS.Transmitter.Core
{
    public class FileTelemetrySource : ITelemetrySource
    {
        // Private fields to store the file location and aircraft tail number
        private readonly string filePath = string.Empty;
        private readonly string tailNumber = string.Empty;

        // Property provide readonly access to the file path and tail number 
        public string FilePath
        {
            get { return filePath; }
        }
        public string TailNumber
        {
            get { return tailNumber; }
        }

        //
        // FUNCTION: FileTelemetrySource
        // DESCRIPTION: Stores the file path and tail number from file name.
        // PARAMETERS: string filePath: filepath
        // RETURN: None
        //
        public FileTelemetrySource(string filePath)
        {
            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException("Telemetry file not found.", filePath);
            }

            this.filePath = filePath;
            // get file name instead of whole path
            this.tailNumber = Path.GetFileNameWithoutExtension(filePath);
        }

        //
        // FUNCTION: ReadLines
        // DESCRIPTION:
        // Hands out each non-blank line of the file one at a time, in file order.
        // File errors are passed to the caller.
        // PARAMETER: None
        // RETURN: IEnumerable<string> - the non-blank lines of the file
        //
        public IEnumerable<string> ReadLines()
        {
            using (StreamReader reader = new StreamReader(filePath))
            {
                string? line = reader.ReadLine();

                while (line != null)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        yield return line;
                    }

                    line = reader.ReadLine();
                }
            }
        }

        //
        // FUNCTION: TryCountLines
        // DESCRIPTION:
        // Counts the non-blank lines in the file by reusing ReadLines.
        // Used for the progress bar and the empty-file check.
        // PARAMETER: out int lineCount : number of non-blank lines
        // RETURN: boll isReadable
        //
        public bool TryCountLines(out int lineCount)
        {
            bool isReadable = false;
            lineCount = 0;

            try
            {
                foreach (string line in ReadLines())
                {
                    lineCount++;
                }

                isReadable = true;
            }
            catch (IOException)
            {
                lineCount = 0;
            }
            catch (UnauthorizedAccessException)
            {
                lineCount = 0;
            }

            return isReadable;
        }
    }
}
