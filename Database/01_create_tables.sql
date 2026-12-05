/*
 * FILE          : 01_create_tables.sql
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * DESCRIPTION   : Creates the four tables the ground terminal needs. Safe to run more than
 *                 once: each table is only created when it is not there yet, so running this
 *                 against a database that is already set up changes nothing.
 *
 *                 Run this against the FDMS database, not against master. For Azure SQL open
 *                 the FDMS database in SSMS or the portal query editor and run the whole file.
 *                 For a local LocalDB database run 00_create_database_localdb.sql first.
 *
 *                 This file is the schema the code is written against. FDMS.Tests runs this
 *                 same file when it builds its LocalDB test database, so the tests and a real
 *                 deployment can never drift apart.
 */

/* Aircraft: one row per tail number the ground terminal has heard from.
   FirstSeen and LastSeen are maintained by the repository's Aircraft upsert. */
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Aircraft')
CREATE TABLE dbo.Aircraft
(
    TailNumber varchar(10) NOT NULL CONSTRAINT PK_Aircraft PRIMARY KEY,
    FirstSeen  datetime2   NOT NULL,
    LastSeen   datetime2   NOT NULL
);

/* GForceParameters: the acceleration and weight half of each good packet.
   UQ_GForce is what makes a retried save idempotent: a packet that is sent again with the
   same StoredAt collides here instead of being stored twice. */
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'GForceParameters')
CREATE TABLE dbo.GForceParameters
(
    GForceId       int IDENTITY NOT NULL CONSTRAINT PK_GForceParameters PRIMARY KEY,
    TailNumber     varchar(10)  NOT NULL
        CONSTRAINT FK_GForce_Aircraft REFERENCES dbo.Aircraft (TailNumber),
    PacketSequence bigint       NOT NULL,
    TelemetryTime  datetime2    NOT NULL,
    AccelX         float        NOT NULL,
    AccelY         float        NOT NULL,
    AccelZ         float        NOT NULL,
    Weight         float        NOT NULL,
    StoredAt       datetime2    NOT NULL,
    CONSTRAINT UQ_GForce UNIQUE (TailNumber, PacketSequence, StoredAt)
);

/* AttitudeParameters: the altitude, pitch and bank half of each good packet.
   Both halves are written inside one transaction, so a packet is either fully stored or
   not stored at all. */
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AttitudeParameters')
CREATE TABLE dbo.AttitudeParameters
(
    AttitudeId     int IDENTITY NOT NULL CONSTRAINT PK_AttitudeParameters PRIMARY KEY,
    TailNumber     varchar(10)  NOT NULL
        CONSTRAINT FK_Attitude_Aircraft REFERENCES dbo.Aircraft (TailNumber),
    PacketSequence bigint       NOT NULL,
    TelemetryTime  datetime2    NOT NULL,
    Altitude       float        NOT NULL,
    Pitch          float        NOT NULL,
    Bank           float        NOT NULL,
    StoredAt       datetime2    NOT NULL,
    CONSTRAINT UQ_Attitude UNIQUE (TailNumber, PacketSequence, StoredAt)
);

/* ErrorPackets: packets that failed parsing, checksum or validation, kept exactly as they
   arrived so they can be reviewed later. There is no tail number column because a packet
   can be rejected before a usable tail number has been read out of it. */
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ErrorPackets')
CREATE TABLE dbo.ErrorPackets
(
    ErrorId        int IDENTITY  NOT NULL CONSTRAINT PK_ErrorPackets PRIMARY KEY,
    RawPacket      nvarchar(max) NOT NULL,
    SourceEndpoint nvarchar(500) NOT NULL,
    Reason         nvarchar(max) NOT NULL,
    StoredAt       datetime2     NOT NULL
);
