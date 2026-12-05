/*
 * FILE          : TransmitterSettings.cs
 * PROJECT       : Flight Data Management System (FDMS)
 * PROGRAMMER    : Che-Ping Chien
 * FIRST VERSION : 2026-12-04
 * DESCRIPTION   :
 *   Holds the transmitter settings from appsettings.json: the default ground with terminal IP and port, and the fault-injection setting
 */
using System.IO;
using System.Text.Json;

namespace FDMS.Transmitter.App
{
    internal class TransmitterSettings
    {
        // Default value, used if appsettins.json is missing
        public string ServerIp { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 5000;
        public int FaultInjectionEveryN { get; set; } = 0;

        public string LoadWarning { get; set; } = string.Empty;

        //
        // FUNCTION    : Load
        // DESCRIPTION : Reads the settings from appsettings.json. If the file is missing or cannot be read, will use the default value, and LoadWarning explains why so the window can show it.
        // PARAMETERS  : string path - full path of appsettings.json
        // RETURNS     : TransmitterSettings - the loaded or default settings
        //
        public static TransmitterSettings Load(string path)
        {
            TransmitterSettings settings = new TransmitterSettings();

            if (File.Exists(path))
            {
                try
                {
                    string json = File.ReadAllText(path);
                    TransmitterSettings? loaded = JsonSerializer.Deserialize<TransmitterSettings>(json);

                    if (loaded != null)
                    {
                        settings = loaded;
                    }
                }
                catch (JsonException)
                {
                    settings.LoadWarning = "appsettings.json is not valid, using default settings.";
                }
                catch (IOException)
                {
                    settings.LoadWarning = "appsettings.json could not be rea, using default settings.";
                }
            }

            return settings;
        }
    }
}
