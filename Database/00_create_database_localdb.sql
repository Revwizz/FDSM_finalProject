/*
 * FILE          : 00_create_database_localdb.sql
 * PROJECT       : SENG3020 - Flight Data Management System (FDMS)
 * DESCRIPTION   : Creates an empty FDMS database on LocalDB, for working without Azure.
 *                 Run this against master, then run 01_create_tables.sql against FDMS.
 *
 *                 Skip this file when you are using the shared Azure SQL database: the
 *                 database already exists there and Azure SQL does not allow CREATE
 *                 DATABASE from a user database.
 *
 * USAGE         : sqlcmd -S "(localdb)\MSSQLLocalDB" -i Database\00_create_database_localdb.sql
 */

IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = 'FDMS')
    CREATE DATABASE FDMS;
GO
