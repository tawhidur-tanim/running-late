using System.Globalization;
using RunningLate;

const string Usage = """
    check                                  one live check
    check --replay <folder> --number <n>   one check from a saved morning
    Add --send-test to a replay to prepare a test email.

    board                                  show the live run in a browser
    board --replay <folder>                show the replay of that morning

    All of them can take --settings <file>. The default is settings.json.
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

            if (state.Send)
                Console.WriteLine($"Email ready: {state.Subject}");

            return 0;

        case "board":
            await ShowBoardAsync(Settings.Load(path), replay);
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
        return await morning.ReplayAsync(folder, number, args.Contains("--send-test"));
    }

    // done well inside a minute, so the next check is never held up
    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(40));

    using var http = TflClient.CreateHttp();
    using var calendar = Meetings.CreateHttp();

    var tfl = new TflClient(http);
    var meetings = string.IsNullOrEmpty(settings.Calendar) ? null : new Meetings(calendar, settings.Calendar);

    return await morning.CheckAsync(tfl, meetings, "raw", DateTime.UtcNow, limit.Token);
}

async Task ShowBoardAsync(Settings settings, string? folder)
{
    var journey = settings.Journey;
    DateOnly? day = null;
    var label = "LIVE";

    if (folder is not null)
    {
        var checks = RawCheck.LoadReplay(folder);
        journey = checks[0].Journey;
        day = London.Day(checks[0].At);
        label = RawCheck.LabelFor(checks);
    }

    var board = new Board(new Database(settings.Database), journey, day, label);
    await using var app = board.Build();

    Console.WriteLine($"Board: {Board.Address}");
    await app.RunAsync();
}
