namespace RunningLate;

public enum Outcome { Known, Unknown, NoTrains, Arrived }

public record Check(DateTime At, Outcome Outcome)
{
    public string? TrainId { get; init; }
    public bool OnBoard { get; init; }
    public DateTime? BoardAt { get; init; }

    // at work, including the walk
    public DateTime? ArriveAt { get; init; }

    // only for a journey with a change
    public DateTime? ChangeAt { get; init; }
    public string? SecondTrainId { get; init; }
    public DateTime? SecondBoardAt { get; init; }

    // below zero is early
    public int? LateMinutes { get; init; }
    public string? LineStatus { get; init; }
    public string? Note { get; init; }
    public List<OtherRoute> OtherRoutes { get; init; } = [];

    public string Describe()
    {
        var clock = London.Clock(At);

        if (Outcome == Outcome.Unknown)
            return $"{clock} I don't know. {Note}";

        if (Outcome != Outcome.Known)
            return $"{clock} {Note}";

        var late = LateMinutes > 0 ? $"{LateMinutes} min late" : "on time";
        return $"{clock} at work {London.Clock(ArriveAt!.Value)}, {late}. {Note}. Line: {LineStatus ?? "unknown"}";
    }
}

public static class Estimator
{
    // older than this and the feed has stopped, even if it still answers
    private static readonly TimeSpan TooOld = TimeSpan.FromMinutes(3);

    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan Recent = TimeSpan.FromMinutes(5);

    // a train disappears from the feed around when it leaves, not exactly then
    private static readonly TimeSpan Leeway = TimeSpan.FromSeconds(90);

    // closed, suspended, planned closure, not running, service closed
    public static readonly int[] NotRunning = [1, 2, 4, 16, 20];

    public static Check Estimate(RawCheck raw, Check? last)
    {
        if (raw.Journey.Change is not null)
            return ChangeEstimator.Estimate(raw, last);

        var journey = raw.Journey;
        var status = TflParser.Status(raw.Status);

        var home = TflParser.Trains(raw.Home, journey.Line, journey.Direction);
        home = Usable(home, raw.At);

        var work = TflParser.Trains(raw.Work, journey.Line, journey.Direction);
        work = Usable(work, raw.At);

        var result = new Check(raw.At, Outcome.Unknown) { LineStatus = status?.Text };

        if (last is not null && HasLeft(last, home, raw.At))
        {
            // give it a few minutes to show up again before calling it cancelled
            var following = FollowTrain(result, raw, last, work);
            if (following.Outcome != Outcome.Unknown || last.OnBoard || raw.At - last.BoardAt < Patience)
                return following;
        }

        var others = OtherRoutes(raw);
        var noOthers = others is null ? ", other routes not available" : "";
        result = result with { OtherRoutes = others ?? [] };

        if (home is null || work is null)
            return result with { Note = Problem(home is null ? raw.Home : raw.Work) };

        // a cancelled train drops out of the feed, so this moves on to the next one
        var trains = home
            .Select(t => new
            {
                t.Id,
                Board = t.ExpectedUtc,
                Arrive = work.FirstOrDefault(w => w.Id == t.Id)?.ExpectedUtc
            })
            .Where(t => t.Arrive > t.Board)
            .ToList();

        var atStation = journey.AtStationUtc(London.Day(raw.At));
        var next = trains
            .Where(t => t.Board >= atStation)
            .MinBy(t => t.Arrive);

        if (next is not null)
        {
            var found = OnTrain(result, journey, next.Id, next.Board, next.Arrive!.Value);
            return found with { Note = $"Train at {London.Clock(next.Board)}{noOthers}" };
        }

        if (trains.Count == 0 && status is not null && NotRunning.Contains(status.Severity))
            return result with { Outcome = Outcome.NoTrains, Note = $"No trains: {status.Text}{noOthers}" };

        return result with { Note = $"No train found that reaches {journey.WorkStationName}" };
    }

    // true when my train is off the home board and it was due to go.
    // without a home board, go by what the last check said
    private static bool HasLeft(Check last, List<Train>? home, DateTime at)
    {
        if (home is null)
            return last.OnBoard;

        return home.All(t => t.Id != last.TrainId) && last.BoardAt <= at + Leeway;
    }

    // I'm on the train now, so only the board at the other end matters
    private static Check FollowTrain(Check result, RawCheck raw, Check last, List<Train>? work)
    {
        if (work is null)
            return result with { Note = Problem(raw.Work) };

        var mine = work.FirstOrDefault(t => t.Id == last.TrainId);
        if (mine is not null)
        {
            var riding = OnTrain(result, raw.Journey, mine.Id, last.BoardAt!.Value, mine.ExpectedUtc);
            return riding with { OnBoard = true, Note = "On the train" };
        }

        // it only counts as arrived if it was still on the board a moment ago.
        // an empty board is more likely a fault than an arrival
        var due = last.ArriveAt!.Value.AddMinutes(-raw.Journey.WalkToWorkMinutes) <= raw.At + Leeway;
        if (due && work.Count > 0 && raw.At - last.At < Recent)
            return result with { Outcome = Outcome.Arrived, Note = $"Train reached {raw.Journey.WorkStationName}" };

        return result with { Note = "Lost sight of my train" };
    }

    public static List<OtherRoute>? OtherRoutes(RawCheck raw)
    {
        var walk = raw.Journey.WalkToWorkMinutes;

        return TflParser.OtherRoutes(raw.OtherRoutes, raw.Journey)?
            .Select(r => r with { ArriveAtUtc = r.ArriveAtUtc.AddMinutes(walk) })
            .OrderBy(r => r.ArriveAtUtc)
            .ToList();
    }

    public static Check OnTrain(Check result, Journey journey, string id, DateTime board, DateTime trainArrives)
    {
        var arrive = trainArrives.AddMinutes(journey.WalkToWorkMinutes);
        var late = arrive - journey.NeededAtWorkUtc(London.Day(result.At));
        return result with
        {
            Outcome = Outcome.Known,
            TrainId = id,
            BoardAt = board,
            ArriveAt = arrive,
            LateMinutes = (int)Math.Floor(late.TotalMinutes)
        };
    }

    public static List<Train>? Usable(List<Train>? trains, DateTime at)
    {
        if (trains is null || trains.Count == 0)
            return trains;

        var newest = trains.Max(t => t.SentUtc);
        return at - newest > TooOld ? null : trains;
    }

    public static string Problem(RawAnswer answer) =>
        $"No usable train times: {answer.Error ?? "TfL's answer was out of date or not readable"}";
}
