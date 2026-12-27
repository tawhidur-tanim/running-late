using System.Globalization;
using System.Text.Json;

namespace RunningLate;

public record Train(string Id, DateTime ExpectedUtc, DateTime SentUtc);
public record LineStatus(int Severity, string Text);
public record OtherRoute(string Name, DateTime ArriveAtUtc);

// each method gives null when the answer is missing or not what TfL normally sends
public static class TflParser
{
    public static List<Train>? Trains(RawAnswer answer, string line, string direction) => Read(answer, root =>
    {
        var trains = new List<Train>();
        foreach (var item in root.EnumerateArray())
        {
            // 000 is a train TfL can't identify, so it can't be followed
            var id = Text(item, "vehicleId");
            if (string.IsNullOrEmpty(id) || id == "000" || id.Length > 50)
                continue;

            if (Text(item, "lineId") != line || GoesOtherWay(item, direction))
                continue;

            trains.Add(new Train(id, Utc(item, "expectedArrival"), Utc(item, "timestamp")));
        }

        // the last stop can list a train once for each platform, so keep the later time
        return trains
            .GroupBy(t => t.Id)
            .Select(g => g.MaxBy(t => t.ExpectedUtc)!)
            .ToList();
    });

    public static LineStatus? Status(RawAnswer answer) => Read(answer, root =>
    {
        // there can be two lines, and several statuses for each. lower numbers are worse, 10 is good
        return root.EnumerateArray()
            .SelectMany(line => line.GetProperty("lineStatuses").EnumerateArray())
            .Select(s => new LineStatus(s.GetProperty("statusSeverity").GetInt32(), Text(s, "statusSeverityDescription") ?? ""))
            .MinBy(s => s.Severity);
    });

    // leaves out the usual route, because the live boards know more about that one
    public static List<OtherRoute>? OtherRoutes(RawAnswer answer, Journey journey) => Read(answer, root =>
    {
        var routes = new List<OtherRoute>();
        foreach (var item in root.GetProperty("journeys").EnumerateArray())
        {
            if (IsUsual(item, journey))
                continue;

            // journey planner sends london time with no time zone
            var text = item.GetProperty("arrivalDateTime").GetString()!;
            var arrive = DateTime.ParseExact(text, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);

            var legs = item.GetProperty("legs").EnumerateArray()
                .Select(leg => Text(leg.GetProperty("instruction"), "summary") ?? "unnamed step");
            routes.Add(new OtherRoute(string.Join(", then ", legs), London.ToUtc(arrive)));
        }

        return routes;
    });

    // the platform is the better clue: TfL calls some eastbound District trains inbound.
    // a train with neither is kept, and only counts if it turns up at the next station too
    private static bool GoesOtherWay(JsonElement item, string direction)
    {
        var platform = Text(item, "platformName") ?? "";
        var way = platform.Split(' ')[0].ToLowerInvariant();

        if (direction is "northbound" or "southbound" or "eastbound" or "westbound")
            return way.EndsWith("bound") && way != direction;

        var heading = Text(item, "direction");
        return heading is not null && heading != direction;
    }

    private static bool IsUsual(JsonElement item, Journey journey)
    {
        var usual = new List<string> { journey.Line };
        if (journey.Change is not null)
            usual.Add(journey.Change.Line);

        var rides = item.GetProperty("legs").EnumerateArray()
            .Select(Lines)
            .Where(lines => lines.Count > 0)
            .ToList();

        if (rides.Count != usual.Count)
            return false;

        for (var i = 0; i < rides.Count; i++)
        {
            if (!rides[i].Contains(usual[i]))
                return false;
        }

        return true;
    }

    // empty for a walk
    private static List<string> Lines(JsonElement leg)
    {
        var lines = new List<string>();
        if (!leg.TryGetProperty("routeOptions", out var options))
            return lines;

        foreach (var option in options.EnumerateArray())
        {
            if (!option.TryGetProperty("lineIdentifier", out var line))
                continue;

            var id = Text(line, "id");
            if (id is not null)
                lines.Add(id);
        }

        return lines;
    }

    private static T? Read<T>(RawAnswer answer, Func<JsonElement, T?> read) where T : class
    {
        if (answer.Body is null)
            return null;

        try
        {
            using var json = JsonDocument.Parse(answer.Body);
            return read(json.RootElement);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? Text(JsonElement item, string name)
    {
        if (item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
            return value.GetString();

        return null;
    }

    private static DateTime Utc(JsonElement item, string name) =>
        item.GetProperty(name).GetDateTimeOffset().UtcDateTime;
}
