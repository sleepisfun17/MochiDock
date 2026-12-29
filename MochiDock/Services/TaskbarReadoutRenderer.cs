using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MochiDock.Core;

namespace MochiDock.Services;

/// <summary>The device-pixel rectangle of one block in the rendered readout (its hit region: contiguous, full height).</summary>
public sealed record TaskbarBlockRect(TaskbarBlockKind Kind, Rect Pixels);

/// <summary>The rendered readout: a premultiplied BGRA bitmap and where each block is. <see cref="OneLine"/> is the small-taskbar layout.</summary>
public sealed record TaskbarRender(int Width, int Height, byte[] Pixels, IReadOnlyList<TaskbarBlockRect> Blocks, bool OneLine);

/// <summary>
/// Draws the taskbar readout blocks into a bitmap, without any window, so the widget, live settings preview, and verify harness share one drawing.
/// The colours follow the Windows taskbar's own light or dark theme (with optional user label/value colours adapted to stay >= 4.5:1).
/// Two lines per block scale to fit the measured taskbar height (including tall Windhawk taskbars); a single device battery uses the classic
/// single-row proportions unless Stacked is chosen, and a taskbar under <see cref="SmallTaskbarDip"/> DIPs high gets one line per block.
/// </summary>
public static class TaskbarReadoutRenderer
{
    public const double SmallTaskbarDip = 36;
    public const double FontSize = 12;
    public const double Padding = 6, BlockGap = 14;
    public const string SegoeIcons = "Segoe Fluent Icons, Segoe MDL2 Assets";
    public const string DefaultTaskbarFont = "Segoe UI Variable Text, Segoe UI Variable, Segoe UI, Yu Gothic UI, Meiryo UI";
    public const string ChargingBolt = "\uE945";

    static readonly Color LightText = Color.FromRgb(0x1B, 0x1B, 0x1B);
    static readonly Color DarkText = Color.FromRgb(0xFF, 0xFF, 0xFF);
    static readonly Color LightWarn = Color.FromRgb(0xC4, 0x2B, 0x1C);
    static readonly Color DarkWarn = Color.FromRgb(0xFF, 0x5A, 0x5A);
    static readonly Color LightActive = Color.FromRgb(0x0F, 0x7B, 0x4E);
    static readonly Color DarkActive = Color.FromRgb(0x3D, 0xD6, 0x8C);
    static readonly Color BoltBlue = Color.FromRgb(0x3B, 0x9E, 0xFF);
    static readonly Color LightPlate = Color.FromArgb(240, 243, 243, 243);
    static readonly Color DarkPlate = Color.FromArgb(240, 32, 32, 32);
    const byte StaleAlpha = 128;

