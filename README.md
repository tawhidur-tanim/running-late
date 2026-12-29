# Running Late

When my usual train is late, this works out when I'll really get in, looks for a quicker route and sends work an email.

Power Automate, C#, SQL Server and TfL's live train times.

![The board, showing 11 minutes late](images/board.png)

A demo, just before the test email was sent. The train times are real, from 27 December. I only changed the time I was needed at work, so I'd be late. It shows no other route because it stops looking once I'm on the train.

## How it works

```mermaid
flowchart LR
    tfl[TfL live trains] --> app[C# program]
    auto[Power Automate] -- every minute --> app
    app <--> db[(SQL Server)]
    db --> board[Board, a page on my PC]
    db --> report[Power BI]
    app -- email to send --> auto
    auto -- can I send this? --> db
    auto --> mail[Outlook]
```

Power Automate starts each check and sends the email. The C# program makes the decisions.

## When it sends an email

```mermaid
flowchart LR
    late["Over 10 minutes<br>late, 3 checks<br>in a row"] --> best[Find the earliest way in]
    best --> still{"Still over<br>10 minutes late?"}
    still -- no --> show[Show the route on the board]
    still -- yes --> send[Send one email]
    send --> update[Send one update<br>if my arrival moves<br>by over 10 minutes]
```

- SQL Server lets each email start only once, so a restart can't send it twice.
- With a calendar link, the email also names up to three meetings I'll miss.
- If TfL's data stops, the board says "I don't know".

## Run it

You need Windows, SQL Server 2019 or later with `sqlcmd`, the .NET 9 SDK, Power Automate for desktop and the new Outlook. TfL doesn't need a key for this.

```powershell
sqlcmd -S localhost -E -b -i sql\01_database.sql
Get-ChildItem sql\0[2-6]*.sql | ForEach-Object { sqlcmd -S localhost -E -b -I -d running_late -i $_.FullName }
dotnet publish app -c Release -o publish
```

Then add your journey and the flow: [docs/setup.md](docs/setup.md).

`dotnet test` checks the C# and the SQL in its own database, `running_late_test`. The flow has no automatic tests.

## Limits

- The flow has sent two test emails by itself, both to me. It hasn't sent one on a real late morning yet.
- It presses Send in the real Outlook window, so the PC has to stay unlocked.
- It assumes I left home on time, and it can't follow me onto a different route.
- If the line is closed and TfL has no other route, there is no arrival time, so no email goes out.

Powered by TfL Open Data.
