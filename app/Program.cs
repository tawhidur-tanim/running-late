using System.Globalization;
using RunningLate;

const string Usage = """
    live [--minutes 30]      check the trains every minute
    replay <folder>          run the same rules over a saved morning
    Both can take --settings <file>. The default is settings.json.
    """;

string? Option(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Cancel();
};

try
{
    var settingsPath = Option("--settings") ?? "settings.json";
    if (args is ["live", ..])
    {
        int? minutes = Option("--minutes") is { } text ? int.Parse(text, CultureInfo.InvariantCulture) : null;
        await LiveRun.RunAsync(Settings.Load(settingsPath), minutes, stop.Token);
    }
    else if (args is ["replay", var folder, ..])
        await ReplayRun.RunAsync(Settings.Load(settingsPath), folder, stop.Token);
    else
    {
        Console.WriteLine(Usage);
        return 1;
    }
    return 0;
}
catch (OperationCanceledException)
{
    Console.WriteLine("Stopped.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}
