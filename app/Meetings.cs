using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;

namespace RunningLate;

// reads a published calendar link. the link is private, so errors never include it
public class Meetings(HttpClient http, string link)
{
    public static HttpClient CreateHttp() => new()
    {
        Timeout = TimeSpan.FromSeconds(10),
        MaxResponseContentBufferSize = 5_000_000
    };

    // null when the calendar could not be read
    public async Task<List<string>?> MissedAsync(DateTime needed, DateTime arrive)
    {
        try
        {
            var ics = await http.GetStringAsync(link);
            // a strange repeating event can take forever, and the train checks can't wait for it
            return await Task.Run(() => Find(ics, needed, arrive)).WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception)
        {
            return null;
        }
    }

    // meetings going on between when I should be in and when I get in
    public static List<string> Find(string ics, DateTime needed, DateTime arrive)
    {
        if (arrive <= needed)
            return [];

        var from = new CalDateTime(needed.AddDays(-1), "UTC");
        var upcoming = Calendar.Load(ics)!
            .GetOccurrences<CalendarEvent>(from)
            .TakeWhile(o => o.Period.StartTime.AsUtc < arrive);

        var missed = new List<string>();
        foreach (var item in upcoming)
        {
            var meeting = (CalendarEvent)item.Source;
            var end = item.Period.EffectiveEndTime?.AsUtc;

            if (!Counts(meeting) || end is null || end <= needed)
                continue;

            var text = $"{Name(meeting)} at {London.Clock(item.Period.StartTime.AsUtc)}";
            if (!missed.Contains(text))
                missed.Add(text);
        }

        return missed.Take(3).ToList();
    }

    private static bool Counts(CalendarEvent meeting) =>
        !meeting.IsAllDay && meeting.Status != "CANCELLED" && meeting.Transparency != "TRANSPARENT";

    private static string Name(CalendarEvent meeting)
    {
        var kind = meeting.Class;
        var isPublic = string.IsNullOrEmpty(kind) || kind.Equals("PUBLIC", StringComparison.OrdinalIgnoreCase);
        if (!isPublic)
            return "a private meeting";

        var name = (meeting.Summary ?? "").ReplaceLineEndings(" ").Trim();
        if (name == "")
            return "a meeting";

        return name.Length > 60 ? name[..60] : name;
    }
}
