using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using ClaudeUsageTaskbar.Models;
using DrawColor = System.Drawing.Color;

namespace ClaudeUsageTaskbar.Helpers;

/// <summary>
/// Draws the tray gauge: a dark disc, a faint track ring, a colored usage arc
/// and the percentage in the middle. Tuned for 16x16 (100% scaling); larger
/// sizes scale everything proportionally. Digits are Segoe UI Bold (picked from
/// a side-by-side comparison; Tahoma was crisper but its digits ran together).
/// </summary>
public static class TrayIconRenderer
{
    public static readonly DrawColor Green = DrawColor.FromArgb(76, 195, 138);    // #4CC38A
    public static readonly DrawColor Yellow = DrawColor.FromArgb(234, 179, 8);    // #EAB308
    public static readonly DrawColor Red = DrawColor.FromArgb(239, 68, 68);       // #EF4444
    public static readonly DrawColor Neutral = DrawColor.FromArgb(150, 150, 150);

    private static readonly DrawColor Disc = DrawColor.FromArgb(28, 28, 28);
    private static readonly DrawColor Track = DrawColor.FromArgb(70, 255, 255, 255);
    private static readonly DrawColor Label = DrawColor.White;
    private static readonly DrawColor StaleLabel = DrawColor.FromArgb(190, 190, 190);
    private const string FontName = "Segoe UI";
    private const FontStyle LabelStyle = FontStyle.Bold;

    // Label em size per icon size; finding it takes a few dozen trial renders.
    private static readonly ConcurrentDictionary<int, float> EmCache = new();

    public static DrawColor ColorFor(UsageLevel level) => level switch
    {
        UsageLevel.Yellow => Yellow,
        UsageLevel.Red => Red,
        _ => Green,
    };

    /// <summary>
    /// Gauge with <paramref name="percent"/> drawn in the center. When the data is
    /// stale the ring turns grey so an outdated number isn't mistaken for live.
    /// </summary>
    public static Bitmap RenderGauge(int size, int percent, bool stale = false)
    {
        percent = Math.Clamp(percent, 0, 100);
        var ringColor = stale ? Neutral : ColorFor(UsageSnapshot.GetUsageLevel(percent / 100.0));

        // "100" doesn't fit legibly at 16px; "!" reads as "limit reached".
        return Render(size, percent, percent.ToString(), percent >= 100 ? "!" : null,
            ringColor, stale ? StaleLabel : Label);
    }

    /// <summary>Gauge with no arc and a symbol in the center (e.g. "?" for login required).</summary>
    public static Bitmap RenderSymbol(int size, string symbol, DrawColor color) =>
        Render(size, 0, symbol, null, color, color);

    private static Bitmap Render(int size, int percent, string text, string? fallback,
        DrawColor ringColor, DrawColor labelColor)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var stroke = 1.5f * size / 16f;
        var ring = new RectangleF(stroke / 2, stroke / 2, size - stroke, size - stroke);

        using (var disc = new SolidBrush(Disc))
            g.FillEllipse(disc, 0, 0, size, size);
        using (var track = new Pen(Track, stroke))
            g.DrawEllipse(track, ring);
        if (percent > 0)
        {
            using var arc = new Pen(ringColor, stroke);
            g.DrawArc(arc, ring, -90, percent * 3.6f);
        }

        // Inner clearance of ~1px per 16px so wide labels ("88") don't touch the ring.
        DrawLabel(g, size, text, fallback, size - 2 * stroke - size / 16f, labelColor);
        return bmp;
    }

    private static void DrawLabel(Graphics target, int size, string text, string? fallback,
        float maxWidth, DrawColor color)
    {
        var baseEm = EmCache.GetOrAdd(size, s => FitEm(s, maxWidth));
        var minEm = baseEm * 0.8f;
        const float step = 0.25f;

        // Two-digit labels always fit at baseEm; "100" may shrink a little, and
        // falls back (to "!") when even 80% is too wide (always at 16px).
        for (var em = baseEm; em >= minEm - 0.01f; em -= step)
        {
            using var glyphs = RenderText(text, em, size, color);
            var box = InkBounds(glyphs);
            if (box.IsEmpty) return;

            var lastTry = em - step < minEm - 0.01f;
            if (box.Width > maxWidth && !(lastTry && fallback == null))
                continue;

            var x = (int)Math.Round((size - box.Width) / 2.0);
            var y = (int)Math.Round((size - box.Height) / 2.0);

            // 1px dark halo keeps the digits visually separate from the ring,
            // which they nearly touch at 16px.
            using (var halo = RenderText(text, em, size, Disc))
            {
                foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                    target.DrawImage(halo, new Rectangle(x + dx, y + dy, box.Width, box.Height),
                        box, GraphicsUnit.Pixel);
            }
            target.DrawImage(glyphs, new Rectangle(x, y, box.Width, box.Height), box, GraphicsUnit.Pixel);
            return;
        }

        if (fallback != null)
            DrawLabel(target, size, fallback, null, maxWidth, color);
    }

    /// <summary>
    /// Largest em at which digits are at most half the icon tall (8px at 16px) and
    /// the widest two-digit label ("88") still fits inside the ring, so every
    /// value from 0 to 99 renders at the same size.
    /// </summary>
    private static float FitEm(int size, float maxWidth)
    {
        var maxHeight = (int)Math.Round(size * 0.5);
        for (var em = size * 1.2f; em > 4; em -= 0.25f)
        {
            using var digits = RenderText("0123456789", em, size, DrawColor.White);
            using var widest = RenderText("88", em, size, DrawColor.White);
            if (InkBounds(digits).Height <= maxHeight && InkBounds(widest).Width <= maxWidth)
                return em;
        }
        return 4;
    }

    private static Bitmap RenderText(string text, float emPixels, int size, DrawColor color)
    {
        // Oversized scratch canvas; the ink is cropped out afterwards so centering
        // uses the real glyph bounds instead of font metrics (which include padding).
        var scratch = new Bitmap(size * 4, size * 3, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(scratch);
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var font = new Font(FontName, emPixels, LabelStyle, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color);
        g.DrawString(text, font, brush, size / 2f, size / 2f);
        return scratch;
    }

    private static Rectangle InkBounds(Bitmap bmp)
    {
        int minX = bmp.Width, minY = bmp.Height, maxX = -1, maxY = -1;
        for (var y = 0; y < bmp.Height; y++)
        for (var x = 0; x < bmp.Width; x++)
        {
            if (bmp.GetPixel(x, y).A <= 24) continue;
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }
        return maxX < 0 ? Rectangle.Empty : Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
    }
}
