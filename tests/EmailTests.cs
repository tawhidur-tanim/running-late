using System.Net;
using Xunit;

namespace RunningLate.Tests;

public class EmailTests
{
    [Fact]
    public void Link_keeps_symbols_and_new_lines()
    {
        var link = Make.Email.Link("Late", "Tea & cake £5?\r\nIt's 100% #1+1");
        Assert.Equal("mailto:boss@example.com?subject=Late&body=Tea%20%26%20cake%20%C2%A35%3F%0D%0AIt%27s%20100%25%20%231%2B1", link);
    }

    [Theory]
    [InlineData("not an address")]
    [InlineData("Boss <boss@example.com>")]
    public void A_bad_address_is_refused(string to)
    {
        Assert.Throws<InvalidDataException>(() => (Make.Email with { To = to }).Validate());
    }

    [Fact]
    public void An_empty_address_is_allowed_because_it_turns_emails_off()
    {
        (Make.Email with { To = "" }).Validate();
    }

    [Fact]
    public void Only_meetings_I_would_miss_are_found()
    {
        var ics = File.ReadAllText("meetings.ics");
        Assert.Equal(["Morning catch-up at 09:15"], Meetings.Find(ics, Make.At("09:00"), Make.At("09:32")));
        Assert.Equal(["Morning catch-up at 09:15", "Budget review at 11:00"], Meetings.Find(ics, Make.At("09:00"), Make.At("11:05")));
        Assert.Empty(Meetings.Find(ics, Make.At("09:00"), Make.At("09:15")));
        Assert.Empty(Meetings.Find(ics, Make.At("09:20"), Make.At("09:18")));
    }

    [Theory]
    [InlineData("PRIVATE")]
    [InlineData("private")]
    [InlineData("Confidential")]
    [InlineData("X-OTHER")]
    public void A_private_meeting_keeps_its_name_private(string kind)
    {
        var ics = File.ReadAllText("meetings.ics").Replace("CLASS:PRIVATE", "CLASS:" + kind);
        var missed = Meetings.Find(ics, Make.At("12:30"), Make.At("13:10"));
        Assert.Equal(["a private meeting at 13:00"], missed);
    }

    [Fact]
    public async Task A_calendar_that_takes_too_long_gives_nothing()
    {
        var ics = File.ReadAllText("meetings.ics").Replace("FREQ=WEEKLY;BYDAY=MO,TU,WE,TH,FR", "FREQ=SECONDLY").Replace("20261201", "19000101");
        using var http = new HttpClient(new Fake(HttpStatusCode.OK, ics));
        var missed = new Meetings(http, "https://example.test/x.ics").MissedAsync(Make.At("09:00"), Make.At("09:32"));
        Assert.Null(await missed.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.OK, "<html>sign in</html>")]
    [InlineData(HttpStatusCode.OK, "")]
    public async Task A_calendar_that_fails_gives_nothing(HttpStatusCode status, string body)
    {
        using var http = new HttpClient(new Fake(status, body));
        Assert.Null(await new Meetings(http, "https://example.test/secret.ics").MissedAsync(Make.At("09:00"), Make.At("09:32")));
    }

    private class Fake(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
    }
}
