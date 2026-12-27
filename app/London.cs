namespace RunningLate;

// everything is kept in utc and only turned into london time to show it or to ask TfL
public static class London
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

    public static DateTime ToUtc(DateTime london) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(london, DateTimeKind.Unspecified), Zone);

    public static DateTime FromUtc(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(utc, Zone);

    public static DateOnly Day(DateTime utc) => DateOnly.FromDateTime(FromUtc(utc));

    public static string Clock(DateTime utc) => FromUtc(utc).ToString("HH:mm");
}
