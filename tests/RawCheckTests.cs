using System.Net;
using Xunit;

namespace RunningLate.Tests;

public class RawCheckTests
{
    [Fact]
    public void A_saved_check_loads_back_and_an_edit_changes_the_label()
    {
        var folder = Directory.CreateTempSubdirectory("running-late-test").FullName;
        try
        {
            Make.Check("08:01", ("a", "08:23", "08:38")).Save(folder);
            Make.Check("08:00", ("a", "08:23", "08:38")).Save(folder);
            var checks = RawCheck.LoadFolder(folder);
            Assert.Equal(Make.At("08:00"), checks[0].At);
            Assert.Equal("REPLAY", RawCheck.LabelFor(checks));

            var file = Directory.GetFiles(folder)[0];
            File.WriteAllText(file, File.ReadAllText(file).Replace("08:38", "09:38"));
            Assert.Equal("EDITED FOR TESTING", RawCheck.LabelFor(RawCheck.LoadFolder(folder)));
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public async Task One_failed_question_does_not_lose_the_others()
    {
        using var http = new HttpClient(new FakeTfl()) { BaseAddress = new Uri("https://example.test/"), Timeout = TimeSpan.FromMilliseconds(200) };
        var raw = await new TflClient(http).CheckAsync(Make.At("08:00"), Make.Journey, CancellationToken.None);
        Assert.Equal("[]", raw.Home.Body);
        Assert.Equal("TfL took too long", raw.Work.Error);
        Assert.Equal("TfL answered 500", raw.Status.Error);
        Assert.Equal("could not reach TfL", raw.OtherRoutes.Error);
    }

    [Fact]
    public void Settings_reject_a_station_that_could_change_the_web_address()
    {
        Assert.Throws<InvalidDataException>(() => (Make.Journey with { HomeStation = "../x?y" }).Validate());
    }

    [Fact]
    public void Settings_need_every_value()
    {
        var path = Path.GetTempFileName();
        try
        {
            var example = File.ReadAllText("settings.example.json");
            File.WriteAllText(path, example);
            Assert.Equal("Woolwich", Settings.Load(path).Journey.HomeStationName);
            File.WriteAllText(path, example.Replace("leaveHome", "leavHome"));
            Assert.Throws<System.Text.Json.JsonException>(() => Settings.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private class FakeTfl : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.Contains(Make.Journey.HomeStation + "/Arrivals"))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]") };

            if (path.Contains("/Arrivals"))
                await Task.Delay(Timeout.Infinite, stop);

            if (path.Contains("/Status"))
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);

            throw new HttpRequestException("no network");
        }
    }
}