    static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Family, bool Bold), Typeface> TextFaceCache = new();
    static readonly Lazy<Typeface> IconFaceCache = new(() => new Typeface(new FontFamily(SegoeIcons), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal));
    static readonly System.Collections.Concurrent.ConcurrentDictionary<Color, SolidColorBrush> BrushCache = new();

    static Typeface GetTextFace(string? familyName, bool bold)
    {
        string key = familyName?.Trim() ?? "";
        if (TextFaceCache.Count >= 16) TextFaceCache.Clear();
        return TextFaceCache.GetOrAdd((key, bold), static k =>
            new Typeface(ResolveFontFamily(k.Family), FontStyles.Normal, k.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal));
    }

    static SolidColorBrush GetFrozenBrush(Color color)
    {
        if (BrushCache.Count >= 64) BrushCache.Clear();
        return BrushCache.GetOrAdd(color, static c =>
        {
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            return brush;
        });
    }

    /// <summary>The Windows taskbar's default text colour for a light or dark taskbar (the harness uses it to check contrast).</summary>
    public static Color TextColor(bool darkTaskbar) => darkTaskbar ? DarkText : LightText;
    public static Color WarnColor(bool darkTaskbar) => darkTaskbar ? DarkWarn : LightWarn;

    public static Color ResolveInkColor(string? customHex, bool darkTaskbar)
    {
        var (r, g, b) = TaskbarStyle.ResolveColor(customHex, darkTaskbar);
        return Color.FromRgb(r, g, b);
    }

    public static FontFamily ResolveFontFamily(string? familyName)
    {
        string trimmed = familyName?.Trim() ?? "";
        if (trimmed.Length == 0) return new FontFamily(DefaultTaskbarFont);
        if (string.Equals(trimmed, "Quicksand", StringComparison.OrdinalIgnoreCase))
            return Application.Current?.TryFindResource("QuicksandFont") as FontFamily ?? new FontFamily("Segoe UI");
        return new FontFamily($"{trimmed}, {DefaultTaskbarFont}");
    }

    // One drawn piece of a line: an optional icon glyph, an optional charging bolt, an optional colour emoji image, an optional label, and the value.
    private sealed record Segment(
        FormattedText? Glyph,
        double GlyphGap,
        BitmapSource? Emoji,
        double EmojiSize,
        double EmojiGap,
        FormattedText? Bolt,
        FormattedText? Label,
        FormattedText? Value)
    {
        public bool HasPrefix => Glyph is not null || Emoji is not null || Bolt is not null || Label is not null;

        public double Width =>
            (Glyph is null ? 0 : Glyph.WidthIncludingTrailingWhitespace + (Bolt is null ? GlyphGap : 0))
            + (Bolt is null ? 0 : Bolt.WidthIncludingTrailingWhitespace + GlyphGap)
            + (Emoji is null ? 0 : EmojiSize + EmojiGap)
            + (Label is null ? 0 : Label.WidthIncludingTrailingWhitespace)
            + (Value is null ? 0 : Value.WidthIncludingTrailingWhitespace);

        public double Height => Math.Max(
            Math.Max(Value?.Height ?? 0, Label?.Height ?? 0),
            Math.Max(Emoji is null ? 0 : EmojiSize, Math.Max(Glyph?.Height ?? 0, Bolt?.Height ?? 0)));
    }

    private sealed record Line(List<Segment> Segments)
    {
        public double Width => Segments.Sum(s => s.Width);
        public double Height => Segments.Count == 0 ? 0 : Segments.Max(s => s.Height);
    }

    /// <param name="dpi">Device DPI of the taskbar (96, 120, 144, 192 ...).</param>
    /// <param name="heightPx">The taskbar's height in device pixels.</param>
    /// <param name="background">A plate behind the text for transparent or restyled taskbars.</param>
    /// <param name="style">Optional font, size, bold, spacing, stable-width, battery-layout and label/value colour preferences.</param>
    public static TaskbarRender? Render(IReadOnlyList<TaskbarBlock> blocks, double dpi, bool darkTaskbar, int heightPx, bool background = false, TaskbarAppearance? style = null)
    {
        if (blocks.Count == 0) return null;
        double scale = dpi / 96.0;
        double heightDip = heightPx / scale;
        bool oneLine = heightDip < SmallTaskbarDip;

        var textFace = GetTextFace(style?.FontFamily, style?.Bold == true);
        var iconFace = IconFaceCache.Value;
        var culture = CultureInfo.InvariantCulture;

        double sample = new FormattedText("Ag", culture, FlowDirection.LeftToRight, textFace, 12.0, Brushes.Black, scale).Height;
        double lineHeightRatio = sample / 12.0;
        double fontSize = TaskbarStyle.ComputeFontSize(heightDip, lineHeightRatio, oneLine, style?.FontSize ?? 0);
        var batteryLayout = style?.BatteryLayout ?? TaskbarBatteryLayout.Auto;

        var labelBase = ResolveInkColor(style?.LabelColorHex, darkTaskbar);
        var valueBase = ResolveInkColor(style?.ValueColorHex, darkTaskbar);
        var warnBase = WarnColor(darkTaskbar);
        var activeBase = darkTaskbar ? DarkActive : LightActive;

        FormattedText Text(string text, Color color, double size) => new(text, culture, FlowDirection.LeftToRight, textFace, size, GetFrozenBrush(color), scale);
        FormattedText Icon(string text, Color color, double size) => new(text, culture, FlowDirection.LeftToRight, iconFace, size, GetFrozenBrush(color), scale);
        static Color Shade(Color c, bool dim) => dim ? Color.FromArgb(StaleAlpha, c.R, c.G, c.B) : c;

        double emojiSize = Math.Max(8, fontSize * 1.05);
        double emojiGap = Math.Max(2, Math.Round(fontSize * 0.22));
        bool stableWidth = !oneLine && (style?.StableWidth ?? false);

        Segment MakeSegment(string glyph, string emojiKey, bool charging, string labelText, string valueText, bool warn, bool dim, double segFontSize, bool isBattery)
        {
            BitmapSource? emoji = emojiKey.Length > 0
                ? emojiKey.StartsWith("ai-mono:", StringComparison.OrdinalIgnoreCase)
                    ? MochiDock.Helpers.AiProviderIcons.CreateBitmap(emojiKey[8..], 32, labelBase)
                    : emojiKey.StartsWith("ai:", StringComparison.OrdinalIgnoreCase)
                        ? MochiDock.Helpers.AiProviderIcons.CreateBitmap(emojiKey[3..])
                        : EmojiImages.Get(emojiKey)
                : null;
            string effectiveLabel = labelText;
            if (emojiKey.Length > 0 && emoji is null)
            {
                if (emojiKey == TaskbarReadouts.UploadEmojiKey) effectiveLabel = "▲ " + labelText;
                else if (emojiKey == TaskbarReadouts.DownloadEmojiKey) effectiveLabel = "▼ " + labelText;
            }

            bool isAiStatusDot = emojiKey.StartsWith("ai", StringComparison.OrdinalIgnoreCase) && effectiveLabel.StartsWith("• ", StringComparison.Ordinal);
            var lColor = isAiStatusDot
                ? Shade(warn ? System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B) : System.Windows.Media.Color.FromRgb(0x34, 0xD3, 0x99), dim)
                : Shade(warn ? warnBase : labelBase, dim);
            var vColor = Shade(warn && !isAiStatusDot ? warnBase : valueBase, dim);
            double glyphGap = isBattery ? 4.0 : 3.0;
            double glyphSize = segFontSize + 1;
            double boltSize = isBattery ? Math.Max(8, segFontSize - 1) : glyphSize;

            return new Segment(
                glyph.Length > 0 ? Icon(glyph, lColor, glyphSize) : null,
                glyphGap,
                emoji,
                emojiSize,
                emojiGap,
                charging ? Icon(ChargingBolt, Shade(BoltBlue, dim), boltSize) : null,
                effectiveLabel.Length > 0 ? Text(effectiveLabel, lColor, segFontSize) : null,
                valueText.Length > 0 ? Text(valueText, vColor, segFontSize) : null);
        }

        double MeasureWidth(string text) => text.Length == 0 ? 0 : Text(text, labelBase, fontSize).WidthIncludingTrailingWhitespace;

        double ComputeStableMinWidth(TaskbarBlock block, List<Line> lines)
        {
            // Device batteries and weather stay tightly spaced (no column-width padding or right-alignment).
            if (!stableWidth || lines.Count == 0 || block.Kind == TaskbarBlockKind.Batteries || block.Kind == TaskbarBlockKind.Weather) return 0;

            double LineProtoWidth(string rawLine, string labelText, string emojiKey)
            {
                double prefix = 0;
                if (emojiKey.Length > 0)
                {
                    if (EmojiImages.Get(emojiKey) is not null) prefix += emojiSize + emojiGap;
                    else if (emojiKey == TaskbarReadouts.UploadEmojiKey || emojiKey == TaskbarReadouts.DownloadEmojiKey)
                        prefix += MeasureWidth((emojiKey == TaskbarReadouts.UploadEmojiKey ? "▲ " : "▼ ") + labelText);
                }
                else if (labelText.Length > 0)
                {
                    prefix += MeasureWidth(labelText);
                }

                string protoVal = "";
                switch (block.Kind)
                {
                    case TaskbarBlockKind.System:
                        bool hasPct = rawLine.Contains('%');
                        bool hasTemp = rawLine.Contains('°');
                        bool isCpu = labelText.StartsWith("C", StringComparison.OrdinalIgnoreCase);
                        if (hasPct && hasTemp) protoVal = isCpu ? "100% ~88°" : "100% 88°";
                        else if (hasPct) protoVal = "100%";
                        else if (hasTemp) protoVal = isCpu ? "~88°" : "88°";
                        break;
                    case TaskbarBlockKind.MemoryDisk:
                        protoVal = "100%";
                        break;
                    case TaskbarBlockKind.Network:
                        protoVal = rawLine.EndsWith("b/s", StringComparison.Ordinal) ? "999.9 Mb/s" : "999.9 MB/s";
                        break;
                    case TaskbarBlockKind.Prayer:
                        // Reserve enough width so alternating "HH:mm" <-> "in Xh Ym" and live "mm:ss" never jitter neighboring blocks.
                        protoVal = labelText.EndsWith(" ") ? "88:88" : "in 9h 59m";
                        break;
                }
                return protoVal.Length == 0 ? 0 : prefix + MeasureWidth(protoVal);
            }

            double w = LineProtoWidth(block.Top, block.TopLabel, block.TopEmojiKey);
            if (block.HasBottom)
                w = Math.Max(w, LineProtoWidth(block.Bottom, block.BottomLabel, block.BottomEmojiKey));
            return w;
        }

        // The lines of every block: two per block, or one (the lines joined with a dot) on a small taskbar.
        // A single device battery (1 item in Auto or any item in Horizontal) keeps the classic single-row size.
        var layout = new List<(TaskbarBlock Block, List<Line> Lines, double Width)>();
        foreach (var block in blocks)
        {
            bool isBattery = block.Kind == TaskbarBlockKind.Batteries;
            bool classicSingleBattery = isBattery && !oneLine && !block.HasBottom && batteryLayout != TaskbarBatteryLayout.Stacked;
            double blockFontSize = classicSingleBattery
                ? ((style is null || style.FontSize <= 0)
                    ? Math.Min(Math.Clamp(fontSize * 1.12, 13, 24), Math.Max(13, (heightDip - 6) / lineHeightRatio))
                    : fontSize)
                : fontSize;

            var top = MakeSegment(block.TopGlyph, block.TopEmojiKey, block.TopCharging, block.TopLabel, block.TopValue, block.TopWarn, block.TopDim, blockFontSize, isBattery);
            var lines = new List<Line>();
            if (oneLine)
            {
                var segments = new List<Segment> { top };
                if (block.HasBottom)
                {
                    segments.Add(new Segment(null, 0, null, 0, 0, null, Text("  ·  ", labelBase, fontSize), null));
                    segments.Add(MakeSegment(block.BottomGlyph, block.BottomEmojiKey, block.BottomCharging, block.BottomLabel, block.BottomValue, block.BottomWarn, block.BottomDim, fontSize, isBattery));
                }
                lines.Add(new Line(segments));
            }
            else
            {
                lines.Add(new Line(new List<Segment> { top }));
                if (block.HasBottom)
                    lines.Add(new Line(new List<Segment> { MakeSegment(block.BottomGlyph, block.BottomEmojiKey, block.BottomCharging, block.BottomLabel, block.BottomValue, block.BottomWarn, block.BottomDim, blockFontSize, isBattery) }));
            }
            double blockWidth = Math.Max(lines.Max(l => l.Width), ComputeStableMinWidth(block, lines));
            layout.Add((block, lines, blockWidth));
        }

        double padding = Math.Max(Padding, Math.Round(fontSize * 0.5));
        double blockGap = style is { BlockSpacing: > 0 }
            ? TaskbarStyle.ClampBlockSpacing(style.BlockSpacing)
            : Math.Max(BlockGap, Math.Round(fontSize * 1.15));

        double GapBefore(int index) =>
            index > 0
            && batteryLayout == TaskbarBatteryLayout.Horizontal
            && layout[index].Block.Kind == TaskbarBlockKind.Batteries
            && layout[index - 1].Block.Kind == TaskbarBlockKind.Batteries
                ? Math.Min(blockGap, 12.0)
                : blockGap;

        double totalGaps = 0;
        for (int i = 1; i < layout.Count; i++) totalGaps += GapBefore(i);
        double widthDip = padding * 2 + layout.Sum(l => l.Width) + totalGaps;
        // OLED care reserves a fixed margin on both sides for the pixel shift, so the width never depends on the shift step.
        var oled = style?.Oled ?? TaskbarOledFrame.Off;
        int contentPixelWidth = Math.Max(1, (int)Math.Ceiling(widthDip * scale));
        int marginPx = oled.MarginX;
        int pixelWidth = contentPixelWidth + 2 * marginPx;
        int pixelHeight = Math.Max(1, heightPx);

        // The shift is limited to the free rows around the tallest block (plus its pill) or the plate, so nothing clips.
        int shiftXPx = 0, shiftYPx = 0;
        if (oled.Enabled)
        {
            double maxTotal = layout.Max(l => l.Lines.Sum(line => line.Height));
            int slackPx = background
                ? (int)Math.Floor(4 * scale)
                : Math.Max(0, (int)Math.Floor((heightDip - Math.Min(heightDip, maxTotal + 4)) / 2 * scale));
            (shiftXPx, shiftYPx) = OledCarePolicy.ClampTaskbarShift(oled.ShiftX, oled.ShiftY, marginPx, slackPx, slackPx);
        }
        double contentOffsetX = marginPx + shiftXPx;   // device pixels from the bitmap edge to the content

        var rects = new List<TaskbarBlockRect>();
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            // Alpha 1 keeps the whole rectangle hit-testable (hover tooltip, click) while staying visually transparent.
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), null, new Rect(0, 0, pixelWidth / scale, heightDip));
            // Dimming is drawn into the pixels (not a window alpha) so the alpha-1 hit fill above keeps the strip hit-testable.
            if (oled.Dimmed) dc.PushOpacity(OledCarePolicy.DimOpacity);
            if (contentOffsetX != 0 || shiftYPx != 0) dc.PushTransform(new TranslateTransform(contentOffsetX / scale, shiftYPx / scale));
            if (background)
                dc.DrawRoundedRectangle(new SolidColorBrush(darkTaskbar ? DarkPlate : LightPlate), null, new Rect(0, 4, contentPixelWidth / scale, Math.Max(1, heightDip - 8)), 6, 6);

            double x = padding;
            var prayerAlertStyle = style?.PrayerAlertStyle ?? TaskbarPrayerAlertStyle.Pill;
            bool prayerPulseOn = style?.PrayerPulseOn ?? false;
            for (int i = 0; i < layout.Count; i++)
            {
                var (block, lines, blockWidth) = layout[i];
                double total = lines.Sum(l => l.Height);
                double y = (heightDip - total) / 2;
                if ((block.HighlightPill || block.HighlightElapsedPill) && prayerAlertStyle != TaskbarPrayerAlertStyle.TextOnly)
                {
                    bool isWarn = block.HighlightPill;
                    var tint = isWarn ? warnBase : activeBase;
                    bool strong = isWarn && prayerAlertStyle == TaskbarPrayerAlertStyle.PillPulse && prayerPulseOn;
                    var (fillAlpha, borderAlpha) = OledCarePolicy.TaskbarPillAlpha(darkTaskbar, strong, oled.Dimmed);
                    var pillFill = new SolidColorBrush(Color.FromArgb(fillAlpha, tint.R, tint.G, tint.B));
                    var pillBorder = borderAlpha == 0 ? null : new Pen(new SolidColorBrush(Color.FromArgb(borderAlpha, tint.R, tint.G, tint.B)), 1.0);
                    double pillPadX = Math.Max(4, Math.Round(fontSize * 0.35));
                    double pillPadY = 2;
                    var pillRect = new Rect(
                        x - pillPadX,
                        Math.Max(2, y - pillPadY),
                        blockWidth + pillPadX * 2,
                        Math.Min(heightDip - 4, total + pillPadY * 2));
                    dc.DrawRoundedRectangle(pillFill, pillBorder, pillRect, 5, 5);
                }
                bool alignValueRight = stableWidth && block.Kind != TaskbarBlockKind.Batteries && block.Kind != TaskbarBlockKind.Prayer && block.Kind != TaskbarBlockKind.Weather;
                foreach (var line in lines)
                {
                    double sx = x;
                    bool lineAlignRight = alignValueRight && line.Segments.Count == 1 && line.Segments[0].HasPrefix && line.Segments[0].Value is not null;
                    foreach (var segment in line.Segments)
                    {
                        if (segment.Glyph is { } glyph)
                        {
                            dc.DrawText(glyph, new Point(sx, y + (line.Height - glyph.Height) / 2));
                            sx += glyph.WidthIncludingTrailingWhitespace + (segment.Bolt is null ? segment.GlyphGap : 0);
                        }
                        if (segment.Bolt is { } bolt)
                        {
                            dc.DrawText(bolt, new Point(sx, y + (line.Height - bolt.Height) / 2));
                            sx += bolt.WidthIncludingTrailingWhitespace + segment.GlyphGap;
                        }
                        if (segment.Emoji is { } emoji)
                        {
                            double ey = y + (line.Height - segment.EmojiSize) / 2;
                            dc.DrawImage(emoji, new Rect(sx, ey, segment.EmojiSize, segment.EmojiSize));
                            sx += segment.EmojiSize + segment.EmojiGap;
                        }
                        if (segment.Label is { } label)
                        {
                            dc.DrawText(label, new Point(sx, y + (line.Height - label.Height) / 2));
                            sx += label.WidthIncludingTrailingWhitespace;
                        }
                        if (segment.Value is { } value)
                        {
                            double vx = lineAlignRight
                                ? Math.Max(sx, x + blockWidth - value.WidthIncludingTrailingWhitespace)
                                : sx;
                            dc.DrawText(value, new Point(vx, y + (line.Height - value.Height) / 2));
                            sx = vx + value.WidthIncludingTrailingWhitespace;
                        }
                    }
                    y += line.Height;
                }
                // The hit region: from the middle of the gap before this block to the middle of the gap after it.
                double left = i == 0 ? 0 : x - GapBefore(i) / 2;
                double right = i == layout.Count - 1 ? pixelWidth / scale : x + blockWidth + GapBefore(i + 1) / 2;
                if (contentOffsetX == 0)
                {
                    rects.Add(new TaskbarBlockRect(block.Kind, new Rect(left * scale, 0, (right - left) * scale, pixelHeight)));
                }
                else
                {
                    // Interior edges follow the shifted content; the first block starts at 0 and the last ends at the bitmap edge.
                    double leftPx = i == 0 ? 0 : left * scale + contentOffsetX;
                    double rightPx = i == layout.Count - 1 ? pixelWidth : right * scale + contentOffsetX;
                    rects.Add(new TaskbarBlockRect(block.Kind, new Rect(leftPx, 0, rightPx - leftPx, pixelHeight)));
                }
                if (i + 1 < layout.Count) x += blockWidth + GapBefore(i + 1);
            }
            if (contentOffsetX != 0 || shiftYPx != 0) dc.Pop();
            if (oled.Dimmed) dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(pixelWidth, pixelHeight, dpi, dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new byte[pixelWidth * pixelHeight * 4];
        bitmap.CopyPixels(pixels, pixelWidth * 4, 0);
        return new TaskbarRender(pixelWidth, pixelHeight, pixels, rects, oneLine);
    }

    /// <summary>The block at a device-pixel x position, or null.</summary>
    public static TaskbarBlockKind? HitTest(IReadOnlyList<TaskbarBlockRect> blocks, double xPixels)
    {
        foreach (var block in blocks)
            if (xPixels >= block.Pixels.Left && xPixels < block.Pixels.Right) return block.Kind;
        return null;
    }
}
