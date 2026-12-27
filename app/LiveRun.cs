namespace RunningLate;

public static class LiveRun
{
    private static readonly TimeSpan StartBefore = TimeSpan.FromMinutes(45);
    private static readonly TimeSpan GiveUpAfter = TimeSpan.FromHours(2);

    public static async Task RunAsync(Settings settings, int? minutes, CancellationToken stop)
    {
        var journey = settings.Journey;
        var day = London.Day(DateTime.UtcNow);
        var start = journey.LeaveHomeUtc(day) - StartBefore;
        var end = journey.NeededAtWorkUtc(day) + GiveUpAfter;

        // checks happen on the minute, so a restart can't squeeze two into one
        var next = NextMinute(DateTime.UtcNow);
        if (next < start)
            next = start;
        if (minutes is { } m && next.AddMinutes(m - 1) < end)
            end = next.AddMinutes(m - 1);
        if (next > end)
        {
            Console.WriteLine("Today's journey is already over.");
            return;
        }

        using var http = TflClient.CreateHttp();
        var tfl = new TflClient(http);
        var database = new Database(settings.Database);
        var folder = Path.Combine("raw", $"{day:yyyy-MM-dd}-{journey.LeaveHome:HHmm}-{journey.NeededAtWork:HHmm}");
        Checker? checker = null;
        var arrived = false;
        int saved = 0, failed = 0, missed = 0;

        Console.WriteLine($"[LIVE] {journey.HomeStationName} to {journey.WorkStationName}, first check at {London.Clock(next)}");
        while (next <= end)
        {
            await WaitUntilAsync(next, stop);

            // too late for this minute, because the PC was asleep or the last check was slow
            if (DateTime.UtcNow - next > TimeSpan.FromSeconds(30))
            {
                missed++;
                next = next.AddMinutes(1);
                continue;
            }

            try
            {
                var raw = await tfl.CheckAsync(next, journey, stop);
                raw.Save(folder);
                // SQL Server may still be starting, so this tries again each minute
                checker ??= new Checker(database, await database.StartRunAsync("LIVE", journey, day), "LIVE");
                var check = await checker.ProcessAsync(raw);
                saved++;

                // twice in a row, in case the train only dropped off the board for a moment
                if (arrived && check.Outcome == Outcome.Arrived)
                    break;
                arrived = check.Outcome == Outcome.Arrived;
            }
            // one bad check must not end the morning
            catch (Exception ex) when (!stop.IsCancellationRequested)
            {
                failed++;
                Console.Error.WriteLine($"[LIVE] {London.Clock(next)} check failed: {ex.Message}");
            }
            next = next.AddMinutes(1);
        }
        Console.WriteLine($"[LIVE] Finished: {saved} saved, {failed} failed, {missed} missed.");
    }

    private static DateTime NextMinute(DateTime now) => now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute)).AddMinutes(1);

    // short waits, so waking from sleep is noticed quickly
    private static async Task WaitUntilAsync(DateTime time, CancellationToken stop)
    {
        while (DateTime.UtcNow < time)
            await Task.Delay(1000, stop);
    }
}
