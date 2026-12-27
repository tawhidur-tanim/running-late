using System.Text.Json;

namespace RunningLate;

// what one command tells the Power Automate flow
public record State(bool Finished, string Label, string Text)
{
    public static readonly string SavedTo = Path.Combine("work", "state.json");

    // seconds until the flow should check again
    public int Pause { get; init; }

    public int Decision { get; init; }
    public string Advice { get; init; } = "";

    // true when there is an email to send now
    public bool Send { get; init; }
    public string Subject { get; init; } = "";
    public string Link { get; init; } = "";

    // so the flow can't read an old answer if this check fails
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
