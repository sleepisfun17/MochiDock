using System;
using System.Collections.Generic;

namespace MochiDock.Core;

/// <summary>Which header tabs are shown in the strip and which go into the "⋯" More menu.</summary>
/// <param name="Shown">Indices of the tabs drawn in the strip, in their original order.</param>
/// <param name="Overflow">Indices of the tabs listed in the More menu, in their original order (empty when everything fits).</param>
public sealed record TabOverflowResult(IReadOnlyList<int> Shown, IReadOnlyList<int> Overflow)
{
    public bool HasOverflow => Overflow.Count > 0;
}

/// <summary>
/// Fits the dock's header tabs into the width the strip has. Tabs fill left to right using their icon-only base widths while
/// reserving room for one active tab's expanded label (or the active overflow indicator on the More button). Because the reserve is
/// fixed for the widest label, switching tabs never shifts which tabs live in the strip vs. the More menu. Pure so the rule can be
/// tested; <c>Controls.OverflowTabPanel</c> uses it.
/// </summary>
public static class TabOverflowLayout
{
    public static TabOverflowResult Fit(IReadOnlyList<double> baseWidths, double activeExtraReserve, double available, double moreWidth)
    {
        int n = baseWidths.Count;
        if (n == 0) return new TabOverflowResult(Array.Empty<int>(), Array.Empty<int>());

        double reserve = Math.Max(0, activeExtraReserve);
        double total = reserve;
        foreach (var w in baseWidths) total += Math.Max(0, w);
        if (double.IsInfinity(available) || double.IsNaN(available) || total <= available + 0.5)
            return new TabOverflowResult(Range(n), Array.Empty<int>());

        double budget = Math.Max(0, available - Math.Max(0, moreWidth) - reserve);
        var shown = new List<int>();
        double used = 0;
        for (int i = 0; i < n; i++)
        {
            double w = Math.Max(0, baseWidths[i]);
            if (used + w > budget + 0.5) break;
            shown.Add(i);
            used += w;
        }

        var overflow = new List<int>(n - shown.Count);
        for (int i = shown.Count; i < n; i++) overflow.Add(i);
        return new TabOverflowResult(shown, overflow);
    }

    static int[] Range(int n)
    {
        var all = new int[n];
        for (int i = 0; i < n; i++) all[i] = i;
        return all;
    }
}
