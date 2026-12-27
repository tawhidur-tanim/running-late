using Xunit;

namespace RunningLate.Tests;

// a made-up journey: the red line from A to M, then the blue line from M to Z.
// on a good day it is 08:23, change at 08:40 for 08:45, at work 09:02
public class ChangeTests
{
    private static readonly Journey Journey = Make.Journey with
    {
        Line = "red",
        Change = new Change("MID", "Middle", "blue", "outbound", 3)
    };

    private static readonly (string, string)[] Blue = [("x", "08:42"), ("y", "08:45"), ("z", "08:52")];
    private static readonly (string, string)[] AtWork = [("x", "08:52"), ("y", "08:55"), ("z", "09:02")];

    [Fact]
    public void Both_trains_live_gives_the_arrival()
    {
        var check = Check("08:20", red: ("a", "08:23"), middle: ("a", "08:40"));

        Assert.Equal((Outcome.Known, "09:02"), (check.Outcome, Clock(check.ArriveAt)));
        Assert.Equal("y", check.SecondTrainId);
        Assert.Equal("Train at 08:23, change at Middle 08:40 for 08:45", check.Note);
    }

    [Fact]
    public void A_late_first_train_misses_the_connection()
    {
        // three minutes to change, so 08:43 is too late for the 08:45
        var check = Check("08:20", red: ("a", "08:26"), middle: ("a", "08:43"));

        Assert.Equal("z", check.SecondTrainId);
        Assert.Equal("09:09", Clock(check.ArriveAt));
    }

    [Fact]
    public void A_delay_on_the_second_line_only()
    {
        var check = Estimate("08:20",
            [("a", "08:23")], [("a", "08:40")],
            [("y", "09:05")], [("y", "09:15")], null);

        Assert.Equal("08:23", Clock(check.BoardAt));
        Assert.Equal("09:22", Clock(check.ArriveAt));
        Assert.Equal(22, check.LateMinutes);
    }

    [Fact]
    public void A_cancelled_first_train_moves_on_to_the_next()
    {
        var before = Check("08:15", red: ("a", "08:23"), middle: ("a", "08:40"));

        // gone from the board eight minutes before it was due
        var after = Check("08:16", red: ("b", "08:31"), middle: ("b", "08:48"), last: before);

        Assert.Equal(("b", "z"), (after.TrainId, after.SecondTrainId));
        Assert.False(after.OnBoard);
    }

    [Fact]
    public void No_live_time_at_the_change_is_said_and_not_guessed()
    {
        var waiting = Check("08:10", red: ("a", "08:23"), middle: ("other", "08:30"));

        Assert.Equal(Outcome.Unknown, waiting.Outcome);
        Assert.Null(waiting.ArriveAt);
        Assert.Equal("Train at 08:23, not on the live board at Middle yet", waiting.Note);

        // it leaves, and only shows up at the change a few minutes later
        var left = Check("08:24", red: ("b", "08:33"), middle: ("other", "08:30"), last: waiting);
        Assert.Equal((Outcome.Unknown, true), (left.Outcome, left.OnBoard));

        var seen = Check("08:28", red: ("b", "08:33"), middle: ("a", "08:41"), last: left);
        Assert.Equal((Outcome.Known, "a", "09:02"), (seen.Outcome, seen.TrainId, Clock(seen.ArriveAt)));
    }

    [Fact]
    public void No_live_second_train_is_said_and_not_guessed()
    {
        var check = Estimate("08:20", [("a", "08:23")], [("a", "08:40")], [("x", "08:42")], [("x", "08:52")], null);

        Assert.Equal(Outcome.Unknown, check.Outcome);
        Assert.Contains("no live blue train yet after 08:43", check.Note);
    }

    [Fact]
    public void Follows_the_whole_journey_to_the_end()
    {
        var first = Check("08:30", red: ("b", "08:33"), middle: ("a", "08:40"),
            last: Check("08:22", red: ("a", "08:23"), middle: ("a", "08:40")));
        Assert.True(first.OnBoard);

        // at Middle, waiting for the 08:45
        var changing = Check("08:41", red: ("c", "08:50"), middle: ("b", "08:50"), last: first);
        Assert.Equal((Outcome.Known, "y"), (changing.Outcome, changing.SecondTrainId));

        var second = Estimate("08:46", [], [("b", "08:50")], [("z", "08:52")], [("y", "08:56"), ("z", "09:02")], changing);
        Assert.Equal(("On the second train", "09:03"), (second.Note, Clock(second.ArriveAt)));

        var there = Estimate("08:57", [], [("c", "09:05")], [("w", "09:01")], [("z", "09:02")],
            second with { At = Make.At("08:56") });
        Assert.Equal(Outcome.Arrived, there.Outcome);
    }

    [Fact]
    public void A_first_train_cancelled_when_it_was_due()
    {
        var before = Check("08:22", red: ("a", "08:23"), middle: ("a", "08:40"));

        // the board at Middle has the next one and never shows mine again
        var waiting = before with { ChangeAt = null };
        var after = Check("08:24", red: ("b", "08:31"), middle: ("b", "08:48"), last: waiting);

        Assert.Equal(("b", false), (after.TrainId, after.OnBoard));
    }

    [Fact]
    public void A_first_train_that_stops_short_is_skipped()
    {
        var check = Estimate("08:15", [("short", "08:23"), ("b", "08:25")], [("b", "08:42")], Blue, AtWork, null);

        Assert.Equal("b", check.TrainId);
        Assert.Equal(Outcome.Known, check.Outcome);
    }

