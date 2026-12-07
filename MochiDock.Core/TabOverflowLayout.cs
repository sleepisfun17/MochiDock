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
    public static TabOverflowResult Fit(
        IReadOnlyList<double> baseWidths,
        IReadOnlyList<double> stripExtras,
        IReadOnlyList<double> overflowExtras,
        double available,
        double moreWidth)
    {
        int n = baseWidths.Count;
        if (n == 0) return new TabOverflowResult(Array.Empty<int>(), Array.Empty<int>());

        double totalBase = 0;
        double maxAllStrip = 0;
        for (int i = 0; i < n; i++)
        {
            totalBase += Math.Max(0, baseWidths[i]);
            if (i < stripExtras.Count) maxAllStrip = Math.Max(maxAllStrip, Math.Max(0, stripExtras[i]));
        }

        // When all tabs fit with the widest strip label alone, no More button is needed.
        if (double.IsInfinity(available) || double.IsNaN(available) || totalBase + maxAllStrip <= available + 0.5)
            return new TabOverflowResult(Range(n), Array.Empty<int>());

        // Suffix max of overflowExtras[k..n-1] gives the exact worst-case More-pill reserve for any cutoff k.
        var suffixOverflowMax = new double[n + 1];
        for (int i = n - 1; i >= 0; i--)
        {
            double ovfExtra = i < overflowExtras.Count ? Math.Max(0, overflowExtras[i]) : 0;
            suffixOverflowMax[i] = Math.Max(suffixOverflowMax[i + 1], ovfExtra);
        }

        double more = Math.Max(0, moreWidth);
        int bestK = 0;
        double prefixBase = 0;
        double prefixStripMax = 0;
        for (int k = 1; k < n; k++)
        {
            prefixBase += Math.Max(0, baseWidths[k - 1]);
            if (k - 1 < stripExtras.Count) prefixStripMax = Math.Max(prefixStripMax, Math.Max(0, stripExtras[k - 1]));
            double needed = prefixBase + more + Math.Max(prefixStripMax, suffixOverflowMax[k]);
            if (needed <= available + 0.5) bestK = k;
        }

        var shown = new int[bestK];
        for (int i = 0; i < bestK; i++) shown[i] = i;
        var overflow = new int[n - bestK];
        for (int i = bestK; i < n; i++) overflow[i - bestK] = i;
        return new TabOverflowResult(shown, overflow);
    }

    static int[] Range(int n)
    {
        var all = new int[n];
        for (int i = 0; i < n; i++) all[i] = i;
        return all;
    }
}
