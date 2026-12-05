<#
  FILE          : send-packets.ps1
  PROJECT       : SENG3020 - Flight Data Management System (FDMS)
  PROGRAMMER    : Ritik Vyas
  FIRST VERSION : 2026-12-03
  DESCRIPTION   :
    QA test sender for the ground terminal (Test Procedures TC-14).
    -DatFile : builds real packets from a .dat file and sends one a second.
    -RawFile : sends each line exactly as written (for broken packets).
#>
param(
    [string]$DatFile,
    [string]$RawFile,
    [string]$HostName = "127.0.0.1",
    [int]$Port = 5000,
    [int]$DelayMs = 1000,
    [int]$Count = 0 
)

# Positions of the values in a .dat line 0 = date
$ALTITUDE_FIELD = 6
$PITCH_FIELD = 7
$BANK_FIELD = 8
$CHECKSUM_DIVISOR = 3

if (-not $DatFile -and -not $RawFile) {
    Write-Host "Use -DatFile <file.dat> or -RawFile <file.txt>"
    exit 1
}

$culture = [System.Globalization.CultureInfo]::InvariantCulture
$client = [System.Net.Sockets.TcpClient]::new($HostName, $Port)
$writer = [System.IO.StreamWriter]::new($client.GetStream())
$writer.NewLine = "`n"
$writer.AutoFlush = $true
$sentCount = 0

try {
    if ($DatFile) {
        $tailNumber = [System.IO.Path]::GetFileNameWithoutExtension($DatFile)
        $sequenceNumber = 0

        foreach ($line in Get-Content $DatFile) {
            if ([string]::IsNullOrWhiteSpace($line)) { continue }

            $fields = $line.Split(',') | ForEach-Object { $_.Trim() }
            $altitude = [double]::Parse($fields[$ALTITUDE_FIELD], $culture)
            $pitch = [double]::Parse($fields[$PITCH_FIELD], $culture)
            $bank = [double]::Parse($fields[$BANK_FIELD], $culture)

            # Truncate, never round (TS-01): a plain [int] cast in PowerShell rounds
            $checksum = [int][math]::Truncate(($altitude + $pitch + $bank) / $CHECKSUM_DIVISOR)

            $sequenceNumber++
            $writer.WriteLine("$tailNumber;$sequenceNumber;$($line.Trim());$checksum")
            $sentCount++

            if ($Count -gt 0 -and $sentCount -ge $Count) { break }
            Start-Sleep -Milliseconds $DelayMs
        }
    }
    else {
        foreach ($line in Get-Content $RawFile) {
            $writer.WriteLine($line)
            $sentCount++
            Start-Sleep -Milliseconds $DelayMs
        }
    }
}
finally {
    $writer.Dispose()
    $client.Dispose()
    Write-Host "Sent $sentCount packets"
}