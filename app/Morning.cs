namespace RunningLate;

public class Morning(Settings settings, Database database)
{
    private static readonly TimeSpan StartBefore = TimeSpan.FromMinutes(45);
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromHours(2);

    public async Task<State> CheckAsync(TflClient tfl, string rawFolder, DateTime now, CancellationToken stop)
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

        // a restart can ask twice in one minute
        if (recent.Count == 0 || recent[0].At < minute)
        {
            var raw = await tfl.CheckAsync(minute, journey, stop);
            raw.Save(Path.Combine(rawFolder, FolderName(day, journey)));

            var checker = new Checker(database, runId);
            await checker.RunAsync(raw);
        }

        var state = await StateAsync(runId, "LIVE");
        return state with { Pause = ToNextMinute(DateTime.UtcNow) };
    }

    // number is which saved check to run, and 1 starts a new replay
    public async Task<State> ReplayAsync(string folder, int number)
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

        await new Checker(database, runId.Value).RunAsync(raw);

        var state = await StateAsync(runId.Value, label);
        return state with
        {
            Finished = number == checks.Count,
            Pause = 1
        };
    }

    private async Task<State> StateAsync(int runId, string label)
    {
        var recent = await database.RecentChecksAsync(runId, 2);

        // twice in a row, in case the train only dropped off the board for a moment
        var arrived = recent.Count == 2 && recent.All(c => c.Outcome == Outcome.Arrived);
        var state = new State(arrived, label, recent[0].Describe());

        var last = await database.LastDecisionAsync(runId);
        if (last is null)
            return state;

        return state with { Advice = last.Advice, Message = last.Message ?? "" };
    }

    private static string FolderName(DateOnly day, Journey journey)
    {
        var times = $"{journey.LeaveHome:HHmm}-{journey.NeededAtWork:HHmm}";
        var walks = $"{journey.WalkToStationMinutes}-{journey.WalkToWorkMinutes}";
        var stations = $"{journey.HomeStation}-{journey.WorkStation}";

        return $"{day:yyyy-MM-dd}-{stations}-{times}-walk-{walks}";
    }

    private static int ToNextMinute(DateTime now) => 61 - now.Second;
}
