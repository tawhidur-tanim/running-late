namespace RunningLate;

// the same steps for a live check and a replayed one, but a replay has no calendar
public class Checker(Database database, int runId, Email email, Meetings? meetings)
{
    public async Task<Check> RunAsync(RawCheck raw)
    {
        var lastKnown = await database.LastKnownAsync(runId);
        var check = Estimator.Estimate(raw, lastKnown);

        var checkId = await database.SaveCheckAsync(runId, check);
        if (checkId is null)
            return check;

        var recent = await database.RecentChecksAsync(runId, DelayRules.InARow);
        var last = await database.LastDecisionAsync(runId);

        var decision = DelayRules.Decide(raw.Journey, email, recent, last);
        if (decision is null)
            return check;

        if (decision.Message is not null && meetings is not null)
        {
            var needed = raw.Journey.NeededAtWorkUtc(London.Day(raw.At));
            decision = await AddMeetingsAsync(decision, needed);
        }

        var number = (last?.Number ?? 0) + 1;
        await database.SaveDecisionAsync(runId, number, checkId.Value, decision);

        return check;
    }

    private async Task<Decision> AddMeetingsAsync(Decision decision, DateTime needed)
    {
        var missed = await meetings!.MissedAsync(needed, decision.BestArriveAt);

        if (missed is null)
            return decision with { Advice = $"{decision.Advice} Couldn't read the calendar, so check your meetings." };

        if (missed.Count == 0)
            return decision;

        var names = string.Join(", ", missed);
        var sentence = email.Missed.Replace("{meetings}", names);

        return decision with { Message = $"{decision.Message} {sentence}" };
    }
}
