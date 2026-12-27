using Xunit;

namespace RunningLate.Tests;

[Collection("database")]
public class EmailSendTests(TestDatabase db)
{
    private static readonly (string, string?, string?) Late = ("a", "08:50", "09:05");      // at work 09:12
    private static readonly (string, string?, string?) Later = ("a", "09:10", "09:25");     // at work 09:32
    private static readonly (string, string?, string?) Latest = ("a", "09:30", "09:45");    // at work 09:52

    [Fact]
    public async Task An_email_starts_only_once()
    {
        var run = await StartAsync();
        var email = await DelayAsync(run, "07:40", Late);

        Assert.True(await db.StartSendAsync(email.Id));
        Assert.False(await db.StartSendAsync(email.Id));

        await db.SaveSendAsync(email.Id, "send pressed");
        Assert.False(await db.StartSendAsync(email.Id));
        Assert.Equal("send pressed", (await LastAsync(run)).Email);
    }

    [Fact]
    public async Task Five_flows_at_once_start_one_email()
    {
        var run = await StartAsync();
        var email = await DelayAsync(run, "07:40", Late);

        var started = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => db.StartSendAsync(email.Id)));

        Assert.Single(started, ok => ok);
    }

    [Fact]
    public async Task One_update_is_allowed_and_no_more()
    {
        var run = await StartAsync();
        await SendAsync(await DelayAsync(run, "07:40", Late), "send pressed");

        var update = await DelayAsync(run, "07:43", Later);
        Assert.Equal("Changed to 09:32.", update.Message);
        Assert.True(update.CanSend);
        await SendAsync(update, "send pressed");

        var third = await DelayAsync(run, "07:46", Latest);
        Assert.False(third.CanSend);
        Assert.False(await db.StartSendAsync(third.Id));
    }

    [Theory]
    [InlineData("not sent")]
    [InlineData(null)]
    public async Task Nothing_more_is_sent_after_one_that_did_not_go(string? result)
    {
        var run = await StartAsync();
        await SendAsync(await DelayAsync(run, "07:40", Late), result);

        var next = await DelayAsync(run, "07:43", Later);

        // work never heard about the first delay, so this is not called a change
        Assert.Equal("Delayed, in at 09:32.", next.Message);
        Assert.False(next.CanSend);
        Assert.False(await db.StartSendAsync(next.Id));
    }

    [Fact]
    public async Task A_message_that_is_no_longer_true_is_not_sent()
    {
        var run = await StartAsync();
        var email = await DelayAsync(run, "07:40", Late);

        await db.Database.SaveStillTrueAsync(email.Id, false);

        Assert.False(await db.StartSendAsync(email.Id));
    }

    [Fact]
    public async Task An_old_email_is_not_sent_once_there_is_a_newer_one()
    {
        var run = await StartAsync();
        var old = await DelayAsync(run, "07:40", Late);
        var update = await DelayAsync(run, "07:43", Later);

        Assert.False(await db.StartSendAsync(old.Id));
        Assert.True(await db.StartSendAsync(update.Id));
    }

    private Task<int> StartAsync() => db.Database.StartRunAsync("LIVE", Make.NewJourney(), Make.Day);

    private async Task<LastDecision> LastAsync(int run) => (await db.Database.LastDecisionAsync(run))!;

    // three checks in a row, then what the check command does before it asks for an email
    private async Task<LastDecision> DelayAsync(int run, string start, (string, string?, string?) train)
    {
        for (var i = 0; i < 3; i++)
        {
            var at = London.Clock(Make.At(start).AddMinutes(i));
            await new Checker(db.Database, run, Make.Email, null).RunAsync(Make.Check(at, train));
        }

        var last = await LastAsync(run);
        await db.Database.SaveStillTrueAsync(last.Id, true);

        return last;
    }

    private async Task SendAsync(LastDecision email, string? result)
    {
        Assert.True(await db.StartSendAsync(email.Id));

        if (result is not null)
            await db.SaveSendAsync(email.Id, result);
    }
}
