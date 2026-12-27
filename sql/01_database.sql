-- run with: sqlcmd -S localhost -E -b -i sql/01_database.sql
if db_id('running_late') is null
    create database running_late;
go
