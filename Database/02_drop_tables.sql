/*
 * FILE          : 02_drop_tables.sql
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * DESCRIPTION   : Drops the four FDMS tables so 01_create_tables.sql can build them again.
 *
 *                 WARNING: this deletes every stored packet, including the error packets.
 *                 It is meant for resetting your own development database. Do not run it
 *                 against the shared Azure database unless the team has agreed to it.
 *
 *                 The tables are dropped children first, because GForceParameters and
 *                 AttitudeParameters both have a foreign key to Aircraft.
 */

IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'ErrorPackets')
    DROP TABLE dbo.ErrorPackets;

IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'AttitudeParameters')
    DROP TABLE dbo.AttitudeParameters;

IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'GForceParameters')
    DROP TABLE dbo.GForceParameters;

IF EXISTS (SELECT 1 FROM sys.tables WHERE name = 'Aircraft')
    DROP TABLE dbo.Aircraft;
