-- run with: sqlcmd -S localhost -E -b -I -d running_late -i sql/03_decisions.sql
-- safe to run again, it only creates what is missing

-- one row each time the program asks me something
if object_id('dbo.decision') is null
    create table dbo.decision
    (
        decision_id int identity primary key,
        run_id int not null constraint fk_decision_run references dbo.run (run_id),
        decision_no int not null,
        check_id int not null constraint fk_decision_check references dbo.journey_check (check_id),
        usual_arrive_at_utc datetime2(0) null,
        best_arrive_at_utc datetime2(0) not null,
        best_route varchar(200) not null,
        advice varchar(500) not null,
        message varchar(500) null,
        -- two copies of the program can't both raise the same one
        constraint uq_decision unique (run_id, decision_no)
    );
go
