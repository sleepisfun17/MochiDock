using System.Net;
using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.Tests;

[CollectionDefinition("Holidays", DisableParallelization = true)]
public sealed class HolidaysCollection;

/// <summary>The shipped list against the official ones, the file checks, and the updater. Swaps the shared list, so it runs alone.</summary>
[Collection("Holidays")]
public sealed class HolidayDataTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "MochiDock-holidays-" + Guid.NewGuid().ToString("N"));
    private string SavedPath => Path.Combine(_dir, "holidays.json");
    private static readonly string Shipped = ReadShipped();

    private static string ReadShipped()
    {
        using var reader = new StreamReader(typeof(HolidayData).Assembly.GetManifestResourceStream("MochiDock.Core.holidays.json")!);
        return reader.ReadToEnd().Replace("\r\n", "\n");
    }

    public void Dispose()
    {
        HolidayEngine.Reset();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static string[] Days(string country, int year, bool joint) => HolidayData.BuiltIn.Holidays
        .Where(h => h.Country == country && h.IsJointLeave == joint && h.Date.StartsWith(year.ToString())).Select(h => h.Date[5..]).ToArray();

    // The joint decrees (SKB 3 Menteri) for 2026 and 2027, as published by setneg.go.id.
    [Fact]
    public void IndonesianDatesMatchTheDecrees()
    {
        Assert.Equal("01-01 01-16 02-17 03-19 03-21 03-22 04-03 04-05 05-01 05-14 05-27 05-31 06-01 06-16 08-17 08-25 12-25".Split(' '), Days("id", 2026, false));
        Assert.Equal("02-16 03-18 03-20 03-23 03-24 05-15 05-28 12-24".Split(' '), Days("id", 2026, true));
        Assert.Equal("01-01 01-05 02-06 03-08 03-10 03-11 03-26 03-28 05-01 05-06 05-17 05-20 06-01 06-06 08-15 08-17 12-25 12-26".Split(' '), Days("id", 2027, false));
        Assert.Equal("02-05 03-09 03-12 03-15 03-25 05-18 05-19 12-24".Split(' '), Days("id", 2027, true));
    }

    // The Cabinet Office's syukujitsu.csv.
    [Fact]
    public void JapaneseDatesMatchTheCabinetOffice()
    {
        Assert.Equal("01-01 01-12 02-11 02-23 03-20 04-29 05-03 05-04 05-05 05-06 07-20 08-11 09-21 09-22 09-23 10-12 11-03 11-23".Split(' '), Days("jp", 2026, false));
        Assert.Equal("01-01 01-11 02-11 02-23 03-21 03-22 04-29 05-03 05-04 05-05 07-19 08-11 09-20 09-23 10-11 11-03 11-23".Split(' '), Days("jp", 2027, false));
    }

    [Fact]
    public void JointLeaveIsADayOffOnlyWhenChosen()
    {
        var leave = new DateTime(2026, 12, 24);   // a Thursday
        Assert.True(Assert.Single(HolidayEngine.GetHolidays(leave, false, true)).IsJointLeave);
        Assert.False(HolidayEngine.IsHoliday(leave, false, true));
        Assert.True(HolidayEngine.IsHoliday(leave, false, true, countJointLeave: true));
        Assert.False(FastingPolicy.IsDayOff(leave, false, true));
        Assert.True(FastingPolicy.IsDayOff(leave, false, true, countJointLeave: true));
        Assert.Equal(new DateTime(2026, 12, 25), HolidayEngine.Next(leave, false, true)!.Value.Date);
        Assert.Equal(leave, HolidayEngine.Next(leave, false, true, countJointLeave: true)!.Value.Date);
    }

    [Fact]
    public void AYearPastTheListSaysSo()
    {
        // Relative to the list, which grows by a year at a time (Japan's by itself).
        var list = HolidayData.BuiltIn;
        int past = Math.Max(list.JapanThrough, list.IndonesiaThrough) + 1;
        Assert.Equal("", HolidayEngine.MissingText(2027, true, true));
        Assert.Equal($"Indonesia {list.IndonesiaThrough + 1} holidays are not announced yet", HolidayEngine.MissingText(list.IndonesiaThrough + 1, false, true));
        Assert.Equal($"Japan and Indonesia {past} holidays are not announced yet", HolidayEngine.MissingText(past, true, true));
        Assert.Equal("", HolidayEngine.MissingText(past, false, false));
    }

    [Theory]
    [InlineData("\"schema\": 1", "\"schema\": 2")]
    [InlineData("\"2026-08-17\"", "\"2026-02-30\"")]
    [InlineData("\"2026-08-17\"", "\"2026-01-01\"")]                    // out of order
    [InlineData("\"kind\": \"joint\"", "\"kind\": \"maybe\"")]
    [InlineData("\"en\": \"Independence Day\"", "\"en\": \"\"")]
    [InlineData("\"countries\"", "\"nothing\"")]
    [InlineData("\"schema\": 1", "\"schema\": \"1\"")]
    [InlineData("{", "")]
    public void ABrokenFileIsRejected(string from, string to)
    {
        Assert.Contains(from, Shipped);
        Assert.False(HolidayData.TryParse(Shipped.Replace(from, to), out var data, out var error));
        Assert.Null(data);
        Assert.NotEmpty(error);
    }

    [Fact]
    public void AYearWithoutDatesIsRejected()
    {
        int last = HolidayData.BuiltIn.IndonesiaThrough;
        Assert.False(HolidayData.TryParse(Shipped.Replace($"\"through\": {last}", $"\"through\": {last + 5}"), out _, out var error));
        Assert.Contains("not complete", error);
    }

    [Theory] [InlineData(null)] [InlineData("")] [InlineData("[]")] [InlineData("null")] [InlineData("<html>")]
    public void SomethingElseIsRejected(string? text) => Assert.False(HolidayData.TryParse(text, out _, out _));

    private static string Newer(string? updated = null) =>
        Shipped.Replace("\"updated\": \"" + HolidayData.BuiltIn.Updated.ToString("yyyy-MM-dd") + "\"", $"\"updated\": \"{updated ?? HolidayData.BuiltIn.Updated.AddDays(30).ToString("yyyy-MM-dd")}\"").Replace("\"2027-03-08\", \"local\": \"Hari Suci Nyepi\"", "\"2027-03-07\", \"local\": \"Hari Suci Nyepi\"");

    private sealed class Server(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests++;
            Assert.Equal(HolidayUpdateService.Url, request.RequestUri!.ToString());
            return Task.FromResult(answer());
        }
    }

    private static HttpResponseMessage Ok(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text) };

    [Fact]
    public async Task ANewerListIsUsedAndKeptForTheNextStart()
    {
        var now = new DateTimeOffset(2027, 1, 20, 9, 0, 0, TimeSpan.Zero);
        using var service = new HolidayUpdateService(new HttpClient(new Server(() => Ok(Newer()))), SavedPath, () => now);
        service.LoadSaved();
        Assert.True(service.IsDue);
        await service.CheckAsync();
        Assert.True(HolidayEngine.IsHoliday(new DateTime(2027, 3, 7), false, true));
        Assert.False(service.IsDue);

        HolidayEngine.Reset();
        using var next = new HolidayUpdateService(new HttpClient(new Server(() => throw new HttpRequestException("offline"))), SavedPath, () => now.AddDays(7));
        next.LoadSaved();
        Assert.True(HolidayEngine.IsHoliday(new DateTime(2027, 3, 7), false, true));
        Assert.True(next.IsDue);
        await next.CheckAsync();   // offline: the kept list stays and the check stays due
        Assert.True(HolidayEngine.IsHoliday(new DateTime(2027, 3, 7), false, true));
        Assert.True(next.IsDue);
        Assert.Contains("Could not check", next.StatusText);
    }

    [Fact]
    public async Task AnInvalidOrOlderFileChangesNothing()
    {
        string answer = "<html>";
        using var service = new HolidayUpdateService(new HttpClient(new Server(() => Ok(answer))), SavedPath);
        await service.CheckAsync();
        Assert.Same(HolidayData.BuiltIn, HolidayEngine.Data);
        Assert.True(service.IsDue);
        Assert.Contains("last good one", service.StatusText);

        answer = Newer("2026-01-01");
        await service.CheckAsync();
        Assert.Same(HolidayData.BuiltIn, HolidayEngine.Data);
        Assert.False(service.IsDue);   // the server answered properly, there is just nothing newer
    }

    [Fact]
    public async Task ChecksDoNotOverlap()
    {
        var gate = new TaskCompletionSource<HttpResponseMessage>();
        var slow = new Slow(gate.Task);
        using var service = new HolidayUpdateService(new HttpClient(slow), SavedPath);
        var first = service.CheckAsync();
        await service.CheckAsync();
        gate.SetResult(Ok(Newer()));
        await first;
        Assert.Equal(1, slow.Requests);
        Assert.False(service.IsChecking);
    }

    private sealed class Slow(Task<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) { Requests++; return answer; }
    }
}
