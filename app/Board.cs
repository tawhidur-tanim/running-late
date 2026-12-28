using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace RunningLate;

// a page on this PC that shows the run, read from SQL Server each time it asks.
// with no day it shows today, even if it was left open overnight
public class Board(Database database, Journey journey, DateOnly? day, string label)
{
    public const string Address = "http://localhost:5077";

    public WebApplication Build()
    {
        var builder = WebApplication.CreateBuilder();

        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();

        var app = builder.Build();
        app.Urls.Add(Address);

        // other websites must not be able to read this through my browser
        app.Use(async (context, next) =>
        {
            if (context.Request.Host.Value != "localhost:5077")
            {
                context.Response.StatusCode = 400;
                return;
            }

            await next();
        });

        var page = Path.Combine(AppContext.BaseDirectory, "board.html");
        app.MapGet("/", () => Results.File(page, "text/html; charset=utf-8"));
        app.MapGet("/state", async () => Results.Json(await StateAsync()));

        return app;
    }

    public async Task<BoardState> StateAsync()
    {
        var needed = journey.NeededAtWork.ToString("HH:mm");
        var state = new BoardState(label, journey.HomeStationName, journey.WorkStationName, needed);

        var date = day ?? London.Day(DateTime.UtcNow);
        var runId = await database.FindRunAsync(label, journey, date);
        if (runId is null)
            return state;

        var recent = await database.RecentChecksAsync(runId.Value, DelayRules.InARow);
        if (recent.Count == 0)
            return state;

        var check = recent[0];
        var other = check.OtherRoutes.MinBy(r => r.ArriveAtUtc);
        var first = await database.FirstArrivalAsync(runId.Value);
        var last = await database.LastDecisionAsync(runId.Value);

        return state with
        {
            Checked = London.Clock(check.At),
            Train = Clock(check.BoardAt),
            Unknown = check.Outcome == Outcome.Unknown,
            Note = check.Note,
            Line = check.LineStatus,
            First = Clock(first),
            Now = Clock(check.ArriveAt),
            LateMinutes = check.LateMinutes,
            LateChecks = DelayRules.LateInARow(journey, recent),
            OtherRoute = other?.Name,
            OtherArrives = Clock(other?.ArriveAtUtc),
            Decision = last?.Advice,
            HasMessage = last?.Message is not null,
            Email = last?.Email
        };
    }

    private static string? Clock(DateTime? time) => time is null ? null : London.Clock(time.Value);
}

public record BoardState(string Label, string From, string To, string Needed)
{
    public string? Checked { get; init; }
    public string? Train { get; init; }
    public bool Unknown { get; init; }
    public string? Note { get; init; }
    public string? Line { get; init; }
    public string? First { get; init; }
    public string? Now { get; init; }
    public int? LateMinutes { get; init; }
    public int LateChecks { get; init; }
    public string? OtherRoute { get; init; }
    public string? OtherArrives { get; init; }
    public string? Decision { get; init; }
    public bool HasMessage { get; init; }
    public string? Email { get; init; }
}
