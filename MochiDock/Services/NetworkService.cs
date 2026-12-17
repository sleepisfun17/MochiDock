using System.Net.NetworkInformation;
using MochiDock.Core;

namespace MochiDock.Services;

public class NetworkService
{
    private const int TimeoutMs = 1200;

    /// <summary>Pings the hosts (the first, then the backups when it does not answer); null when none answers.</summary>
    public Task<PingAnswer?> CheckPingAsync(IReadOnlyList<string> hosts) => PingHosts.FirstAnswerAsync(hosts, PingOneAsync);

    private static async Task<long> PingOneAsync(string host)
    {
        try
        {
            // One Ping per call: the backups are pinged at the same time, and a Ping object handles one request at once.
            using var pinger = new Ping();
            var reply = await pinger.SendPingAsync(host, TimeoutMs).ConfigureAwait(false);
            if (reply.Status == IPStatus.Success) return reply.RoundtripTime;
        }
        catch { }
        return -1;
    }
}
