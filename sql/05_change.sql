-- run with: sqlcmd -S localhost -E -b -I -d running_late -i sql/05_change.sql
-- safe to run again

-- only used for a journey with one change
if col_length('dbo.journey_check', 'change_at_utc') is null
    alter table dbo.journey_check add
        change_at_utc datetime2(0) null,
        second_train_id varchar(50) null,
        second_board_at_utc datetime2(0) null;
go
