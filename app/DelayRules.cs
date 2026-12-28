namespace RunningLate;

public record Decision(DateTime? UsualArriveAt, DateTime BestArriveAt, string BestRoute, string Advice, string? Message);

// the newest decision of a run, and whether work has already been told about a delay
public record LastDecision(int Number, DateTime ArriveAt, string Route, bool ToldWork)
{
    public int Id { get; init; }
    public string Advice { get; init; } = "";
    public string? Message { get; init; }
    public bool CanSend { get; init; }

    // null, 'started', 'send pressed' or 'not sent'
    public string? Email { get; init; }
}

// this only looks at saved checks, so a restart changes nothing
public static class DelayRules
{
    public const int InARow = 3;

    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(90);

    // recent is the newest checks of this run, newest first
    public static Decision? Decide(Journey journey, Email email, List<Check> recent, LastDecision? last)
    {
        if (recent.Count < InARow)
            return null;

        var checks = recent.Take(InARow).ToList();

        // a missed minute or an "i don't know" breaks the row
        for (var i = 1; i < checks.Count; i++)
        {
            if (checks[i - 1].At - checks[i].At > Gap)
                return null;
        }

        if (checks.Any(c => Best(journey, c) is null))
            return null;

        if (last is null)
        {
            var late = checks.All(c => IsLate(journey, c));
            return late ? Describe(journey, email, checks[0], false) : null;
        }

        // it can't see me on another route, so it stops deciding once I should have set off on one
        var changedRoute = last.Route != UsualName(journey);
        var setOff = checks[0].At >= journey.AtStationUtc(London.Day(checks[0].At));
        if (changedRoute && setOff)
            return null;

        var moved = checks.All(c => HasMoved(journey, c, last.ArriveAt));
        return moved ? Describe(journey, email, checks[0], last.ToldWork) : null;
    }

    // false once the arrival has moved, or nothing has been known for a few minutes
    public static bool StillTrue(Journey journey, List<Check> recent, LastDecision last)
    {
        var known = recent.FirstOrDefault(c => c.Outcome != Outcome.Unknown);

        if (known is null || recent[0].At - known.At > TimeSpan.FromMinutes(5))
            return false;

        return Best(journey, known) is not null && !HasMoved(journey, known, last.ArriveAt);
    }

    // the earliest way to get to work, or null when we don't know
    private static OtherRoute? Best(Journey journey, Check check)
    {
        var other = check.OtherRoutes.MinBy(r => r.ArriveAtUtc);

        if (check.Outcome == Outcome.NoTrains)
            return other;

        if (check.Outcome != Outcome.Known)
            return null;

        var usual = new OtherRoute(UsualName(journey), check.ArriveAt!.Value);
        if (other is not null && other.ArriveAtUtc < usual.ArriveAtUtc)
            return other;

        return usual;
    }

    // for the board, with the same gap as above
    public static int LateInARow(Journey journey, List<Check> recent)
    {
        var count = 0;
        foreach (var check in recent)
        {
            var missed = count > 0 && recent[count - 1].At - check.At > Gap;
            if (missed || !IsLate(journey, check))
                break;

            count++;
        }

        return count;
    }

    private static bool IsLate(Journey journey, Check check)
    {
        if (check.Outcome == Outcome.NoTrains)
            return true;

        return check.Outcome == Outcome.Known && IsTooLate(journey, check, check.ArriveAt!.Value);
    }

    private static bool IsTooLate(Journey journey, Check check, DateTime arrive)
    {
        var needed = journey.NeededAtWorkUtc(London.Day(check.At));
        return arrive - needed > Limit;
    }

    private static bool HasMoved(Journey journey, Check check, DateTime from)
    {
        var best = Best(journey, check)!;
        return (best.ArriveAtUtc - from).Duration() > Limit;
    }

    private static string UsualName(Journey journey) => $"usual train from {journey.HomeStationName}";

    private static Decision Describe(Journey journey, Email email, Check check, bool toldWork)
    {
        var best = Best(journey, check)!;
        var clock = London.Clock(best.ArriveAtUtc);

        string advice;
        if (check.ArriveAt is null)
            advice = $"No usual trains. Best route: {best.Name}, at work {clock}.";
        else if (best.ArriveAtUtc == check.ArriveAt)
            advice = $"Stay on the {best.Name}, at work {clock}.";
        else
            advice = $"Change to: {best.Name}, at work {clock} instead of {London.Clock(check.ArriveAt.Value)}.";

        // work only needs to hear if I am late, or if I said I would be
        string? message = null;
        if (IsTooLate(journey, check, best.ArriveAtUtc))
            message = toldWork ? email.Changed : email.Delayed;
        else if (toldWork)
            message = email.Improved;

        message = message?.Replace("{time}", clock);

        return new Decision(check.ArriveAt, best.ArriveAtUtc, best.Name, advice, message);
    }
}
