using System.Net;
using System.Net.Http;
using MochiDock.Services;

public class WeatherPlaceCacheTests
{
    sealed class Handler : HttpMessageHandler
    {
        public int Lookups;
        public bool Down;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Lookups++;
            return Task.FromResult(new HttpResponseMessage(Down ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK)
            { Content = new StringContent("""[{"lat":"35.66","lon":"139.70","display_name":"Shibuya, Tokyo, Japan"}]""") });
        }
    }

    [Fact]
    public async Task APlaceIsLookedUpOnceButAFailureIsNotRemembered()
    {
        var handler = new Handler { Down = true };
        var service = new WeatherService(new HttpClient(handler));
        Assert.False((await service.ResolveLocationAsync("Shibuya")).Success);

        handler.Down = false;
        handler.Lookups = 0;
        Assert.True((await service.ResolveLocationAsync("Shibuya")).Success);
        Assert.Equal(35.66, (await service.ResolveLocationAsync(" shibuya ")).Latitude);
        Assert.Equal(1, handler.Lookups);
    }
}
