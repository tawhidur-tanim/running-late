using Xunit;

namespace RunningLate.Tests;

public class DelayRulesTests
{
    [Fact]
    public void Suggests_the_quicker_route_and_skips_the_message_if_it_gets_me_there()
    {
        var decision = Decide(null, "09:20", new OtherRoute("DLR, then Central line", Make.At("09:05")));
        Assert.Equal("DLR, then Central line", decision!.BestRoute);
        Assert.Equal(Make.At("09:20"), decision.UsualArriveAt);
        Assert.Null(decision.Message);
    }

    [Fact]
    public void Stays_on_the_usual_train_when_nothing_is_quicker()
    {
        var decision = Decide(null, "09:20", new OtherRoute("Bus", Make.At("09:20")));
        Assert.Equal("usual train from Woolwich", decision!.BestRoute);
        Assert.Contains("09:20", decision.Message);
    }

    [Fact]
    public void No_usual_trains_uses_the_other_route()
    {
        var checks = Three(at => new Check(at, Outcome.NoTrains) { OtherRoutes = [new("Bus", Make.At("09:30"))] });
        Assert.Equal("Bus", DelayRules.Decide(Make.Journey, Make.Email, checks, null)!.BestRoute);
    }

    [Fact]
    public void Getting_better_after_telling_work_asks_again()
    {
        Assert.Contains("Improved", Decide(new LastDecision(1, Make.At("09:30"), "usual train from Woolwich", true), "08:55")!.Message);
        // work was never told anything, so there is nothing to correct
        Assert.Null(Decide(new LastDecision(1, Make.At("09:30"), "usual train from Woolwich", false), "08:55")!.Message);
    }

    [Fact]
    public void Stops_asking_once_I_should_be_on_the_other_route()
    {
        var last = new LastDecision(1, Make.At("09:05"), "DLR", false);
        var before = Three(at => Late(at), "07:40");
        var after = Three(at => Late(at), "08:23");
        Assert.NotNull(DelayRules.Decide(Make.Journey, Make.Email, before, last));
        Assert.Null(DelayRules.Decide(Make.Journey, Make.Email, after, last));

        static Check Late(DateTime at) => new(at, Outcome.Known) { ArriveAt = Make.At("09:20") };
    }

    private static Decision? Decide(LastDecision? last, string arrive, params OtherRoute[] others) =>
        DelayRules.Decide(Make.Journey, Make.Email, Three(at => new Check(at, Outcome.Known)
        {
            ArriveAt = Make.At(arrive),
            OtherRoutes = [.. others]
        }), last);

    // three checks a minute apart, newest first
    private static List<Check> Three(Func<DateTime, Check> make, string start = "07:40") =>
        new[] { 2, 1, 0 }.Select(i => make(Make.At(start).AddMinutes(i))).ToList();
}
