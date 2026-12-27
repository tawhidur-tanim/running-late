using System.Text.Json;

namespace RunningLate;

// what one check found, for whatever started it
public record State(bool Finished, string Label, string Text)
{
    public static readonly string SavedTo = Path.Combine("work", "state.json");

    // seconds until the next check
    public int Pause { get; init; }

    // what it decided, and the message for work, if there is one
    public string Advice { get; init; } = "";
    public string Message { get; init; } = "";

    // so an old answer can't be read if this check fails
    public static void DeleteOld()
    {
        Directory.CreateDirectory("work");
        File.Delete(SavedTo);
    }

    public void Save()
    {
        var json = JsonSerializer.Serialize(this, Settings.Json);
        File.WriteAllText(SavedTo, json);
    }
}
