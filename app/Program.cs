using System.Globalization;
using RunningLate;

const string Usage = """
    check                                  one live check
    check --replay <folder> --number <n>   one check from a saved morning

    Both can take --settings <file>. The default is settings.json.
    """;

string? Option(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

try
{
    var path = Option("--settings") ?? "settings.json";
    var replay = Option("--replay");

    switch (args.FirstOrDefault())
    {
        case "check":
            State.DeleteOld();

            var state = await CheckAsync(Settings.Load(path), replay);
            state.Save();

            Console.WriteLine($"{state.Label} {state.Text}");
            if (state.Advice != "")
                Console.WriteLine(state.Advice);

            if (state.Message != "")
                Console.WriteLine($"Message, not sent: {state.Message}");

            return 0;

        default:
            Console.WriteLine(Usage);
            return 1;
    }
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

async Task<State> CheckAsync(Settings settings, string? folder)
{
    var morning = new Morning(settings, new Database(settings.Database));

    if (folder is not null)
    {
        var number = int.Parse(Option("--number") ?? "1", CultureInfo.InvariantCulture);
        return await morning.ReplayAsync(folder, number);
    }

    // done well inside a minute, so the next check is never held up
    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(40));

    using var http = TflClient.CreateHttp();

    var tfl = new TflClient(http);

    return await morning.CheckAsync(tfl, "raw", DateTime.UtcNow, limit.Token);
}
