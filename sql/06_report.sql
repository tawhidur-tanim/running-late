-- run with: sqlcmd -S localhost -E -b -I -d running_late -i sql/06_report.sql
-- safe to run again

-- one row per journey that was followed to the end, for the power bi page.
-- the last estimate stands in for the real arrival, because nothing records me walking in
create or alter view dbo.report_journey
as
select
    r.run_id,
    r.journey_date,
    concat
    (
        format(r.journey_date, 'd MMM', 'en-GB'), ' for ',
        format(r.needed_at_utc at time zone 'UTC' at time zone 'GMT Standard Time', 'HH:mm'),
        ' (', r.run_id, ')'
    ) as journey_name,
    case when r.label = 'LIVE' then 'Live' else 'Replay or test' end as data_kind,
    case when last_seen.late_minutes > 0 then last_seen.late_minutes else 0 end as minutes_lost,
    cast(round(datediff(second, first_seen.arrive_at_utc, last_seen.arrive_at_utc) / 60.0, 0) as int) as estimate_moved,
    (
        select count(*)
        from dbo.decision d
        where d.run_id = r.run_id and d.send_result = 'send pressed'
    ) as emails_sent
from dbo.run r
cross apply
(
    select top (1) c.arrive_at_utc
    from dbo.journey_check c
    where c.run_id = r.run_id and c.outcome = 'known'
    order by c.checked_at_utc
) first_seen
cross apply
(
    select top (1) c.arrive_at_utc, c.late_minutes
    from dbo.journey_check c
    where c.run_id = r.run_id and c.outcome = 'known'
    order by c.checked_at_utc desc
) last_seen
where exists
(
    select 1
    from dbo.journey_check c
    where c.run_id = r.run_id and c.outcome = 'arrived'
);
go
