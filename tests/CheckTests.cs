using System.Net;
using Xunit;

namespace RunningLate.Tests;

// the check command: a new Morning each time, as if the PC had restarted
[Collection("database")]
public class CheckTests(TestDatabase db)
{
    private static readonly (string, string?, string?) OnTime = ("a", "08:23", "08:38");
    private static readonly (string, string?, string?) Late = ("a", "08:50", "09:05");

    private readonly Settings settings = Make.Settings with { Journey = Make.NewJourney() };
    private int asked;

    [Fact]
    public async Task Separate_checks_still_count_three_in_a_row()
    {
        Assert.Equal("", (await LiveAsync("07:40", Late)).Advice);
        Assert.Equal("", (await LiveAsync("07:41", Late)).Advice);

        var third = await LiveAsync("07:42", Late);

        Assert.Equal("Stay on the usual train from Woolwich, at work 09:12.", third.Advice);
        Assert.Equal("Hi, my train is delayed. I expect to be in at about 09:12.", third.Message);
    }

    [Fact]
    public async Task The_same_minute_is_only_checked_once()
    {
        await LiveAsync("07:40", OnTime);
        await LiveAsync("07:40", OnTime);

        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task It_waits_before_the_morning_and_stops_after_it()
    {
        var early = await LiveAsync("06:00", OnTime);
        Assert.False(early.Finished);
        Assert.Equal("First check at 07:30", early.Text);
        Assert.InRange(early.Pause, 1, 61);

        var over = await LiveAsync("11:01", OnTime);
        Assert.True(over.Finished);
        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task It_finishes_when_the_train_has_arrived()
    {
        await LiveAsync("08:36", ("a", null, "08:37"), ("b", "08:40", "08:55"));
        await LiveAsync("08:37", OnTime);
        await LiveAsync("08:38", ("a", null, "08:38"), ("b", "08:40", "08:55"));

        var first = await LiveAsync("08:39", ("b", "08:40", "08:55"));
        var second = await LiveAsync("08:40", ("b", "08:40", "08:55"));

        Assert.False(first.Finished);
        Assert.True(second.Finished);
        Assert.Contains("reached Liverpool Street", second.Text);
    }

    [Fact]
    public async Task A_replay_goes_through_the_saved_checks()
    {
        using var folder = new TempFolder();
        foreach (var at in new[] { "07:40", "07:41", "07:42" })
            Make.Check(at, Late).Save(folder.Path);

        State? state = null;
        for (var number = 1; number <= 3; number++)
            state = await new Morning(settings, db.Database).ReplayAsync(folder.Path, number);

        Assert.True(state!.Finished);
        Assert.Equal("REPLAY", state.Label);
        Assert.Contains("09:12", state.Advice);
    }

    private async Task<State> LiveAsync(string at, params (string, string?, string?)[] trains)
    {
        using var folder = new TempFolder();
        using var http = new HttpClient(new FakeTfl(address => Answer(at, address, trains)));
        http.BaseAddress = new Uri("https://tfl.test/");

        var morning = new Morning(settings, db.Database);
        return await morning.CheckAsync(new TflClient(http), folder.Path, Make.At(at), CancellationToken.None);
    }

    private string Answer(string at, string address, (string, string?, string?)[] trains)
    {
        var check = Make.Check(at, trains);

        if (address.Contains(settings.Journey.HomeStation + "/Arrivals"))
        {
            asked++;
            return check.Home.Body!;
        }

        if (address.Contains("/Arrivals"))
            return check.Work.Body!;

        return address.Contains("/Status") ? check.Status.Body! : check.OtherRoutes.Body!;
    }
}

public class FakeTfl(Func<string, string> answer) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
    {
        var body = answer(request.RequestUri!.ToString());
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
    }
}

public sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("running-late-test").FullName;

    public void Dispose() => Directory.Delete(Path, true);
}
