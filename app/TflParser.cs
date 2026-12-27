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
            // some predictions have no train number or direction, and those can't be followed
            var id = Text(item, "vehicleId");
            if (string.IsNullOrEmpty(id) || id.Length > 50)
                continue;

            if (Text(item, "lineId") != line || Text(item, "direction") != direction)
                continue;

            trains.Add(new Train(id, Utc(item, "expectedArrival"), Utc(item, "timestamp")));
        }

        return trains;
    });

    public static LineStatus? Status(RawAnswer answer) => Read(answer, root =>
    {
        // a line can have several statuses at once. lower numbers are worse, 10 is good
        return root[0].GetProperty("lineStatuses").EnumerateArray()
            .Select(s => new LineStatus(
                s.GetProperty("statusSeverity").GetInt32(),
                Text(s, "statusSeverityDescription") ?? ""))
            .MinBy(s => s.Severity);
    });

    public static List<OtherRoute>? OtherRoutes(RawAnswer answer) => Read(answer, root =>
    {
        var routes = new List<OtherRoute>();
        foreach (var item in root.GetProperty("journeys").EnumerateArray())
        {
            // journey planner sends london time with no time zone
            var text = item.GetProperty("arrivalDateTime").GetString()!;
            var arrive = DateTime.ParseExact(text, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);

            var legs = item.GetProperty("legs").EnumerateArray()
                .Select(leg => Text(leg.GetProperty("instruction"), "summary") ?? "unnamed step");

            routes.Add(new OtherRoute(string.Join(", then ", legs), London.ToUtc(arrive)));
        }

        return routes;
    });

    private static T? Read<T>(RawAnswer answer, Func<JsonElement, T?> read) where T : class
    {
        if (answer.Body is null)
            return null;

        try
        {
            using var json = JsonDocument.Parse(answer.Body);
            return read(json.RootElement);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException
            or FormatException or ArgumentException or IndexOutOfRangeException)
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
