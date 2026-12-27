using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RunningLate;

// what TfL sent back for one question, or why there was no answer
public record RawAnswer(string? Body, string? Error);

// everything one check saw, saved to a file so the morning can be replayed
public record RawCheck(
    DateTime At,
    Journey Journey,
    RawAnswer Home,
    RawAnswer Work,
    RawAnswer Status,
    RawAnswer OtherRoutes,
    string Hash = "",
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RawAnswer? Change = null)
{
    public RawCheck WithHash() => this with { Hash = MakeHash() };

    // false when someone has changed the file since it was saved
    [JsonIgnore]
    public bool IsUntouched => Hash == MakeHash();

    private string MakeHash()
    {
        var text = JsonSerializer.Serialize(this with { Hash = "" }, Settings.Json);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    public void Save(string folder)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{At:HHmmss}.json");
        // written to one side first, so a crash can't leave half a file
        File.WriteAllText(path + ".part", JsonSerializer.Serialize(this, Settings.Json));
        File.Move(path + ".part", path, overwrite: true);
    }

    // a replay is one journey on one day
    public static List<RawCheck> LoadReplay(string folder)
    {
        var checks = LoadFolder(folder);
        if (checks.Count == 0)
            throw new InvalidDataException($"No saved checks in {folder}.");

        var first = checks[0];
        if (checks.Any(c => c.Journey != first.Journey || London.Day(c.At) != London.Day(first.At)))
            throw new InvalidDataException("A replay needs one journey on one day.");

        return checks;
    }

    public static string LabelFor(List<RawCheck> checks) =>
        checks.All(c => c.IsUntouched) ? "REPLAY" : "EDITED FOR TESTING";

    public static List<RawCheck> LoadFolder(string folder)
    {
        var checks = new List<RawCheck>();
        foreach (var path in Directory.GetFiles(folder, "*.json"))
        {
            RawCheck? check;
            try
            {
                check = JsonSerializer.Deserialize<RawCheck>(File.ReadAllText(path), Settings.Json);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException($"{path} can't be read: {ex.Message}");
            }

            if (check is null || check.Journey is null || check.Home is null || check.Work is null
                || check.Status is null || check.OtherRoutes is null
                || (check.Journey.Change is not null && check.Change is null))
                throw new InvalidDataException($"{path} is not a saved check.");
            check.Journey.Validate();
            checks.Add(check with { At = check.At.ToUniversalTime() });
        }

        return checks.OrderBy(c => c.At).ToList();
    }
}
