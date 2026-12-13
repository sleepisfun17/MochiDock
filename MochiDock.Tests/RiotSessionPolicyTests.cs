using MochiDock.Core;

public class RiotSessionPolicyTests
{
    private static string File(params (string Name, string Value)[] cookies)
    {
        var lines = new List<string> { "psl:", "    authorization:", "        riot-client:", "riot-login:", "    persist:", "        session:", "            cookies:" };
        foreach (var (name, value) in cookies)
            lines.AddRange(new[] { "            -   domain: \"auth.riotgames.com\"", $"                name: \"{name}\"", $"                value: \"{value}\"" });
        lines.AddRange(new[] { "rso-authenticator:", "    tdid:", "        name: \"tdid\"", "        value: \"device\"" });
        return string.Join("\r\n", lines);
    }

    [Fact]
    public void SignedInNeedsTheSessionAndAccountCookies()
    {
        Assert.Equal("player-1", RiotSessionPolicy.Read(File(("tdid", "x"), ("ssid", "s"), ("sub", "player-1"))).Subject);
        Assert.False(RiotSessionPolicy.Read(File(("tdid", "x"))).IsSignedIn);
        Assert.False(RiotSessionPolicy.Read(File(("sub", "player-1"))).IsSignedIn);
        Assert.False(RiotSessionPolicy.Read(File(("ssid", ""), ("sub", "player-1"))).IsSignedIn);
        Assert.False(RiotSessionPolicy.Read("something: else").IsSignedIn);
        Assert.False(RiotSessionPolicy.Read(null).IsSignedIn);
    }

    private static string Tokens(string payload, string refresh)
    {
        var body = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(payload)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"psl:\r\n    authorization:\r\n        riot-client:\r\n            id_token: \"h.{body}.s\"\r\n            refresh_token: \"{refresh}\"\r\n"
            + File(("tdid", "device"));
    }

    [Fact]
    public void ReadsTheAccountFromTheCurrentClientsTokens()
    {
        Assert.Equal("player-2", RiotSessionPolicy.Read(Tokens("{\"sub\":\"player-2\"}", "r")).Subject);
        Assert.False(RiotSessionPolicy.Read(Tokens("{\"sub\":\"player-2\"}", "")).IsSignedIn);
        Assert.False(RiotSessionPolicy.Read(Tokens("{}", "r")).IsSignedIn);
        Assert.False(RiotSessionPolicy.Read("psl:\n    a:\n        id_token: \"h.%%%.s\"\n        refresh_token: \"r\"\n").IsSignedIn);
    }

    [Fact]
    public void SigningOutKeepsOnlyTheDevice()
    {
        var signedOut = RiotSessionPolicy.SignedOut(Tokens("{\"sub\":\"player-2\"}", "r"));
        Assert.StartsWith("rso-authenticator:", signedOut);
        Assert.Contains("\"device\"", signedOut);
        Assert.DoesNotContain("refresh_token", signedOut);
        Assert.False(RiotSessionPolicy.Read(signedOut).IsSignedIn);
    }

    [Fact]
    public void NeverOverwritesAnUnsavedSignIn()
    {
        var saved = new[] { "lol", "val" };
        Assert.Equal(RiotSwitchAction.LaunchOnly, RiotSessionPolicy.Decide(new("lol"), "lol", saved));
        Assert.Equal(RiotSwitchAction.Swap, RiotSessionPolicy.Decide(new("val"), "lol", saved));
        Assert.Equal(RiotSwitchAction.Swap, RiotSessionPolicy.Decide(new((string?)null), "lol", saved));
        Assert.Equal(RiotSwitchAction.RefuseUnsaved, RiotSessionPolicy.Decide(new("third"), "lol", saved));
    }

    [Fact]
    public void LaunchArgumentsNameTheProduct()
    {
        Assert.Contains("--launch-product=valorant", RiotSessionPolicy.LaunchArguments(RiotGame.Valorant));
        Assert.Contains("--launch-product=league_of_legends", RiotSessionPolicy.LaunchArguments(RiotGame.LeagueOfLegends));
    }
}
