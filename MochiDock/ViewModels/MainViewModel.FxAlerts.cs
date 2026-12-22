using MochiDock.Core;
using MochiDock.Services;

namespace MochiDock.ViewModels;

/// <summary>Rate targets of the FX card. They are checked whenever the rates refresh; the notice waits until the capsule is free.</summary>
public partial class MainViewModel
{
    public event Action? FxAlertsChanged;

    public FxAlert? FxAlertFor(string pair) => _settings?.FxAlerts?.FirstOrDefault(a => a.Pair == pair);

    /// <summary>Sets the target typed for a pair, replacing its old one. Returns what is wrong with it, or null.</summary>
    public string? SetFxAlert(string pair, string? text)
    {
        decimal? rate = Fx?.Markets.TryGetValue(pair, out var quote) == true ? quote.Value : null;
        var (alert, problem) = FxAlerts.Create(pair, text, rate);
        if (alert == null) return problem;
        SaveFxAlerts(_settings.FxAlerts.Where(a => a.Pair != pair).Append(alert));
        return null;
    }

    public void RemoveFxAlert(string pair)
    {
        if (FxAlertFor(pair) != null) SaveFxAlerts(_settings.FxAlerts.Where(a => a.Pair != pair));
    }

    private void SaveFxAlerts(IEnumerable<FxAlert> alerts)
    {
        var next = FxAlerts.Clean(alerts, FxPairs);
        UpdateSettings(x => x.FxAlerts = next, SettingsApply.None);
        FxAlertsChanged?.Invoke();
    }

    // On the UI thread, after every rate refresh and once a minute for a notice that had to wait.
    private void CheckFxAlerts()
    {
        if (Fx is not { } fx || !ShowFxRatesTab || _settings.FxAlerts is not { Count: > 0 } alerts) return;
        bool reached = false;
        foreach (var alert in alerts)
        {
            if (alert.ReachedAt != null || !fx.Markets.TryGetValue(alert.Pair, out var quote) || !FxAlerts.IsReached(alert, quote.Value)) continue;
            alert.ReachedAt = quote.Value;
            reached = true;
        }
        if (reached) SaveFxAlerts(alerts);
        if (_settings.FxAlerts.FirstOrDefault(a => a.ReachedAt != null) is not { } due || IsHardwareNoticeVisible || !CanShowWeatherNotice()) return;
        ShowCapsuleNotice(CapsuleNoticeKind.FxRate, FxAlerts.NoticeText(due), seconds: 15);
        NotifyHardwareNotice();
        SoundService.PlayNotificationSound();   // does nothing while notification sounds are off
        RemoveFxAlert(due.Pair);
    }
}
