namespace RunningLate;

// the same steps for a live check and a replayed one
public class Checker(Database database, int runId)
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

        var decision = DelayRules.Decide(raw.Journey, recent, last);
        if (decision is null)
            return check;

        var number = (last?.Number ?? 0) + 1;
        await database.SaveDecisionAsync(runId, number, checkId.Value, decision);

        return check;
    }
}
