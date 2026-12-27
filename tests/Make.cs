using System.Text.Json;

namespace RunningLate.Tests;

// made-up TfL answers in the same shape as the real ones
public static class Make
{
    public static readonly DateOnly Day = new(2027, 1, 12);

    public static readonly Journey Journey = new("910GWOLWXR", "Woolwich", "910GLIVSTLL", "Liverpool Street", "elizabeth", "outbound",
        "tube,dlr", new TimeOnly(8, 15), 8, 7, new TimeOnly(9, 0));

    public static readonly Email Email = new("boss@example.com", "Running late", "Delayed, in at {time}.", "Changed to {time}.",
        "Improved to {time}.", "I will miss {meetings}.");

    public static readonly Settings Settings = new(Journey, Email, "", "");

    // a station nobody else uses, so each test gets its own live run
    public static Journey NewJourney()
    {
        var station = "T" + Guid.NewGuid().ToString("N")[..12];
        return Journey with { HomeStation = station };
    }

    public static DateTime At(string time) => London.ToUtc(Day.ToDateTime(TimeOnly.Parse(time)));

    // (train, time at Woolwich or null if it has gone, time at Liverpool Street or null)
    public static RawCheck Check(string at, params (string Id, string? Home, string? Work)[] trains) => new RawCheck(
        At(at), Journey,
        Arrivals(at, trains.Select(t => (t.Id, t.Home))),
        Arrivals(at, trains.Select(t => (t.Id, t.Work))),
        Status(10, "Good Service"),
        Routes()).WithHash();

    public static RawAnswer Arrivals(string sent, IEnumerable<(string Id, string? Time)> trains) => Body(trains
        .Where(t => t.Time is not null)
        .Select(t => new
        {
            vehicleId = t.Id,
            lineId = "elizabeth",
            direction = "outbound",
            expectedArrival = At(t.Time!).ToString("yyyy-MM-ddTHH:mm:ssZ"),
            timestamp = At(sent).ToString("yyyy-MM-ddTHH:mm:ssZ")
        }));

    public static RawAnswer Status(int severity, string text) =>
        Body(new[] { new { lineStatuses = new[] { new { statusSeverity = severity, statusSeverityDescription = text } } } });

    public static RawAnswer Routes(params (string Name, string Arrive)[] routes) => Body(new
    {
        journeys = routes.Select(r => new
        {
            arrivalDateTime = $"{Day:yyyy-MM-dd}T{r.Arrive}:00",
            legs = new[] { new { instruction = new { summary = r.Name } } }
        })
    });

    public static RawAnswer Body(object value) => new(JsonSerializer.Serialize(value), null);
}
