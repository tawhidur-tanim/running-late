using System.Net.Mail;

namespace RunningLate;

// who to tell and what to say. {time} and {meetings} are filled in.
// an empty address means no emails
public record Email(string To, string Subject, string Delayed, string Changed, string Improved, string Missed)
{
    public void Validate()
    {
        if (To != "" && !IsAddress(To))
            throw new InvalidDataException("The email address in the settings is not valid.");

        foreach (var text in new[] { Subject, Delayed, Changed, Improved, Missed })
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > 200)
                throw new InvalidDataException("Each email text in the settings should be 1 to 200 characters.");
        }

        if (!Delayed.Contains("{time}") || !Changed.Contains("{time}") || !Improved.Contains("{time}"))
            throw new InvalidDataException("The delayed, changed and improved texts in the settings need {time}.");
    }

    public static bool IsAddress(string text) =>
        MailAddress.TryCreate(text, out var address) && address.Address == text;

    // the time makes it different from other emails, so the flow can find the right window
    public string SubjectFor(DateTime arriveAt, bool isTest)
    {
        var subject = $"{Subject}, in at {London.Clock(arriveAt)}";
        return isTest ? $"Test: {subject}" : subject;
    }

    public string Link(string subject, string message)
    {
        var to = Uri.EscapeDataString(To).Replace("%40", "@");
        return $"mailto:{to}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(message)}";
    }
}
