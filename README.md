# Running Late

When my usual train is delayed, this works out when I will really get to work, looks for a quicker route and writes the email to work.

A small C# program reads live trains from TfL and decides what to do, one check at a time. SQL Server keeps every check, decision and email. A page on this PC shows what is happening. The Power Automate flow that runs it every minute and sends the email is not here yet.

## Setting it up

You need SQL Server 2019 or later, `sqlcmd` and the .NET 9 SDK. TfL doesn't need a key for this. In PowerShell:

```powershell
sqlcmd -S localhost -E -b -i sql/01_database.sql
sqlcmd -S localhost -E -b -I -d running_late -i sql/02_checks.sql
sqlcmd -S localhost -E -b -I -d running_late -i sql/03_decisions.sql
sqlcmd -S localhost -E -b -I -d running_late -i sql/04_emails.sql
sqlcmd -S localhost -E -b -I -d running_late -i sql/05_change.sql
sqlcmd -S localhost -E -b -I -d running_late -i sql/06_report.sql
copy settings.example.json settings.json
dotnet run --project app -- check
```

Put the stations, times and email address in `settings.json`, which git ignores. Station ids come from `https://api.tfl.gov.uk/StopPoint/Search/<name>`. With a published calendar link (ICS), the email also names the meetings I would miss.

Each check writes its answer to `work/state.json`, with the email if there is one to send. Each route can have one email and one update in a morning, and SQL Server makes sure a restart never starts the same one twice. With no address in the settings, there is no email.

`dotnet run --project app -- board` shows the live run at `http://localhost:5077`.

## Trying it with an old morning

Each live check is saved to a file in `raw`. Copy a morning to `raw/demo` to run it again, one check at a time:

```powershell
$count = (Get-ChildItem raw/demo/*.json).Count
1..$count | ForEach-Object { dotnet run --project app -- check --replay raw/demo --number $_ }
```

A replay only prepares an email with `--send-test`, and its subject starts with `Test:`. The board takes `--replay` too.

Each answer starts with `LIVE`, `REPLAY` or `EDITED FOR TESTING`. The last one means a saved file was changed.

## How it decides

- It checks from 45 minutes before I leave home until the train arrives, or 2 hours after I am needed at work.
- Late means against the time I need to be at work. It acts after three checks in a row more than 10 minutes late.
- It writes an update only if the arrival then moves by more than 10 minutes, also for three checks in a row.
- It compares the usual train with TfL's other routes and picks the earliest arrival.
- If the data stops, it says "I don't know".

A train has the same number at both stations, so the arrival time is TfL's own live prediction plus my walk. A cancelled train drops out of the feed and the next one is used. Once my train leaves, it follows that train to the end.

If the line is closed and TfL has no other route, there is no arrival time to give, so there is no email.

It assumes I left home on time and took the usual train. If another route is quicker, the board says so, but it can't follow me there. TfL's planner showed live delays for the Tube and National Rail when I checked, but I haven't seen it do that for buses or the DLR.

## A journey with one change

Add the change to the journey in the settings:

```json
"change": {
  "station": "940GZZLULNB",
  "stationName": "London Bridge",
  "line": "northern",
  "direction": "northbound",
  "minutes": 4
}
```

The direction can be TfL's `inbound` or `outbound`, or the one on the platform signs, like `northbound`. If the journey ends at the last stop of the line, use `inbound` or `outbound`, because the platform there is named for the way back.

It needs live times for both trains. TfL often shows the first train at the change station only 20 to 30 minutes ahead, and until then this says it doesn't know.

## The report

`power-bi/RunningLate.pbip` opens in Power BI Desktop. Press Refresh to load the data from SQL Server. It shows minutes lost, the worst journeys, how far off the first estimate was and the emails sent, which stays at 0 until the flow is here. Live journeys and replays are never added together, and it opens on the live ones.

## Tests

`dotnet test` needs a local SQL Server and makes its own database, `running_late_test`. The mornings, stations and calendar in the tests are made up.

Powered by TfL Open Data.
