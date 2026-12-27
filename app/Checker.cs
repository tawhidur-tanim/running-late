namespace RunningLate;

// the same steps for a live check and a replayed one
public class Checker(Database database, int runId)
{
    public async Task<Check> RunAsync(RawCheck raw)
    {
        var lastKnown = await database.LastKnownAsync(runId);
        var check = Estimator.Estimate(raw, lastKnown);
        var checkId = await database.SaveCheckAsync(runId, check);

        Console.WriteLine($"{London.Clock(check.At)} {Describe(check)}");
        if (checkId is null)
        {
            Console.WriteLine($"{London.Clock(check.At)} already saved");
            return check;
        }

        var recent = await database.RecentChecksAsync(runId, DelayRules.InARow);
        var last = await database.LastAskedAsync(runId);
        var decision = DelayRules.Decide(raw.Journey, recent, last);
        if (decision is not null && await database.SaveDecisionAsync(runId, (last?.Number ?? 0) + 1, checkId.Value, decision))
        {
            Console.WriteLine($"Ask: {decision.Advice}");
            Console.WriteLine($"Draft, not sent: {decision.Message ?? "no message needed"}");
        }
        return check;
    }

    private static string Describe(Check check) => check.Outcome switch
    {
        Outcome.Known => $"at work {London.Clock(check.ArriveAt!.Value)}, {Late(check.LateMinutes!.Value)}. {check.Note}. " +
            $"Line: {check.LineStatus ?? "unknown"}",
        Outcome.Unknown => $"I don't know. {check.Note}",
        _ => check.Note ?? ""
    };

    private static string Late(int minutes) => minutes > 0 ? $"{minutes} min late" : "on time";
}
