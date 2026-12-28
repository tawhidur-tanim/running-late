using System.Net;
using System.Net.NetworkInformation;
using Xunit;

namespace RunningLate.Tests;

[Collection("database")]
public class BoardTests(TestDatabase db)
{
    [Fact]
    public async Task Counts_late_checks_and_shows_the_decision()
    {
        var journey = Make.NewJourney();
        var board = new Board(db.Database, journey, Make.Day, "REPLAY");
        Assert.Null((await board.StateAsync()).Checked);

        var run = await db.Database.StartRunAsync("REPLAY", journey, Make.Day);
        var checker = new Checker(db.Database, run, Make.Email, null);
        await checker.RunAsync(Make.Check("07:40", ("a", "08:23", "08:38")));
        await checker.RunAsync(Make.Check("07:41", ("a", "08:50", "09:05")));

        var state = await board.StateAsync();
        Assert.Equal(("08:45", "09:12", 1), (state.First, state.Now, state.LateChecks));
        Assert.Null(state.Decision);

        await checker.RunAsync(Make.Check("07:42", ("a", "08:50", "09:05")));
        await checker.RunAsync(Make.Check("07:43", ("a", "08:50", "09:05")));

        state = await board.StateAsync();
        Assert.Equal(3, state.LateChecks);
        Assert.Contains("09:12", state.Decision);

        await checker.RunAsync(Make.Check("07:44") with { Home = new RawAnswer(null, "TfL took too long") });
        Assert.True((await board.StateAsync()).Unknown);

        // 07:46 was missed, so the row starts again
        await checker.RunAsync(Make.Check("07:45", ("a", "08:50", "09:05")));
        await checker.RunAsync(Make.Check("07:47", ("a", "08:50", "09:05")));
        Assert.Equal(1, (await board.StateAsync()).LateChecks);

        var json = System.Text.Json.JsonSerializer.Serialize(state);
        Assert.DoesNotContain(Make.Email.To, json);
    }

    [Fact]
    public async Task Without_a_day_it_shows_today()
    {
        var journey = Make.NewJourney();
        var today = London.Day(DateTime.UtcNow);
        var run = await db.Database.StartRunAsync("LIVE", journey, today);
        await db.Database.SaveCheckAsync(run, new Check(DateTime.UtcNow, Outcome.Unknown));

        var board = new Board(db.Database, journey, null, "LIVE");

        Assert.NotNull((await board.StateAsync()).Checked);
    }

    [Fact]
    public async Task Only_this_pc_can_open_it()
    {
        await using var app = new Board(db.Database, Make.Journey, Make.Day, "REPLAY").Build();
        await app.StartAsync();

        var listening = IPGlobalProperties.GetIPGlobalProperties()
            .GetActiveTcpListeners()
            .Where(l => l.Port == 5077)
            .ToList();

        Assert.NotEmpty(listening);
        Assert.All(listening, l => Assert.True(IPAddress.IsLoopback(l.Address)));

        using var http = new HttpClient();
        Assert.Contains("REPLAY", await http.GetStringAsync(Board.Address + "/state"));
        Assert.Contains("<title>Running Late", await http.GetStringAsync(Board.Address));

        using var other = new HttpRequestMessage(HttpMethod.Get, Board.Address + "/state");
        other.Headers.Host = "example.com";

        var answer = await http.SendAsync(other);
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
    }
}
