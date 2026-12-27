namespace RunningLate;

// the same idea as Estimator, for a journey with one change.
// it only gives an arrival when both trains are on TfL's live boards
public static class ChangeEstimator
{
    private static readonly TimeSpan Leeway = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(3);

    public static Check Estimate(RawCheck raw, Check? last)
    {
        var journey = raw.Journey;
        var change = journey.Change!;
        var status = TflParser.Status(raw.Status);
        var closed = status is not null && Estimator.NotRunning.Contains(status.Severity);

        var home = Trains(raw.Home, journey.Line, journey.Direction, raw.At);
        var firstLine = Trains(raw.Change!, journey.Line, journey.Direction, raw.At);
        var secondLine = Trains(raw.Change!, change.Line, change.Direction, raw.At);
        var work = Trains(raw.Work, change.Line, change.Direction, raw.At);

        var result = new Check(raw.At, Outcome.Unknown) { LineStatus = status?.Text };

        if (firstLine is null || secondLine is null)
            return result with { Note = Estimator.Problem(raw.Change!) };

        if (work is null)
            return result with { Note = Estimator.Problem(raw.Work) };

        if (last is not null && IsOnSecond(last, secondLine, raw.At))
        {
            // if it never moved it was probably cancelled, so look for another one
            var following = FollowSecond(result, raw, last, work);
            var seenMoving = last.At > last.SecondBoardAt;

            if (following.Outcome != Outcome.Unknown || seenMoving || raw.At - last.At < Patience)
                return following;
        }

        string start;
        if (last is not null && IsOnFirst(last, home, firstLine, raw.At))
        {
            result = result with { TrainId = last.TrainId, BoardAt = last.BoardAt, OnBoard = true };
            start = "On the train";
        }
        else
        {
            result = result with { OtherRoutes = Estimator.OtherRoutes(raw) ?? [] };

            if (home is null)
                return result with { Note = Estimator.Problem(raw.Home) };

            if (home.Count == 0 && closed)
                return result with { Outcome = Outcome.NoTrains, Note = $"No trains: {status!.Text}" };

            var first = FindFirst(journey, home, firstLine, raw.At);
            if (first is null)
                return result with { Note = $"No live {journey.Line} train yet at {journey.HomeStationName} for when I get there" };

            result = result with { TrainId = first.Id, BoardAt = first.ExpectedUtc };
            start = $"Train at {London.Clock(first.ExpectedUtc)}";
        }

        if (secondLine.Count == 0 && closed)
            return result with { Outcome = Outcome.NoTrains, Note = $"No trains: {status!.Text}" };

        var changeAt = AtChange(result, last, firstLine);
        if (changeAt is null)
            return result with { Note = $"{start}, not on the live board at {change.StationName} yet" };

        result = result with { ChangeAt = changeAt };

        // a late first train misses the connection, and this finds the one after
        var ready = changeAt.Value.AddMinutes(change.Minutes);
        var second = secondLine
            .Where(t => t.ExpectedUtc >= ready)
            .OrderBy(t => t.ExpectedUtc)
            .FirstOrDefault(t => IsLaterOn(t, work));

        if (second is null)
            return result with { Note = $"{start}, no live {change.Line} train yet after {London.Clock(ready)}" };

        var arrive = work.First(t => t.Id == second.Id).ExpectedUtc;
        var note = $"{start}, change at {change.StationName} {London.Clock(changeAt.Value)} for {London.Clock(second.ExpectedUtc)}";

        return Estimator.OnTrain(result, journey, result.TrainId!, result.BoardAt!.Value, arrive) with
        {
            SecondTrainId = second.Id,
            SecondBoardAt = second.ExpectedUtc,
            Note = note
        };
    }

    // the first one that gets to the change. the board there may not reach far
    // enough ahead yet, so then it is just the first one
    private static Train? FindFirst(Journey journey, List<Train> home, List<Train> firstLine, DateTime at)
    {
        var atStation = journey.AtStationUtc(London.Day(at));

        var coming = home
            .Where(t => t.ExpectedUtc >= atStation)
            .OrderBy(t => t.ExpectedUtc)
            .ToList();

        return coming.FirstOrDefault(t => IsLaterOn(t, firstLine)) ?? coming.FirstOrDefault();
    }

    private static bool IsLaterOn(Train train, List<Train> board) =>
        board.Any(t => t.Id == train.Id && t.ExpectedUtc > train.ExpectedUtc);

    // true when my first train was due and is off the home board
    private static bool IsOnFirst(Check last, List<Train>? home, List<Train> firstLine, DateTime at)
    {
        // a train behind mine is on the board at the change and mine never was,
        // so mine was cancelled or doesn't go there
        var seen = last.ChangeAt is not null || firstLine.Any(t => t.Id == last.TrainId);
        var laterOneSeen = home is not null && home.Any(t => IsLaterOn(t, firstLine));
        if (!seen && laterOneSeen)
            return false;

        if (last.OnBoard)
            return true;

        if (home is null || last.BoardAt > at + Leeway)
            return false;

        return home.All(t => t.Id != last.TrainId);
    }

    private static bool IsOnSecond(Check last, List<Train> secondLine, DateTime at)
    {
        if (last.SecondTrainId is null || last.SecondBoardAt > at + Leeway)
            return false;

        return secondLine.All(t => t.Id != last.SecondTrainId);
    }

    // the live time, or the last one it had if the train has just got there
    private static DateTime? AtChange(Check now, Check? last, List<Train> firstLine)
    {
        var mine = firstLine.FirstOrDefault(t => t.Id == now.TrainId && t.ExpectedUtc > now.BoardAt);
        if (mine is not null)
            return mine.ExpectedUtc;

        if (last is null || last.TrainId != now.TrainId)
            return null;

        if (last.ChangeAt <= now.At + Patience)
            return last.ChangeAt;

        return null;
    }

    private static Check FollowSecond(Check result, RawCheck raw, Check last, List<Train> work)
    {
        var journey = raw.Journey;

        var mine = work.FirstOrDefault(t => t.Id == last.SecondTrainId);
        if (mine is not null)
        {
            return Estimator.OnTrain(result, journey, last.TrainId!, last.BoardAt!.Value, mine.ExpectedUtc) with
            {
                OnBoard = true,
                ChangeAt = last.ChangeAt,
                SecondTrainId = last.SecondTrainId,
                SecondBoardAt = last.SecondBoardAt,
                Note = "On the second train"
            };
        }

        var due = last.ArriveAt?.AddMinutes(-journey.WalkToWorkMinutes) <= raw.At + Leeway;
        var justSeen = raw.At - last.At < TimeSpan.FromMinutes(5);

        if (due && justSeen && work.Count > 0)
            return result with { Outcome = Outcome.Arrived, Note = $"Train reached {journey.WorkStationName}" };

        return result with { Note = "Lost sight of my second train" };
    }

    private static List<Train>? Trains(RawAnswer answer, string line, string direction, DateTime at)
    {
        var trains = TflParser.Trains(answer, line, direction);
        return Estimator.Usable(trains, at);
    }
}
