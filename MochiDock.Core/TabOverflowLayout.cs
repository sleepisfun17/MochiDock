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
/// Fits the dock's header tabs into the width the strip has. Tabs fill left to right; when they do not all fit, room is kept for
/// the More button and the rest go into its menu. The selected tab is always shown: if it would land in the menu, it takes the
/// place of the last tabs that fit. Pure so the rule can be tested; <c>Controls.OverflowTabPanel</c> uses it.
/// </summary>
public static class TabOverflowLayout
{
    public static TabOverflowResult Fit(IReadOnlyList<double> widths, double available, double moreWidth, int selected)
    {
        int n = widths.Count;
        if (n == 0) return new TabOverflowResult(Array.Empty<int>(), Array.Empty<int>());
        double total = 0;
        foreach (var w in widths) total += Math.Max(0, w);
        if (double.IsInfinity(available) || double.IsNaN(available) || total <= available + 0.5)
            return new TabOverflowResult(Range(n), Array.Empty<int>());

        double budget = Math.Max(0, available - Math.Max(0, moreWidth));
        var shown = new List<int>();
        double used = 0;
        for (int i = 0; i < n; i++)
        {
            double w = Math.Max(0, widths[i]);
            if (used + w > budget + 0.5) break;
            shown.Add(i);
            used += w;
        }

        bool hasSelected = selected >= 0 && selected < n;
        if (hasSelected && !shown.Contains(selected))
        {
            double sw = Math.Max(0, widths[selected]);
            // Drop tabs from the end of the shown run until the selected one fits after them.
            while (shown.Count > 0 && used + sw > budget + 0.5)
            {
                used -= Math.Max(0, widths[shown[^1]]);
                shown.RemoveAt(shown.Count - 1);
            }
            shown.Add(selected);   // the selected tab is shown even when it alone is wider than the strip
        }

        var shownSet = new HashSet<int>(shown);
        var overflow = new List<int>();
        for (int i = 0; i < n; i++) if (!shownSet.Contains(i)) overflow.Add(i);
        shown.Sort();
        return new TabOverflowResult(shown, overflow);
    }

    static int[] Range(int n)
    {
        var all = new int[n];
        for (int i = 0; i < n; i++) all[i] = i;
        return all;
    }
}
