using System.Net;
using Xunit;

namespace RunningLate.Tests;

// the check command: a new Morning each time, the way the flow runs it
[Collection("database")]
public class CheckTests(TestDatabase db)
{
    private static readonly (string, string?, string?) OnTime = ("a", "08:23", "08:38");
    private static readonly (string, string?, string?) Late = ("a", "08:50", "09:05");
    private static readonly (string, string?, string?) Later = ("a", "09:10", "09:25");

    private readonly Settings settings = Make.Settings with { Journey = Make.NewJourney() };
    private int asked;

    [Fact]
    public async Task Separate_checks_still_count_three_in_a_row()
    {
        Assert.False((await LiveAsync("07:40", Late)).Send);
        Assert.False((await LiveAsync("07:41", Late)).Send);

        var third = await LiveAsync("07:42", Late);

        Assert.True(third.Send);
        Assert.Equal("Running late, in at 09:12", third.Subject);
        Assert.StartsWith("mailto:boss@example.com?subject=Running%20late%2C%20in%20at%2009%3A12&body=", third.Link);
        Assert.True(await db.StartSendAsync(third.Decision));

        // the flow, or the whole PC, starts again
        Assert.False((await LiveAsync("07:43", Late)).Send);
    }

    [Fact]
    public async Task The_same_minute_is_only_checked_once()
    {
        await LiveAsync("07:40", OnTime);
        await LiveAsync("07:40", OnTime);

        Assert.Equal(1, asked);
    }

    [Fact]
    public async Task An_email_waits_if_the_arrival_has_just_moved()
    {
        await LiveAsync("07:40", Late);
        await LiveAsync("07:41", Late);
        var third = await LiveAsync("07:42", Late);

        var moved = await LiveAsync("07:43", Later);

        Assert.True(third.Send);
        Assert.False(moved.Send);
        Assert.False(await db.StartSendAsync(third.Decision));
    }

    [Fact]
    public async Task No_address_means_no_email()
    {
        var quiet = settings with { Email = Make.Email with { To = "" } };

        await LiveAsync("07:40", Late, quiet);
        await LiveAsync("07:41", Late, quiet);
        var third = await LiveAsync("07:42", Late, quiet);

        Assert.True(third.Decision > 0);
        Assert.False(third.Send);
        Assert.False(await db.StartSendAsync(third.Decision));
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
    public async Task A_replay_sends_only_a_test_and_only_when_asked()
    {
        using var folder = new TempFolder();
        foreach (var at in new[] { "07:40", "07:41", "07:42" })
            Make.Check(at, Late).Save(folder.Path);

        var quiet = await ReplayAsync(folder.Path, false);
        Assert.False(quiet.Send);
        Assert.True(quiet.Finished);
        Assert.Equal("REPLAY", quiet.Label);

        var test = await ReplayAsync(folder.Path, true);
        Assert.True(test.Send);
        Assert.Equal("Test: Running late, in at 09:12", test.Subject);
    }

    private async Task<State> ReplayAsync(string folder, bool sendTest)
    {
        State? state = null;
        for (var number = 1; number <= 3; number++)
            state = await new Morning(settings, db.Database).ReplayAsync(folder, number, sendTest);

        return state!;
    }

    private Task<State> LiveAsync(string at, params (string, string?, string?)[] trains) =>
        LiveAsync(at, settings, trains);

    private Task<State> LiveAsync(string at, (string, string?, string?) train, Settings other) =>
        LiveAsync(at, other, [train]);

    private async Task<State> LiveAsync(string at, Settings other, (string, string?, string?)[] trains)
    {
        using var folder = new TempFolder();
        using var http = new HttpClient(new FakeTfl(address => Answer(at, address, trains)));
        http.BaseAddress = new Uri("https://tfl.test/");

        var morning = new Morning(other, db.Database);
        return await morning.CheckAsync(new TflClient(http), null, folder.Path, Make.At(at), CancellationToken.None);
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
