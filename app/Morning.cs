namespace RunningLate;

public class Morning(Settings settings, Database database)
{
    private static readonly TimeSpan StartBefore = TimeSpan.FromMinutes(45);
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromHours(2);

    public async Task<State> CheckAsync(TflClient tfl, Meetings? meetings, string rawFolder, DateTime now, CancellationToken stop)
    {
        var journey = settings.Journey;
        var day = London.Day(now);
        var start = journey.LeaveHomeUtc(day) - StartBefore;
        var end = journey.NeededAtWorkUtc(day) + GiveUpAfter;

        if (now < start)
            return new State(false, "LIVE", $"First check at {London.Clock(start)}") { Pause = ToNextMinute(now) };

        if (now > end)
            return new State(true, "LIVE", "Today's journey is over");

        var runId = await database.StartRunAsync("LIVE", journey, day);
        var minute = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute));
        var recent = await database.RecentChecksAsync(runId, 1);

        // a restarted flow can ask twice in one minute
        if (recent.Count == 0 || recent[0].At < minute)
        {
            var raw = await tfl.CheckAsync(minute, journey, stop);
            raw.Save(Path.Combine(rawFolder, FolderName(day, journey)));

            var checker = new Checker(database, runId, settings.Email, meetings);
            await checker.RunAsync(raw);
        }

        var state = await StateAsync(runId, "LIVE", journey);
        return state with { Pause = ToNextMinute(DateTime.UtcNow) };
    }

    // number is which saved check to run, and 1 starts a new replay
    public async Task<State> ReplayAsync(string folder, int number, bool sendTest)
    {
        var checks = RawCheck.LoadReplay(folder);
        if (number < 1 || number > checks.Count)
            throw new InvalidDataException($"{folder} has checks 1 to {checks.Count}.");

        var raw = checks[number - 1];
        var day = London.Day(raw.At);
        var label = RawCheck.LabelFor(checks);

        var runId = number == 1
            ? await database.StartRunAsync(label, raw.Journey, day)
            : await database.FindRunAsync(label, raw.Journey, day);

        if (runId is null)
            throw new InvalidOperationException("Start the replay from check 1.");

        await new Checker(database, runId.Value, settings.Email, null).RunAsync(raw);

        var state = await StateAsync(runId.Value, label, raw.Journey);
        return state with
        {
            Finished = number == checks.Count,
            Pause = 1,
            Send = state.Send && sendTest
        };
    }

    private async Task<State> StateAsync(int runId, string label, Journey journey)
    {
        var recent = await database.RecentChecksAsync(runId, 5);

        // twice in a row, in case the train only dropped off the board for a moment
        var arrived = recent.Count > 1 && recent.Take(2).All(c => c.Outcome == Outcome.Arrived);
        var state = new State(arrived, label, recent[0].Describe());

        var last = await database.LastDecisionAsync(runId);
        if (last is null)
            return state;

        state = state with { Decision = last.Id, Advice = last.Advice };

        // no address means I don't want emails
        if (last.Message is null || !last.CanSend || settings.Email.To == "")
            return state;

        var send = !arrived && DelayRules.StillTrue(journey, recent, last);
        await database.SaveStillTrueAsync(last.Id, send);

        var subject = settings.Email.SubjectFor(last.ArriveAt, isTest: label != "LIVE");
        return state with
        {
            Send = send,
            Subject = subject,
            Link = settings.Email.Link(subject, last.Message)
        };
    }

    private static string FolderName(DateOnly day, Journey journey)
    {
        var times = $"{journey.LeaveHome:HHmm}-{journey.NeededAtWork:HHmm}";
        var walks = $"{journey.WalkToStationMinutes}-{journey.WalkToWorkMinutes}";
        var stations = $"{journey.HomeStation}-{journey.WorkStation}";

        if (journey.Change is not null)
            stations += $"-by-{journey.Change.Station}";

        return $"{day:yyyy-MM-dd}-{stations}-{times}-walk-{walks}";
    }

    private static int ToNextMinute(DateTime now) => 61 - now.Second;
}
