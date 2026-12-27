using Xunit;

namespace RunningLate.Tests;

// whole mornings, from TfL answers to what is saved in SQL Server
[Collection("database")]
public class MorningTests(TestDatabase db)
{
    private static readonly (string, string?, string?) OnTime = ("a", "08:23", "08:38");
    private static readonly (string, string?, string?) Late = ("a", "08:50", "09:05");      // at work 09:12
    private static readonly (string, string?, string?) Later = ("a", "09:10", "09:25");     // at work 09:32

    [Fact]
    public async Task A_delay_is_raised_once_on_the_third_check()
    {
        var run = await StartAsync();
        await PlayAsync(run, "07:40", OnTime, Late, Late);
        Assert.Equal(0, await DecisionsAsync(run));
        await PlayAsync(run, "07:43", Late);
        Assert.Equal(1, await DecisionsAsync(run));
        await PlayAsync(run, "07:44", Late, Late, Late, Late);
        Assert.Equal(1, await DecisionsAsync(run));
    }

    [Fact]
    public async Task A_delay_that_clears_up_is_not_raised()
    {
        var run = await StartAsync();
        await PlayAsync(run, "07:40", Late, Late, OnTime, Late, Late, OnTime, OnTime, OnTime);
        Assert.Equal(0, await DecisionsAsync(run));
    }

    [Fact]
    public async Task Exactly_ten_minutes_late_is_not_raised_but_a_bit_more_is()
    {
        var run = await StartAsync();
        var ten = ("a", "08:48", "09:03");
        await PlayAsync(run, "07:40", ten, ten, ten, ten);
        Assert.Equal(0, await DecisionsAsync(run));

        var justOver = ("a", "08:48", "09:03:40");
        await PlayAsync(run, "07:44", justOver, justOver, justOver);
        Assert.Equal(1, await DecisionsAsync(run));
    }

    [Fact]
    public async Task A_cancellation_is_raised_when_the_next_train_is_late()
    {
        var run = await StartAsync();
        (string, string?, string?) next = ("b", "08:53", "09:08");
        await PlayAsync(run, [Make.Check("08:00", OnTime, next)]);
        await PlayAsync(run, "08:01", next, next, next);
        Assert.Equal(1, await DecisionsAsync(run));
    }

    [Fact]
    public async Task A_second_delay_asks_again_but_only_after_ten_more_minutes()
    {
        var run = await StartAsync();
        (string, string?, string?) littleMore = ("a", "09:00", "09:15");   // at work 09:22, exactly ten more
        await PlayAsync(run, "07:40", Late, Late, Late, littleMore, littleMore, littleMore);
        Assert.Equal(1, await DecisionsAsync(run));
        await PlayAsync(run, "07:46", Later, Later);
        Assert.Equal(1, await DecisionsAsync(run));
        await PlayAsync(run, "07:48", Later, Later, Later, Later);
        Assert.Equal(2, await DecisionsAsync(run));
    }

    [Fact]
    public async Task Lost_data_is_unknown_and_breaks_the_row()
    {
        var run = await StartAsync();
        var lost = Make.Check("07:42") with { Home = new RawAnswer(null, "TfL took too long") };
        await PlayAsync(run, "07:40", Late, Late);
        Assert.Equal(Outcome.Unknown, (await NewChecker(run).RunAsync(lost)).Outcome);
        await PlayAsync(run, "07:43", Late, Late);
        Assert.Equal(0, await DecisionsAsync(run));
        await PlayAsync(run, "07:45", Late);
        Assert.Equal(1, await DecisionsAsync(run));
    }

    [Fact]
    public async Task A_missed_minute_breaks_the_row()
    {
        var run = await StartAsync();
        await PlayAsync(run, "07:40", Late, Late);
        await PlayAsync(run, "07:43", Late);
        Assert.Equal(0, await DecisionsAsync(run));
    }

    [Fact]
    public async Task A_restart_keeps_the_same_run_and_does_not_ask_twice()
    {
        var journey = Make.NewJourney();
        var first = await db.Database.StartRunAsync("LIVE", journey, Make.Day);
        await PlayAsync(first, "07:40", Late, Late, Late);

        var second = await db.Database.StartRunAsync("LIVE", journey, Make.Day);
        Assert.Equal(first, second);
        await PlayAsync(second, "07:43", Late, Late, Late, Late);
        // the same minute again
        await PlayAsync(second, "07:46", Late);
        Assert.Equal(1, await DecisionsAsync(second));
        Assert.Equal(7, await db.CountAsync("select count(*) from dbo.journey_check where run_id = @run_id", second));
    }

    [Fact]
    public async Task The_message_names_the_meetings()
    {
        using var http = new HttpClient(new FakeTfl(_ => File.ReadAllText("meetings.ics")));
        var meetings = new Meetings(http, "https://example.test/x.ics");

        var run = await StartAsync();
        foreach (var at in new[] { "07:40", "07:41", "07:42" })
            await new Checker(db.Database, run, Make.Email, meetings).RunAsync(Make.Check(at, ("a", "08:50", "09:15")));

        var decision = await db.Database.LastDecisionAsync(run);
        Assert.Equal("Delayed, in at 09:22. I will miss Morning catch-up at 09:15.", decision!.Message);
    }

    [Fact]
    public async Task Three_copies_at_once_ask_only_once()
    {
        var run = await StartAsync();
        await PlayAsync(run, "07:40", Late, Late);
        for (var minute = 42; minute < 46; minute++)
        {
            var raw = Make.Check($"07:{minute}", Late);
            await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => NewChecker(run).RunAsync(raw)));
        }

        Assert.Equal(1, await DecisionsAsync(run));
    }

    private Task<int> StartAsync() => db.Database.StartRunAsync("EDITED FOR TESTING", Make.Journey, Make.Day);

    // a new checker every time, so nothing can be remembered outside the database
    private Checker NewChecker(int run) => new(db.Database, run, Make.Email, null);

    private Task PlayAsync(int run, string start, params (string, string?, string?)[] minutes) =>
        PlayAsync(run, minutes.Select((train, i) => Make.Check(London.Clock(Make.At(start).AddMinutes(i)), train)));

    private async Task PlayAsync(int run, IEnumerable<RawCheck> checks)
    {
        foreach (var raw in checks)
            await NewChecker(run).RunAsync(raw);
    }

    private Task<int> DecisionsAsync(int run) => db.CountAsync("select count(*) from dbo.decision where run_id = @run_id", run);
}
