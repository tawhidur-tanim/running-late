using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace RunningLate;

// where I change to a second train, and how long I need for it
public record Change(string Station, string StationName, string Line, string Direction, int Minutes);

public record Journey(
    string HomeStation,
    string HomeStationName,
    string WorkStation,
    string WorkStationName,
    string Line,
    string Direction,
    string OtherModes,
    TimeOnly LeaveHome,
    int WalkToStationMinutes,
    int WalkToWorkMinutes,
    TimeOnly NeededAtWork,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Change? Change = null)
{
    // tells two journeys on the same day apart
    [JsonIgnore]
    public string Key
    {
        get
        {
            var key = $"{HomeStation} to {WorkStation}, leave {LeaveHome:HH\\:mm}, " +
                $"walk {WalkToStationMinutes} and {WalkToWorkMinutes}, for {NeededAtWork:HH\\:mm}";

            if (Change is not null)
                key += $", change at {Change.Station} in {Change.Minutes}";

            return key;
        }
    }

    public DateTime LeaveHomeUtc(DateOnly day) => London.ToUtc(day.ToDateTime(LeaveHome));
    public DateTime AtStationUtc(DateOnly day) => LeaveHomeUtc(day).AddMinutes(WalkToStationMinutes);
    public DateTime NeededAtWorkUtc(DateOnly day) => London.ToUtc(day.ToDateTime(NeededAtWork));

    public void Validate()
    {
        // these go into web addresses, so only allow what TfL ids really use
        var ids = new List<string> { HomeStation, WorkStation, Line, Direction };
        if (Change is not null)
            ids.AddRange([Change.Station, Change.Line, Change.Direction]);

        foreach (var id in ids)
        {
            if (id is null || !Regex.IsMatch(id, @"\A[A-Za-z0-9-]{1,30}\z"))
                throw new InvalidDataException($"'{id}' is not a valid station, line or direction in the settings.");
        }

        if (OtherModes is null || !Regex.IsMatch(OtherModes, @"\A[a-z,-]{1,200}\z"))
            throw new InvalidDataException("otherModes should look like 'tube,dlr,bus'.");

        if (string.IsNullOrWhiteSpace(HomeStationName) || string.IsNullOrWhiteSpace(WorkStationName))
            throw new InvalidDataException("Both stations need a name in the settings.");

        if (WalkToStationMinutes is < 0 or > 120 || WalkToWorkMinutes is < 0 or > 120)
            throw new InvalidDataException("Walking times should be 0 to 120 minutes.");

        if (Change is not null && (string.IsNullOrWhiteSpace(Change.StationName) || Change.Minutes is < 0 or > 60))
            throw new InvalidDataException("The change needs a station name and 0 to 60 minutes.");

        if (NeededAtWork <= LeaveHome)
            throw new InvalidDataException("neededAtWork should be after leaveHome.");
    }
}

// calendar is a private link, or empty
public record Settings(Journey Journey, Email Email, string Calendar, string Database)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectRequiredConstructorParameters = true
    };

    public static Settings Load(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"{path} not found. Copy settings.example.json to settings.json and put your journey in it.");

        var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json);
        if (settings?.Journey is null || settings.Email is null || string.IsNullOrWhiteSpace(settings.Database))
            throw new InvalidDataException($"{path} needs a journey, an email and a database.");

        settings.Journey.Validate();
        settings.Email.Validate();
        if (!string.IsNullOrEmpty(settings.Calendar) && !settings.Calendar.StartsWith("https://"))
            throw new InvalidDataException("The calendar link should start with https://.");

        return settings;
    }
}
