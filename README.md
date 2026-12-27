# Running Late

When my usual train is delayed, this works out when I will really get to work, looks for a quicker route and drafts a message. It asks me first and never sends anything itself.

C# reads live trains from TfL and makes the decisions. SQL Server keeps every check and every question it asked. The approval box and the email are not built yet, so for now it prints the question and the draft.

## Running it

You need SQL Server 2019 or later, `sqlcmd` and the .NET 9 SDK. TfL doesn't need a key for this. In PowerShell:

```powershell
sqlcmd -S localhost -E -b -i sql/01_database.sql
sqlcmd -S localhost -E -b -I -d running_late -i sql/02_checks.sql
sqlcmd -S localhost -E -b -I -d running_late -i sql/03_decisions.sql
copy settings.example.json settings.json
dotnet run --project app -- live
```

Put your own journey in `settings.json`, which git ignores. The database line in it is only meant for a SQL Server on the same PC. Station ids come from `https://api.tfl.gov.uk/StopPoint/Search/<name>`.

Each live check is also saved to a file in `raw`, so a morning can be run again with the same rules:

```powershell
dotnet run --project app -- replay raw/2027-01-12-0815-0900
```

Each run starts by saying `LIVE`, `REPLAY` or `EDITED FOR TESTING`. The last one means a saved file was changed.

## How it decides

- It checks every minute from 45 minutes before I leave home until the train arrives, or 2 hours after I am needed at work.
- Late means against the time I need to be at work. It asks me only after three checks in a row more than 10 minutes late.
- It asks again only if the arrival then moves by more than 10 minutes, also for three checks in a row.
- It compares the usual train with TfL's other routes and picks the earliest arrival.
- If the data stops, it says "I don't know".

A train has the same number at both stations, so the arrival time is TfL's own live prediction plus my walk. A cancelled train drops out of the feed and the next one is used. Once my train leaves, it follows that train to the end.

It assumes I left home on time and took the usual train. If it has told me to change route, it can't follow me there, so it stops asking once I should have set off. TfL's planner showed live delays for the Tube and National Rail when I checked, but I haven't seen it do that for buses or the DLR.

## Tests

`dotnet test` needs a local SQL Server and makes its own database, `running_late_test`. The mornings in the tests are made up.

Powered by TfL Open Data.
