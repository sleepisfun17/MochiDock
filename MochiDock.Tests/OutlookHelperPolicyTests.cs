using MochiDock.Core;

namespace MochiDock.Tests;

public class OutlookHelperPolicyTests
{
    static readonly string App = Path.Combine("C:\\", "MochiDock");
    static readonly string Sub = Path.Combine(App, OutlookHelperLocator.SubFolder);

    static HashSet<string> Files(string directory, params string[] extensions) =>
        extensions.Select(e => Path.Combine(directory, "MochiDock.OutlookHelper" + e)).ToHashSet(StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Find_CompleteCopyInAppFolder_IsUsed()
    {
        var files = Files(App, ".exe", ".dll", ".runtimeconfig.json");

        Assert.Equal(Path.Combine(App, OutlookHelperLocator.ExeName), OutlookHelperLocator.Find(App, files.Contains));
    }

    [Fact]
    public void Find_ApphostWithoutDllInAppFolder_IsSkippedForTheCompleteSubfolderCopy()
    {
        var files = Files(App, ".exe", ".deps.json", ".runtimeconfig.json");
        files.UnionWith(Files(Sub, ".exe", ".dll", ".runtimeconfig.json"));

        Assert.Equal(Path.Combine(Sub, OutlookHelperLocator.ExeName), OutlookHelperLocator.Find(App, files.Contains));
    }

    [Theory]
    [InlineData(".exe", ".runtimeconfig.json")]
    [InlineData(".dll", ".runtimeconfig.json")]
    [InlineData(".exe", ".dll")]
    public void Find_IncompleteCopy_ReturnsNull(string first, string second)
    {
        var files = Files(App, first, second);

        Assert.Null(OutlookHelperLocator.Find(App, files.Contains));
    }

    [Fact]
    public void RecordExit_RepeatedFailures_BacksOffExponentiallyThenGivesUp()
    {
        var policy = new HelperRestartPolicy();

        var delays = Enumerable.Range(0, HelperRestartPolicy.MaxFailures).Select(_ => policy.RecordExit(null)?.TotalSeconds).ToArray();

        Assert.Equal(new double?[] { 5, 10, 20, 40, null }, delays);
        Assert.True(policy.IsOpen);
        Assert.Null(policy.RecordExit(null));
        Assert.Equal(HelperRestartPolicy.MaxFailures, policy.Failures);
    }

    [Fact]
    public void RecordExit_EarlyExitAfterHello_CountsAsFailure()
    {
        var policy = new HelperRestartPolicy();

        policy.RecordExit(HelperRestartPolicy.HealthyRun - TimeSpan.FromSeconds(1));

        Assert.Equal(1, policy.Failures);
    }

    [Fact]
    public void RecordExit_HealthySession_ClearsTheCount()
    {
        var policy = new HelperRestartPolicy();
        for (int i = 0; i < HelperRestartPolicy.MaxFailures - 1; i++) policy.RecordExit(null);

        var delay = policy.RecordExit(HelperRestartPolicy.HealthyRun);

        Assert.Equal(HelperRestartPolicy.FirstDelay, delay);
        Assert.Equal(0, policy.Failures);
    }

    [Fact]
    public void Email_StoppedSource_NeedsAttentionEvenWhenAnotherWorks()
    {
        var item = IntegrationHealth.Email(available: true, imapAccounts: 1, problem: "The Outlook helper is missing.");

        Assert.Equal(HealthState.Attention, item.State);
        Assert.Equal("The Outlook helper is missing.", item.Detail);
    }
}
