# Setting up Running Late

Run the commands in the [README](../README.md) first.

## Your journey

Copy `settings.example.json` to `settings.json`, which git ignores. Put in your stations, line, direction, times and walking minutes. `to` is who gets the email, and the messages say "Hi Sam", so change the name. With `to` empty, nothing is sent.

- Station ids come from `https://api.tfl.gov.uk/Line/<line>/StopPoints`, for example with `northern`. Use the `naptanId`.
- The direction can be `inbound`, `outbound` or the one on the platform signs. If the journey ends at the last stop of the line, use `inbound` or `outbound`.
- `calendar` takes a published calendar link (ICS), or leave it empty.

For a journey with one change, add this inside `journey`:

```json
"change": {
  "station": "940GZZLULNB",
  "stationName": "London Bridge",
  "line": "northern",
  "direction": "northbound",
  "minutes": 4
}
```

Both trains need live times. TfL often shows the first train at the change station only 20 to 30 minutes ahead, and until then the board says "I don't know".

## The flow

1. In Power Automate for desktop, make a new flow with Power Fx turned off.
2. Add four subflows: `Run`, `Morning`, `Email` and `Proof`.
3. Paste each file from `flow` into the subflow with the same name, and `1-main.txt` into `Main`.
4. At the top of `Main`, set the folder to where this project is.
5. Set the new Outlook as the default email app.

Start it in the morning and choose *Start my morning*. It checks from 45 minutes before you leave until the train arrives, or 2 hours after you're needed at work. Leave the mouse and keyboard alone while it sends an email.

The database saves each email as `send pressed` or `not sent`. `send pressed` only means the Outlook window closed, not that the email arrived. After `not sent`, nothing more is sent that morning, so check your sent emails.

## Replay an old morning

Live checks are saved in `raw`, one folder for each morning. Make `raw/demo`, or empty it, copy the files from one of them into it and choose *Replay the demo*.

It only sends an email if you pick the test email option. That email goes to the address in `settings.json`, so put your own there first. Its subject starts with `Test:`.

The board says `LIVE`, `REPLAY` or `EDITED FOR TESTING`. The last one means a saved file was changed.

## The report

Open `power-bi/RunningLate.pbip` in Power BI Desktop and press Refresh. It shows minutes lost, the worst journeys, how far off the first estimate was and the emails sent. It opens on live journeys that were followed to the end. Choose replays to see those instead.

## Other routes

I haven't seen TfL's planner show live delays for buses or the DLR, so those routes may look quicker than they are.
