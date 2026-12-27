namespace RunningLate;

public static class ReplayRun
{
    public static async Task RunAsync(Settings settings, string folder, CancellationToken stop)
    {
        var checks = RawCheck.LoadFolder(folder);
        if (checks.Count == 0)
            throw new InvalidDataException($"No saved checks in {folder}.");
        if (checks.Any(c => c.Journey != checks[0].Journey || London.Day(c.At) != London.Day(checks[0].At)))
            throw new InvalidDataException("A replay needs one journey on one day.");

        var label = LabelFor(checks);
        var journey = checks[0].Journey;
        var database = new Database(settings.Database);
        var runId = await database.StartRunAsync(label, journey, London.Day(checks[0].At));
        var checker = new Checker(database, runId, label);

        Console.WriteLine($"[{label}] {journey.HomeStationName} to {journey.WorkStationName}, {checks.Count} saved checks");
        var gaps = checks.Zip(checks.Skip(1)).Count(pair => pair.Second.At - pair.First.At > TimeSpan.FromSeconds(90));
        if (gaps > 0)
            Console.WriteLine($"[{label}] {gaps} gap(s) where minutes are missing");
        foreach (var raw in checks)
        {
            stop.ThrowIfCancellationRequested();
            await checker.ProcessAsync(raw);
        }
    }

    public static string LabelFor(List<RawCheck> checks) =>
        checks.All(c => c.IsUntouched) ? "REPLAY" : "EDITED FOR TESTING";
}
