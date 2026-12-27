-- run with: sqlcmd -S localhost -E -b -I -d running_late -i sql/02_checks.sql
-- safe to run again, it only creates what is missing
-- every *_utc column is utc, so clock changes do not matter

-- one row per morning when live, or per replay
if object_id('dbo.run') is null
    create table dbo.run
    (
        run_id int identity primary key,
        label varchar(20) not null
            constraint ck_run_label check (label in ('LIVE', 'REPLAY', 'EDITED FOR TESTING')),
        journey_date date not null,
        journey varchar(200) not null,
        needed_at_utc datetime2(0) not null,
        started_at_utc datetime2(0) not null constraint df_run_started default sysutcdatetime()
    );
go

-- a restart on the same morning carries on with the same live run
if not exists (select 1 from sys.indexes where name = 'ux_run_live' and object_id = object_id('dbo.run'))
    create unique index ux_run_live on dbo.run (journey_date, journey) where label = 'LIVE';
go

-- one row per check. arrive_at_utc is empty when the answer is "i don't know"
if object_id('dbo.journey_check') is null
    create table dbo.journey_check
    (
        check_id int identity primary key,
        run_id int not null constraint fk_check_run references dbo.run (run_id),
        checked_at_utc datetime2(0) not null,
        outcome varchar(10) not null
            constraint ck_check_outcome check (outcome in ('known', 'unknown', 'no trains', 'arrived')),
        train_id varchar(50) null,
        on_board bit not null,
        board_at_utc datetime2(0) null,
        arrive_at_utc datetime2(0) null,
        late_minutes int null,
        line_status varchar(100) null,
        note varchar(400) null,
        constraint uq_check unique (run_id, checked_at_utc),
        constraint ck_check_known check (outcome <> 'known' or (train_id is not null and arrive_at_utc is not null))
    );
go

-- the other routes journey planner offered at each check
if object_id('dbo.other_route') is null
    create table dbo.other_route
    (
        check_id int not null constraint fk_route_check references dbo.journey_check (check_id),
        route_no int not null,
        route varchar(200) not null,
        arrive_at_utc datetime2(0) not null,
        constraint pk_other_route primary key (check_id, route_no)
    );
go
