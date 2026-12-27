-- run with: sqlcmd -S localhost -E -b -I -d running_late -i sql/04_emails.sql
-- safe to run again

-- true_at_utc is the last time the message was still right, or empty once it isn't.
-- 'send pressed' is all this can know. nothing here can tell if the email arrived
if col_length('dbo.decision', 'send_result') is null
    alter table dbo.decision add
        true_at_utc datetime2(0) null,
        send_started_at_utc datetime2(0) null,
        send_result varchar(12) null
            constraint ck_decision_send check (send_result in ('send pressed', 'not sent'));
go

-- names can have letters varchar can't hold
alter table dbo.decision alter column message nvarchar(1000) null;
go

-- gives ok = 1 only once for each email, even if two flows ask at the same moment.
-- a run sends one email and at most one update, and stops if one didn't go
create or alter procedure dbo.start_send
    @id int
as
begin
    set nocount on;
    set xact_abort on;

    begin transaction;

    declare @run_id int, @started int, @sent int;

    select @run_id = run_id
    from dbo.decision
    where decision_id = @id;

    select
        @started = count(send_started_at_utc),
        @sent = count(case when send_result = 'send pressed' then 1 end)
    from dbo.decision with (updlock, holdlock)
    where run_id = @run_id;

    update d
    set send_started_at_utc = sysutcdatetime()
    from dbo.decision d
    where d.decision_id = @id
        and d.message is not null
        and d.send_started_at_utc is null
        and d.true_at_utc > dateadd(minute, -2, sysutcdatetime())
        and @started = @sent
        and @started < 2
        and not exists
        (
            select 1
            from dbo.decision newer
            where newer.run_id = d.run_id
                and newer.decision_no > d.decision_no
        );

    select @@rowcount as ok;

    commit;
end;
go

create or alter procedure dbo.save_send
    @id int,
    @result varchar(12)
as
begin
    set nocount on;

    update dbo.decision
    set send_result = @result
    where decision_id = @id
        and send_started_at_utc is not null
        and send_result is null;

    select @@rowcount as ok;
end;
go
