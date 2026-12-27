namespace RunningLate;

public class TflClient(HttpClient http)
{
    public static HttpClient CreateHttp() => new()
    {
        BaseAddress = new Uri("https://api.tfl.gov.uk/"),
        Timeout = TimeSpan.FromSeconds(20),
        MaxResponseContentBufferSize = 5_000_000
    };

    // asks all four questions at once. a question that fails is recorded, it does not stop the others
    public async Task<RawCheck> CheckAsync(DateTime at, Journey journey, CancellationToken stop)
    {
        var ready = journey.AtStationUtc(London.Day(at));
        var leaving = London.FromUtc(ready > at ? ready : at);

        var home = AskAsync($"StopPoint/{journey.HomeStation}/Arrivals", stop);
        var work = AskAsync($"StopPoint/{journey.WorkStation}/Arrivals", stop);
        var status = AskAsync($"Line/{journey.Line}/Status", stop);
        var others = AskAsync(
            $"Journey/JourneyResults/{journey.HomeStation}/to/{journey.WorkStation}" +
            $"?mode={journey.OtherModes}&timeIs=Departing&date={leaving:yyyyMMdd}&time={leaving:HHmm}", stop);

        return new RawCheck(at, journey, await home, await work, await status, await others).WithHash();
    }

    private async Task<RawAnswer> AskAsync(string address, CancellationToken stop)
    {
        try
        {
            using var response = await http.GetAsync(address, stop);
            if (!response.IsSuccessStatusCode)
                return new RawAnswer(null, $"TfL answered {(int)response.StatusCode}");
            return new RawAnswer(await response.Content.ReadAsStringAsync(stop), null);
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            return new RawAnswer(null, "TfL took too long");
        }
        catch (HttpRequestException)
        {
            return new RawAnswer(null, "could not reach TfL");
        }
    }
}