    [Fact]
    public void A_first_train_that_gets_there_early()
    {
        var riding = Check("08:37", red: ("b", "08:43"), middle: ("a", "08:40"),
            last: Check("08:22", red: ("a", "08:23"), middle: ("a", "08:40")));

        var there = Check("08:38", red: ("b", "08:43"), middle: ("c", "08:50"), last: riding);

        Assert.Equal((Outcome.Known, "y"), (there.Outcome, there.SecondTrainId));
    }

    [Fact]
    public void A_second_train_cancelled_when_it_was_due()
    {
        var changing = Check("08:44", red: ("c", "08:55"), middle: ("c", "09:12"),
            last: Check("08:39", red: ("c", "08:55"), middle: ("a", "08:40"),
                last: Check("08:22", red: ("a", "08:23"), middle: ("a", "08:40"))));
        Assert.Equal("y", changing.SecondTrainId);

        (string, string)[] blue = [("z", "08:52")];
        (string, string)[] work = [("z", "09:02")];

        // a few minutes to turn up again, then the next one
        var lost = Estimate("08:46", [("c", "08:55")], [("c", "09:12")], blue, work, changing);
        Assert.Equal(Outcome.Unknown, lost.Outcome);

        var next = Estimate("08:48", [("c", "08:55")], [("c", "09:12")], blue, work, changing);
        Assert.Equal((Outcome.Known, "z"), (next.Outcome, next.SecondTrainId));
    }

    [Fact]
    public void A_closed_line_says_no_trains()
    {
        var raw = Raw("08:20", [], [], Blue, AtWork) with { Status = Make.Status(2, "Suspended") };

        Assert.Equal(Outcome.NoTrains, Estimator.Estimate(raw, null).Outcome);
    }

    [Fact]
    public void A_broken_board_is_unknown()
    {
        var raw = Raw("08:20", [("a", "08:23")], [("a", "08:40")], Blue, AtWork);
        raw = raw with { Change = new RawAnswer(null, "TfL took too long") };

        var check = Estimator.Estimate(raw, null);

        Assert.Equal(Outcome.Unknown, check.Outcome);
        Assert.Contains("TfL took too long", check.Note);
    }

    [Fact]
    public void The_platform_decides_which_way_a_train_goes()
    {
        var answer = Make.Body(new[]
        {
            Train("1", "Westbound - Platform 1"),
            Train("2", "Eastbound - Platform 2"),
            Train("3", "Platform 5")
        });

        var trains = TflParser.Trains(answer, "red", "westbound")!;

        Assert.Equal(["1", "3"], trains.Select(t => t.Id));
    }

    [Fact]
    public void Trains_at_the_last_stop_are_kept()
    {
        // their platform is already named for the way back
        var answer = Make.Body(new[]
        {
            new
            {
                vehicleId = "1",
                lineId = "red",
                platformName = "Northbound - Platform 1",
                expectedArrival = "2027-01-12T08:23:00Z",
                timestamp = "2027-01-12T08:00:00Z"
            }
        });

        Assert.Single(TflParser.Trains(answer, "red", "inbound")!);
    }

    // like the District line, where both ways can be called inbound
    private static object Train(string id, string platform) => new
    {
        vehicleId = id,
        lineId = "red",
        direction = "inbound",
        platformName = platform,
        expectedArrival = "2027-01-12T08:23:00Z",
        timestamp = "2027-01-12T08:00:00Z"
    };

    [Fact]
    public void The_usual_route_is_not_offered_as_another_one()
    {
        var answer = Make.Body(new
        {
            journeys = new[] { Route("red", "blue"), Route("green", "blue"), Route("red") }
        });

        var routes = TflParser.OtherRoutes(answer, Journey)!;

        Assert.Equal(["green, then blue", "red"], routes.Select(r => r.Name));
    }

    private static object Route(params string[] lines) => new
    {
        arrivalDateTime = "2027-01-12T08:55:00",
        legs = lines.Select(line => new
        {
            instruction = new { summary = line },
            routeOptions = new[] { new { lineIdentifier = new { id = line } } }
        })
    };

    private static Check Check(string at, (string, string) red, (string, string) middle, Check? last = null) =>
        Estimate(at, [red], [middle], Blue, AtWork, last);

    private static Check Estimate(string at, (string, string)[] home, (string, string)[] middle,
        (string, string)[] blue, (string, string)[] work, Check? last) =>
        Estimator.Estimate(Raw(at, home, middle, blue, work), last);

    private static RawCheck Raw(string at, (string, string)[] home, (string, string)[] middle,
        (string, string)[] blue, (string, string)[] work)
    {
        var change = Board(at, "red", middle).Concat(Board(at, "blue", blue));

        return Make.Check(at) with
        {
            Journey = Journey,
            Home = Make.Body(Board(at, "red", home)),
            Change = Make.Body(change),
            Work = Make.Body(Board(at, "blue", work))
        };
    }

    // like the real boards, some trains have no direction
    private static IEnumerable<object> Board(string at, string line, (string Id, string Time)[] trains) =>
        trains.Select(t => new
        {
            vehicleId = t.Id,
            lineId = line,
            expectedArrival = Make.At(t.Time).ToString("yyyy-MM-ddTHH:mm:ssZ"),
            timestamp = Make.At(at).ToString("yyyy-MM-ddTHH:mm:ssZ")
        });

    private static string? Clock(DateTime? time) => time is null ? null : London.Clock(time.Value);
}
