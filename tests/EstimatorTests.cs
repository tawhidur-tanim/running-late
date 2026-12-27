using Xunit;

namespace RunningLate.Tests;

public class EstimatorTests
{
    [Fact]
    public void Picks_the_first_train_I_can_walk_to()
    {
        // 08:15 plus an 8 minute walk is 08:23, so the 08:20 is too early
        var check = Estimator.Estimate(Make.Check("07:40", ("a", "08:20", "08:35"), ("b", "08:27", "08:42")), null);
        Assert.Equal("b", check.TrainId);
        Assert.Equal(Make.At("08:49"), check.ArriveAt);
        Assert.Equal(-11, check.LateMinutes);
    }

    [Fact]
    public void A_cancelled_train_means_the_next_one()
    {
        var before = Estimator.Estimate(Make.Check("08:00", ("a", "08:23", "08:38"), ("b", "08:53", "09:08")), null);
        var after = Estimator.Estimate(Make.Check("08:01", ("b", "08:53", "09:08")), before);
        Assert.Equal("b", after.TrainId);
        Assert.Equal(15, after.LateMinutes);
    }

    [Fact]
    public void Follows_the_train_after_it_leaves()
    {
        var waiting = Estimator.Estimate(Make.Check("08:22", ("a", "08:23", "08:38"), ("b", "08:30", "08:45")), null);
        var riding = Estimator.Estimate(Make.Check("08:24", ("a", null, "08:50"), ("b", "08:30", "08:45")), waiting);
        Assert.True(riding.OnBoard);
        Assert.Equal("a", riding.TrainId);
        Assert.Equal(Make.At("08:57"), riding.ArriveAt);

        var lost = Estimator.Estimate(Make.Check("08:30", ("b", "08:31", "08:46")), riding);
        Assert.Equal(Outcome.Unknown, lost.Outcome);

        var arrived = Estimator.Estimate(Make.Check("08:51", ("c", "08:55", "09:10")), riding with { At = Make.At("08:50") });
        Assert.Equal(Outcome.Arrived, arrived.Outcome);
    }

    [Fact]
    public void A_train_lost_long_ago_has_not_arrived()
    {
        var check = Estimator.Estimate(Make.Check("08:37", ("c", "08:55", "09:10")), Riding);
        Assert.Equal(Outcome.Unknown, check.Outcome);
    }

    [Fact]
    public void An_empty_board_is_not_an_arrival()
    {
        Assert.Equal(Outcome.Unknown, Estimator.Estimate(Make.Check("08:37"), Riding).Outcome);
    }

    [Fact]
    public void Still_knows_the_arrival_on_the_train_when_the_home_station_fails()
    {
        var raw = Make.Check("08:30", ("a", null, "08:50")) with { Home = new RawAnswer(null, "TfL took too long") };
        var check = Estimator.Estimate(raw, Riding);
        Assert.Equal("a", check.TrainId);
        Assert.Equal(Make.At("08:57"), check.ArriveAt);
    }

    [Fact]
    public void A_train_back_on_the_home_board_has_not_left()
    {
        var check = Estimator.Estimate(Make.Check("08:23", ("a", "08:26", "08:41")), Riding);
        Assert.False(check.OnBoard);
        Assert.Equal(Make.At("08:26"), check.BoardAt);
    }

    [Fact]
    public void Waits_a_few_minutes_before_calling_a_due_train_cancelled()
    {
        var waiting = Riding with { OnBoard = false };
        Assert.Equal(Outcome.Unknown, Estimator.Estimate(Make.Check("08:24", ("b", "08:30", "08:45")), waiting).Outcome);
        Assert.Equal("b", Estimator.Estimate(Make.Check("08:26", ("b", "08:30", "08:45")), waiting).TrainId);
    }

    [Fact]
    public void Says_when_the_other_routes_are_not_available()
    {
        var raw = Make.Check("08:00", ("a", "08:23", "08:38")) with { OtherRoutes = new RawAnswer(null, "TfL took too long") };
        var check = Estimator.Estimate(raw, null);
        Assert.Equal(Outcome.Known, check.Outcome);
        Assert.Contains("other routes not available", check.Note);
    }

    [Fact]
    public void Leave_and_needed_times_follow_the_summer_clock()
    {
        var summer = new DateOnly(2027, 7, 1);
        Assert.Equal(new DateTime(2027, 7, 1, 7, 23, 0), Make.Journey.AtStationUtc(summer));
        Assert.Equal(new DateTime(2027, 7, 1, 8, 0, 0), Make.Journey.NeededAtWorkUtc(summer));
    }

    // on the 08:23, due at Liverpool Street at 08:38 and at work at 08:45
    private static readonly Check Riding = new(Make.At("08:23"), Outcome.Known)
    {
        TrainId = "a",
        OnBoard = true,
        BoardAt = Make.At("08:23"),
        ArriveAt = Make.At("08:45"),
        LateMinutes = -15
    };

    [Fact]
    public void Says_unknown_when_an_answer_is_missing()
    {
        var raw = Make.Check("08:00", ("a", "08:23", "08:38")) with { Work = new RawAnswer(null, "TfL took too long") };
        var check = Estimator.Estimate(raw, null);
        Assert.Equal(Outcome.Unknown, check.Outcome);
        Assert.Null(check.ArriveAt);
        Assert.Contains("took too long", check.Note);
    }

    [Fact]
    public void Says_unknown_when_the_feed_has_stopped_updating()
    {
        var old = Make.Arrivals("07:55", [("a", "08:23")]);
        var raw = Make.Check("08:00", ("a", "08:23", "08:38")) with { Home = old };
        Assert.Equal(Outcome.Unknown, Estimator.Estimate(raw, null).Outcome);
    }

    [Fact]
    public void An_empty_board_only_means_no_trains_if_the_line_is_closed()
    {
        var empty = Make.Check("08:00");
        Assert.Equal(Outcome.Unknown, Estimator.Estimate(empty, null).Outcome);
        var suspended = empty with { Status = Make.Status(2, "Suspended") };
        Assert.Equal(Outcome.NoTrains, Estimator.Estimate(suspended, null).Outcome);

        // trains from other branches still show at Liverpool Street
        var elsewhere = Make.Check("08:00", ("x", null, "08:10")) with { Status = Make.Status(2, "Suspended") };
        Assert.Equal(Outcome.NoTrains, Estimator.Estimate(elsewhere, null).Outcome);
    }
}
