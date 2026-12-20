using System;
using System.Collections.Generic;

namespace MochiDock.Core;

/// <summary>One observed window reading passed to <see cref="AiUsageResetPolicy"/>.</summary>
public sealed record AiResetWindowInput(string Label, double UsedRatio, DateTimeOffset? RenewsAt);

/// <summary>A confirmed quota renewal worth showing as a capsule notice.</summary>
public sealed record AiUsageResetEvent(string ProviderId, string ProviderName, string WindowLabel, DateTimeOffset? NextRenewsAt);

/// <summary>
/// Detects confirmed quota renewals across consecutive fresh readings. First-launch, stale, and offline
/// readings never trigger a notice, and each window must have reached at least <see cref="MinUsedBeforeReset"/>
/// before its renewal counts. Pure logic: no clock, I/O, or WPF.
/// </summary>
public sealed class AiUsageResetPolicy
{
    public const double MinUsedBeforeReset = 0.10;
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan MinDateAdvance = TimeSpan.FromMinutes(1);

    private sealed class TrackedWindow
    {
        public double Used;
        public double Peak;
        public DateTimeOffset? RenewsAt;
        public DateTimeOffset? LastAlertedAt;
        public DateTimeOffset? LastAlertedNextReset;
    }

    private readonly Dictionary<string, Dictionary<string, TrackedWindow>> _providers = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<AiUsageResetEvent> Observe(
        string providerId,
        string providerName,
        bool isFresh,
        IReadOnlyList<AiResetWindowInput> windows,
        DateTimeOffset now)
    {
        if (!isFresh)
        {
            _providers.Remove(providerId);
            return Array.Empty<AiUsageResetEvent>();
        }

        if (!_providers.TryGetValue(providerId, out var tracked))
        {
            tracked = new Dictionary<string, TrackedWindow>(StringComparer.OrdinalIgnoreCase);
            _providers[providerId] = tracked;
        }

        var events = new List<AiUsageResetEvent>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var w in windows)
        {
            if (string.IsNullOrWhiteSpace(w.Label) || !double.IsFinite(w.UsedRatio) || w.UsedRatio is < 0 or > 1)
                continue;
            if (!seen.Add(w.Label)) continue;

            if (!tracked.TryGetValue(w.Label, out var prev))
            {
                tracked[w.Label] = new TrackedWindow { Used = w.UsedRatio, Peak = w.UsedRatio, RenewsAt = w.RenewsAt };
                continue;
            }

            bool elapsed = prev.RenewsAt is { } prevReset && prevReset <= now;
            bool dateRolled = prev.RenewsAt is { } before && w.RenewsAt is { } after
                && elapsed
                && after > now
                && (after - before) >= MinDateAdvance
                && (prev.LastAlertedNextReset is null || after > prev.LastAlertedNextReset);

            bool dropped = (prev.Used - w.UsedRatio) >= MinUsedBeforeReset
                && (prev.RenewsAt is null || elapsed);

            bool outsideCooldown = prev.LastAlertedAt is null || (now - prev.LastAlertedAt.Value) >= Cooldown;
            bool meaningfulPeak = prev.Peak >= MinUsedBeforeReset;

            if (meaningfulPeak && outsideCooldown && (dateRolled || dropped))
            {
                events.Add(new AiUsageResetEvent(providerId, providerName, w.Label, w.RenewsAt));
                prev.Peak = w.UsedRatio;
                prev.LastAlertedAt = now;
                prev.LastAlertedNextReset = w.RenewsAt;
            }
            else
            {
                prev.Peak = Math.Max(prev.Peak, w.UsedRatio);
            }

            prev.Used = w.UsedRatio;
            prev.RenewsAt = w.RenewsAt;
        }

        // Drop windows no longer reported by the provider.
        var toRemove = new List<string>();
        foreach (var key in tracked.Keys)
        {
            if (!seen.Contains(key)) toRemove.Add(key);
        }
        foreach (var key in toRemove) tracked.Remove(key);

        return events;
    }

    public void Reset() => _providers.Clear();
}
