# FDSM_finalProject

Term project for Advance Software Quality (SENG3020) — a Flight Data Management System.

Two Windows applications:

- **FDMS.Transmitter.App** — the Aircraft Transmission System. Reads an aircraft `.dat`
  telemetry file and sends one packet per second to the ground terminal over TCP.
- **FDMS.GroundTerminal.App** — the Ground Terminal. Listens for transmitters, validates
  each packet, stores the good ones in SQL and the rejected ones in an error table, and
  shows live data plus a search and export screen.

| Project | What it holds |
| --- | --- |
| `FDMS.Common` | Packet format, checksum, telemetry record — shared by both apps |
| `FDMS.Transmitter.Core` | File reading, send loop, TCP sender |
| `FDMS.GroundTerminal.Core` | TCP listener, packet processor, session statistics, repository interface |
| `FDMS.GroundTerminal.Data` | Azure SQL repository and the export file writer |
| `FDMS.GroundTerminal.App` | Ground terminal WPF window and view models |
| `FDMS.Transmitter.App` | Transmitter WPF window and view model |
| `FDMS.Tests` | MSTest unit and database tests |
| `Database` | SQL scripts that create the schema |
| `FDMS.TestData` | Sample aircraft `.dat` files |
| `Tools` | `send-packets.ps1`, a QA packet sender for TC-14 |

## Prerequisites

- Windows (both apps are WPF)
- [.NET 10 SDK](https://dotnet.microsoft.com/download) — check with `dotnet --version`
- A SQL Server database, either:
  - **SQL Server LocalDB** for working on your own, installed with the Visual Studio
    "Data storage and processing" workload, or
  - access to the team's **Azure SQL** database

LocalDB is also required to run the test suite, because the database tests create and drop a
real `FDMS_Tests` database.

## Setup

### 1. Clone and build

```
git clone https://github.com/Revwizz/FDSM_finalProject.git
cd FDSM_finalProject
dotnet build FDMS.slnx
```

### 2. Create the database schema

The scripts in `Database` are the schema the code is written against. Run them in order.

**Using LocalDB:**

```
sqlcmd -S "(localdb)\MSSQLLocalDB" -i Database\00_create_database_localdb.sql
sqlcmd -S "(localdb)\MSSQLLocalDB" -d FDMS -i Database\01_create_tables.sql
```

**Using Azure SQL:** the database already exists, so skip
`00_create_database_localdb.sql` and run only the tables script against the `FDMS`
database — open it in SSMS or the Azure portal query editor and execute the whole file.

Both scripts are safe to run again; nothing is created twice.

To start over on your own database, run `Database\02_drop_tables.sql` and then
`01_create_tables.sql` again. **That deletes every stored packet, so do not run it against
the shared Azure database.**

### 3. Set the connection string

The connection string is never committed. It lives in .NET User Secrets, under the
`UserSecretsId` declared in `FDMS.GroundTerminal.Data.csproj`.

**LocalDB:**

```
dotnet user-secrets --project FDMS.GroundTerminal.Data set "ConnectionStrings:FDMS" "Server=(localdb)\MSSQLLocalDB;Database=FDMS;Integrated Security=true;"
```

**Azure SQL** — replace the placeholders with the real server, user and password:

```
dotnet user-secrets --project FDMS.GroundTerminal.Data set "ConnectionStrings:FDMS" "Server=tcp:YOUR-SERVER.database.windows.net,1433;Initial Catalog=FDMS;User ID=YOUR-USER;Password=YOUR-PASSWORD;Encrypt=True;TrustServerCertificate=False;"
```

Notes:

- You do not need to put `Connect Timeout` in the string. `SqlTelemetryRepository` forces
  its own timeout (`DEFAULT_CONNECT_TIMEOUT_SECONDS`, currently 60 seconds), which gives a
  serverless Azure database time to resume before an attempt is given up on.
- With no connection string set, the ground terminal still starts: it warns you and keeps
  everything in memory for that session only.
- To check what is stored: `dotnet user-secrets --project FDMS.GroundTerminal.Data list`

### 4. Transmitter settings

`FDMS.Transmitter.App/appsettings.json` holds where to send and whether to inject faults:

```json
{
  "ServerIp": "127.0.0.1",
  "Port": 5000,
  "FaultInjectionEveryN": 0
}
```

- `ServerIp` / `Port` — the ground terminal. The ground terminal always listens on the port
  in `FDMS.Common/SharedSettings.cs` (`DefaultPort`, 5000), so these must agree.
- `FaultInjectionEveryN` — `0` is off. Set it to `4` to give every 4th packet a wrong
  checksum, to see the ground terminal reject packets into the error table.

If the file is missing or invalid the transmitter falls back to these same defaults and shows
a warning in the window.

## Running it

Start the **ground terminal first**, so the port is open before a transmitter connects:

```
dotnet run --project FDMS.GroundTerminal.App
```

Then, in a second terminal, the transmitter:

```
dotnet run --project FDMS.Transmitter.App
```

In the transmitter window: load a `.dat` file from `FDMS.TestData` (the file name is the
tail number), then press Start. It sends one packet per second. Stop keeps your place in the
file; starting again after the file ends begins a new flight at sequence 1.

In the ground terminal window:

- **Live Data** — packets as they arrive, newest first, in a G-Force grid and an Attitude
  grid. The Plane drop-down filters new rows; Clear empties the grids.
- **Search** — pick a tail number, a `From` and `To` time as `yyyy-MM-dd HH:mm:ss`, and what
  to **Show**: `Both`, `G-Force` or `Attitude`. Show changes what is read from the database,
  not just which columns appear. A search returns at most 100 rows, oldest first.
- **Export to .txt** — writes the rows on screen in the same layout as the `.dat` files with
  the tail number added at the front: `C-GEFC, 2026-09-18, 9:44:03, -0.000587, ... ,`
- The bar at the bottom always shows packets received, good, bad, and the database status,
  in both modes.

### QA packet sender

To drive the ground terminal without the transmitter GUI, including deliberately malformed
packets:

```
powershell -File Tools\send-packets.ps1 -DatFile FDMS.TestData\C-GEFC.dat
powershell -File Tools\send-packets.ps1 -RawFile path\to\broken-packets.txt
```

## Running the tests

```
dotnet test FDMS.slnx
```

The database tests create a `FDMS_Tests` database on LocalDB from
`Database\01_create_tables.sql` and drop it when they finish, so each run starts clean. They
do not touch the Azure database and do not need the connection string secret. Without
LocalDB installed, those tests fail to connect.
