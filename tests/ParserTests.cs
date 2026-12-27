using Xunit;

namespace RunningLate.Tests;

public class ParserTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<html>busy</html>")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[1]")]
    [InlineData("""[{"lineId":"elizabeth","direction":"outbound","vehicleId":"1"}]""")]
    [InlineData("""[{"lineId":"elizabeth","direction":"outbound","vehicleId":"1","expectedArrival":"soon","timestamp":"now"}]""")]
    public void A_bad_answer_gives_nothing_instead_of_crashing(string? body)
    {
        var answer = new RawAnswer(body, null);
        Assert.Null(TflParser.Trains(answer, "elizabeth", "outbound"));
        Assert.Null(TflParser.OtherRoutes(answer, Make.Journey));
        Assert.Null(TflParser.Status(answer));
    }

    [Fact]
    public void Trains_the_other_way_or_without_a_number_are_left_out()
    {
        var answer = new RawAnswer("""
            [{"lineId":"elizabeth","direction":"inbound","vehicleId":"1","expectedArrival":"2027-01-12T08:23:00Z","timestamp":"2027-01-12T08:00:00Z"},
             {"lineId":"elizabeth","direction":"outbound","expectedArrival":"2027-01-12T08:23:00Z","timestamp":"2027-01-12T08:00:00Z"},
             {"lineId":"elizabeth","direction":"outbound","vehicleId":"3","expectedArrival":"2027-01-12T08:23:00Z","timestamp":"2027-01-12T08:00:00Z"}]
            """, null);
        Assert.Equal("3", Assert.Single(TflParser.Trains(answer, "elizabeth", "outbound")!).Id);
    }

    [Fact]
    public void Journey_planner_times_are_read_as_london_time()
    {
        var answer = new RawAnswer("""{"journeys":[{"arrivalDateTime":"2027-07-01T09:00:00","legs":[{"instruction":{"summary":"DLR"}}]}]}""", null);
        Assert.Equal(new DateTime(2027, 7, 1, 8, 0, 0), TflParser.OtherRoutes(answer, Make.Journey)![0].ArriveAtUtc);
    }
}
