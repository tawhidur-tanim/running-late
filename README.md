# Running Late

When my usual train is delayed, this works out when I will really get to work, looks for a quicker route and writes the email to work.

A Power Automate flow runs the morning. Every minute it starts a small C# program, which reads live trains from TfL and decides what to do. SQL Server keeps every check, decision and email. A page on this PC shows what is happening.

![The board in the demo, showing 11 minutes late](images/board.png)

This is from the picture the flow saved in the demo, just before it sent the test email. The train times are real, recorded on 27 December. I only changed the time I was needed at work, to make it late. No other route is shown because it stops looking once I'm on the train.

## Setting it up

You need Windows, Power Automate for desktop, the new Outlook as the default email app, SQL Server 2019 or later, `sqlcmd` and the .NET 9 SDK. TfL doesn't need a key for this. In PowerShell:

```powershell
sqlcmd -S localhost -E -b -i sql/01_database.sql
sqlcmd -S localhost -E -b -I -d running_late -i sql/02_checks.sql
sqlcmd -S localhost -E -b -I -d running_late -i sql/03_decisions.sql
sqlcmd -S localhost -E -b -I -d running_late -i sql/04_emails.sql
sqlcmd -S localhost -E -b -I -d running_late -i sql/05_change.sql
sqlcmd -S localhost -E -b -I -d running_late -i sql/06_report.sql
dotnet publish app -c Release -o publish
```

In Power Automate for desktop, make a new flow with Power Fx turned off and add four subflows: `Run`, `Morning`, `Email` and `Proof`. Paste each file from `flow` into the subflow with the same name, and `1-main.txt` into `Main`. Change the folder at the top of `Main`.

Copy `settings.example.json` to `settings.json`, which git ignores, and put the stations, times and email address in it. Station ids come from `https://api.tfl.gov.uk/StopPoint/Search/<name>`. With a published calendar link (ICS), the email also names the meetings I would miss.

## What the flow does

I start it in the morning, and it does the rest:

1. It opens the board and checks the trains once a minute.
2. When a delay is confirmed, it saves a picture of the board.
3. It moves the board out of the way, opens the email in Outlook, checks that the right window is in front and presses Ctrl+Enter.
4. It stops when I arrive.

The demo has run twice with a test email, once with Outlook open and once with it closed. The flow sent both by itself, to my own address. It hasn't sent one on a real late morning yet.

The PC has to stay unlocked, because the flow uses the real Outlook window. I leave the mouse and keyboard alone while it sends. If that window isn't there or doesn't close, the email is saved as `not sent` and the flow doesn't try again. If it closes, it is saved as `send pressed`, which only means the window closed, not that the email arrived.

Each route can send one email and one update in a morning. SQL Server only lets each one start once, so a restart shouldn't send it twice. With no address in the settings, nothing is sent.

## Trying it with an old morning

Each live check is saved to a file in `raw`. Copy a morning to `raw/demo` and choose *Replay the demo* to run it through the same flow in a minute or two. A replay only sends an email if I choose the option with a test email, and its subject starts with `Test:`.

The board always says `LIVE`, `REPLAY` or `EDITED FOR TESTING`. The last one means a saved file was changed.

## How it decides

- It checks from 45 minutes before I leave home until the train arrives, or 2 hours after I am needed at work.
- Late means against the time I need to be at work. It acts after three checks in a row more than 10 minutes late.
- It sends the update only if the arrival then moves by more than 10 minutes, also for three checks in a row.
- It compares the usual train with TfL's other routes and picks the earliest arrival.
- If the data stops, it says "I don't know".

A train has the same number at both stations, so the arrival time is TfL's own live prediction plus my walk. A cancelled train drops out of the feed and the next one is used. Once my train leaves, it follows that train to the end.

If the line is closed and TfL has no other route, there is no arrival time to give, so no email goes out.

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

`power-bi/RunningLate.pbip` opens in Power BI Desktop. Press Refresh to load the data from SQL Server. It shows minutes lost, the worst journeys, how far off the first estimate was and the emails sent. Live journeys and replays are never added together, and it opens on the live ones.

## Tests

`dotnet test` needs a local SQL Server and makes its own database, `running_late_test`. The mornings, stations and calendar in the tests are made up. The flow has no automatic tests.

Powered by TfL Open Data.
