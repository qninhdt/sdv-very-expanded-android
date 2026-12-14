using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Launcher.UI;

/// <summary>
/// Fullscreen Stardew Valley-themed loading screen used for both app boot and save loading.
/// Renders the starry valley backdrop (center-cropped bottom-aligned), crisp unstretched wooden
/// STARDEW VALLEY logo, a pixel-art wooden progress bar with golden fill &amp; shimmer, and a
/// rotating pool of cozy localized Stardew flavor messages rendered with the game's own
/// Vietnamese-enabled Stardew Valley pixel font (SpriteFont1 + StardewVanillaVietnameseFont).
/// </summary>
internal sealed class StardewLoadingOverlay : View
{
    const int TipCount = 30;
    const float TipIntervalSeconds = 2.2f;
    const float TipFadeSeconds = 0.22f;

    readonly struct Glyph
    {
        public readonly int X, Y, W, H, OffX, OffY, Advance;
        public Glyph(int x, int y, int w, int h, int ox, int oy, int adv)
        {
            X = x; Y = y; W = w; H = h; OffX = ox; OffY = oy; Advance = adv;
        }
    }

    readonly Bitmap? valleyBitmap;
    readonly Bitmap? logoBitmap;
    readonly Bitmap? fontBitmap;
    readonly Dictionary<char, Glyph> fontGlyphs = new();
    readonly int fontBaseline = 36;

    readonly Paint bitmapPaint = new(PaintFlags.FilterBitmap | PaintFlags.AntiAlias);
    readonly Paint pixelFontFillPaint = new() { FilterBitmap = false, AntiAlias = false };
    readonly Paint pixelFontOutlinePaint = new() { FilterBitmap = false, AntiAlias = false };
    readonly Paint solidPaint = new() { AntiAlias = false };
    readonly Paint shimmerPaint = new(PaintFlags.AntiAlias);
    readonly Paint shadowPaint = new(PaintFlags.AntiAlias);

    readonly Rect srcRect = new();
    readonly RectF dstRect = new();
    readonly List<string> tipPool = new(TipCount);
    readonly Random rng = new();

    float targetProgress;
    float displayProgress;
    bool isIndeterminate = true;
    int tipIndex;
    float tipElapsed;
    string currentTip = string.Empty;
    long lastFrameUptimeMs;
    float animPhase;

    // Palette matched pixel-for-pixel to Stardew Valley's TitleButtons wooden frame
    static readonly Color ColorOutline = Color.Rgb(63, 15, 8);
    static readonly Color ColorWoodLight = Color.Rgb(255, 190, 101);
    static readonly Color ColorWoodMid = Color.Rgb(226, 122, 62);
    static readonly Color ColorWoodDark = Color.Rgb(150, 71, 58);
    static readonly Color ColorRivet = Color.Rgb(255, 224, 148);
    static readonly Color ColorTrackBg = Color.Rgb(42, 18, 12);
    static readonly Color ColorTrackShade = Color.Rgb(26, 10, 7);
    static readonly Color ColorFillTop = Color.Rgb(255, 240, 138);
    static readonly Color ColorFillMid = Color.Rgb(245, 183, 49);
    static readonly Color ColorFillBot = Color.Rgb(201, 115, 22);
    static readonly Color ColorFillTip = Color.Rgb(255, 252, 224);
    static readonly Color ColorTextFill = Color.Rgb(255, 244, 204);
    static readonly Color ColorTextStroke = Color.Rgb(48, 16, 8);

    public StardewLoadingOverlay(Context context) : base(context)
    {
        Clickable = true;
        Focusable = true;

        pixelFontFillPaint.SetColorFilter(new PorterDuffColorFilter(ColorTextFill, PorterDuff.Mode.SrcIn!));
        pixelFontOutlinePaint.SetColorFilter(new PorterDuffColorFilter(ColorTextStroke, PorterDuff.Mode.SrcIn!));
        shadowPaint.Color = Color.Argb(115, 16, 6, 4);

        LoadLocalizedTipPool();
        ResetTipRotation();

        try
        {
            var opts = new BitmapFactory.Options { InScaled = false };
            valleyBitmap = BitmapFactory.DecodeResource(context.Resources, Resource.Drawable.boot_valley, opts);
            logoBitmap = BitmapFactory.DecodeResource(context.Resources, Resource.Drawable.boot_logo, opts);
            fontBitmap = BitmapFactory.DecodeResource(context.Resources, Resource.Drawable.boot_font, opts);
            LoadPixelFontMetadata(context, ref fontBaseline);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SVVE] Failed to decode loading assets: {ex.Message}");
        }
    }

    void LoadPixelFontMetadata(Context context, ref int baseline)
    {
        try
        {
            using var stream = context.Assets?.Open("boot_font.json");
            if (stream is null)
                return;
            using var doc = JsonDocument.Parse(stream);
            var root = doc.RootElement;
            if (root.TryGetProperty("baseline", out var bTok) && bTok.TryGetInt32(out int parsedBaseline))
                baseline = parsedBaseline;
            if (root.TryGetProperty("glyphs", out var glyphsObj) && glyphsObj.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in glyphsObj.EnumerateObject())
                {
                    if (string.IsNullOrEmpty(prop.Name) || prop.Value.ValueKind != JsonValueKind.Array || prop.Value.GetArrayLength() < 7)
                        continue;
                    var arr = prop.Value;
                    fontGlyphs[prop.Name[0]] = new Glyph(
                        arr[0].GetInt32(), arr[1].GetInt32(),
                        arr[2].GetInt32(), arr[3].GetInt32(),
                        arr[4].GetInt32(), arr[5].GetInt32(),
                        arr[6].GetInt32());
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SVVE] Failed to load boot_font.json: {ex.Message}");
        }
    }

    void LoadLocalizedTipPool()
    {
        tipPool.Clear();
        for (int i = 1; i <= TipCount; i++)
        {
            string key = $"Loading.Tip.{i:D2}";
            string localized = L10nTool.T(key);
            if (!string.IsNullOrWhiteSpace(localized) && !string.Equals(localized, key, StringComparison.Ordinal))
                tipPool.Add(localized);
        }
        if (tipPool.Count == 0)
            tipPool.Add("Watering the parsnips...");
    }

    void ShuffleTips(string? avoidFirst = null)
    {
        for (int i = tipPool.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (tipPool[i], tipPool[j]) = (tipPool[j], tipPool[i]);
        }
        if (avoidFirst is not null && tipPool.Count > 1 && string.Equals(tipPool[0], avoidFirst, StringComparison.Ordinal))
            (tipPool[0], tipPool[1]) = (tipPool[1], tipPool[0]);
    }

    void ResetTipRotation()
    {
        if (tipPool.Count == 0)
            return;
        string? previous = string.IsNullOrEmpty(currentTip) ? null : currentTip;
        ShuffleTips(previous);
        tipIndex = 0;
        tipElapsed = 0f;
        currentTip = tipPool[0];
    }

    void AdvanceTip()
    {
        if (tipPool.Count <= 1)
            return;
        tipIndex++;
        if (tipIndex >= tipPool.Count)
        {
            ShuffleTips(currentTip);
            tipIndex = 0;
        }
        currentTip = tipPool[tipIndex];
    }

    public void SetProgressState(int value)
    {
        if (value < 0)
        {
            Visibility = ViewStates.Gone;
            isIndeterminate = false;
            targetProgress = 0f;
            displayProgress = 0f;
            lastFrameUptimeMs = 0;
            return;
        }

        bool wasGone = Visibility != ViewStates.Visible;
        Visibility = ViewStates.Visible;

        if (value == 0)
        {
            isIndeterminate = true;
            targetProgress = 0f;
            if (wasGone)
                displayProgress = 0f;
        }
        else
        {
            int clamped = Math.Clamp(value, 1, 100);
            isIndeterminate = false;
            targetProgress = clamped;
            if (wasGone || clamped < displayProgress - 10f)
                displayProgress = clamped;
        }

        if (wasGone)
        {
            lastFrameUptimeMs = SystemClock.UptimeMillis();
            ResetTipRotation();
        }

        PostInvalidateOnAnimation();
    }

    float MeasurePixelText(string text, float scale)
    {
        if (string.IsNullOrEmpty(text) || fontGlyphs.Count == 0)
            return 0f;
        fontGlyphs.TryGetValue(' ', out var space);
        float w = 0f;
        for (int i = 0; i < text.Length; i++)
        {
            if (!fontGlyphs.TryGetValue(text[i], out var g))
                g = space;
            w += g.Advance * scale;
        }
        return w;
    }

    void DrawPixelText(Canvas canvas, string text, float x, float baselineY, float scale, int alphaByte)
    {
        if (fontBitmap is not { IsRecycled: false } || fontGlyphs.Count == 0 || string.IsNullOrEmpty(text))
            return;

        pixelFontOutlinePaint.Alpha = alphaByte;
        pixelFontFillPaint.Alpha = alphaByte;

        fontGlyphs.TryGetValue(' ', out var space);
        float topY = baselineY - fontBaseline * scale;
        float outlineOffset = Math.Max(2f, MathF.Round(scale * 2.5f));

        // Pass 1: crisp Stardew-style dark brown pixel outline + drop shadow
        float cx = x;
        for (int i = 0; i < text.Length; i++)
        {
            if (!fontGlyphs.TryGetValue(text[i], out var g))
                g = space;
            if (g.W > 0 && g.H > 0)
            {
                srcRect.Set(g.X, g.Y, g.X + g.W, g.Y + g.H);
                float gx = cx + g.OffX * scale;
                float gy = topY + g.OffY * scale;
                float gw = g.W * scale;
                float gh = g.H * scale;

                dstRect.Set(gx - outlineOffset, gy, gx - outlineOffset + gw, gy + gh);
                canvas.DrawBitmap(fontBitmap, srcRect, dstRect, pixelFontOutlinePaint);
                dstRect.Set(gx + outlineOffset, gy, gx + outlineOffset + gw, gy + gh);
                canvas.DrawBitmap(fontBitmap, srcRect, dstRect, pixelFontOutlinePaint);
                dstRect.Set(gx, gy - outlineOffset, gx + gw, gy - outlineOffset + gh);
                canvas.DrawBitmap(fontBitmap, srcRect, dstRect, pixelFontOutlinePaint);
                dstRect.Set(gx, gy + outlineOffset, gx + gw, gy + outlineOffset + gh);
                canvas.DrawBitmap(fontBitmap, srcRect, dstRect, pixelFontOutlinePaint);
                dstRect.Set(gx + outlineOffset, gy + outlineOffset, gx + outlineOffset + gw, gy + outlineOffset + gh);
                canvas.DrawBitmap(fontBitmap, srcRect, dstRect, pixelFontOutlinePaint);
            }
            cx += g.Advance * scale;
        }

        // Pass 2: crisp cream-gold pixel foreground
        cx = x;
        for (int i = 0; i < text.Length; i++)
        {
            if (!fontGlyphs.TryGetValue(text[i], out var g))
                g = space;
            if (g.W > 0 && g.H > 0)
            {
                srcRect.Set(g.X, g.Y, g.X + g.W, g.Y + g.H);
                float gx = cx + g.OffX * scale;
                float gy = topY + g.OffY * scale;
                dstRect.Set(gx, gy, gx + g.W * scale, gy + g.H * scale);
                canvas.DrawBitmap(fontBitmap, srcRect, dstRect, pixelFontFillPaint);
            }
            cx += g.Advance * scale;
        }
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);

        int w = Width;
        int h = Height;
        if (w <= 0 || h <= 0)
            return;

        long nowMs = SystemClock.UptimeMillis();
        float dt = lastFrameUptimeMs == 0 ? 0.016f : Math.Clamp((nowMs - lastFrameUptimeMs) / 1000f, 0.001f, 0.05f);
        lastFrameUptimeMs = nowMs;
        animPhase = (animPhase + dt) % 1000f;

        // Rotate cozy Stardew flavor tips continuously
        tipElapsed += dt;
        if (tipElapsed >= TipIntervalSeconds)
        {
            tipElapsed -= TipIntervalSeconds;
            AdvanceTip();
        }

        if (!isIndeterminate)
        {
            float diff = targetProgress - displayProgress;
            if (MathF.Abs(diff) < 0.08f)
                displayProgress = targetProgress;
            else
                displayProgress += diff * Math.Min(1f, dt * 8.5f);
        }

        float dp = Resources?.DisplayMetrics?.Density ?? 2f;

        // 1. Starry valley backdrop: bottom-aligned center-crop so mountains stay anchored and never stretch
        if (valleyBitmap is { IsRecycled: false })
        {
            float scale = Math.Max((float)w / valleyBitmap.Width, (float)h / valleyBitmap.Height);
            float drawW = valleyBitmap.Width * scale;
            float drawH = valleyBitmap.Height * scale;
            float left = (w - drawW) * 0.5f;
            float top = h - drawH;
            srcRect.Set(0, 0, valleyBitmap.Width, valleyBitmap.Height);
            dstRect.Set(left, top, left + drawW, top + drawH);
            canvas.DrawBitmap(valleyBitmap, srcRect, dstRect, bitmapPaint);
        }
        else
        {
            canvas.DrawColor(Color.Rgb(18, 42, 102));
        }

        // 2. Crisp unstretched wooden STARDEW VALLEY logo centered in the sky above the mountains
        if (logoBitmap is { IsRecycled: false })
        {
            float logoW = Math.Min(w * 0.44f, h * 0.72f);
            float logoH = logoW * logoBitmap.Height / logoBitmap.Width;
            float logoLeft = (w - logoW) * 0.5f;
            float logoTop = h * 0.37f - logoH * 0.5f;
            srcRect.Set(0, 0, logoBitmap.Width, logoBitmap.Height);
            dstRect.Set(logoLeft, logoTop, logoLeft + logoW, logoTop + logoH);
            canvas.DrawBitmap(logoBitmap, srcRect, dstRect, bitmapPaint);
        }

        // 3. Stardew-themed pixel-art wooden progress bar anchored bottom-center
        float px = Math.Max(2f, MathF.Round(dp * 1.5f));
        float barW = Math.Clamp(w * 0.58f, 260f * dp, 560f * dp);
        float barH = MathF.Round(24f * dp / px) * px;
        float barLeft = MathF.Round((w - barW) * 0.5f);
        float barBottom = MathF.Round(h - 24f * dp);
        float barTop = barBottom - barH;
        float barRight = barLeft + barW;

        DrawWoodenProgressBar(canvas, barLeft, barTop, barRight, barBottom, px);

        // 4. Top-right rotating cozy Stardew message + top-left percentage in native Stardew pixel font
        float fontScale = Math.Clamp(dp * 0.55f, 0.75f, 2.2f);
        float labelBaselineY = barTop - 10f * dp;

        if (!string.IsNullOrEmpty(currentTip))
        {
            float tipAlpha = 1f;
            if (tipElapsed < TipFadeSeconds)
                tipAlpha = tipElapsed / TipFadeSeconds;
            else if (tipElapsed > TipIntervalSeconds - TipFadeSeconds)
                tipAlpha = Math.Max(0f, (TipIntervalSeconds - tipElapsed) / TipFadeSeconds);

            int alphaByte = Math.Clamp((int)MathF.Round(tipAlpha * 255f), 0, 255);
            float maxStatusW = barW * 0.82f;
            float tipW = MeasurePixelText(currentTip, fontScale);
            float drawScale = tipW > maxStatusW && tipW > 0f ? fontScale * (maxStatusW / tipW) : fontScale;
            float drawW = tipW > maxStatusW ? maxStatusW : tipW;

            DrawPixelText(canvas, currentTip, barRight - px - drawW, labelBaselineY, drawScale, alphaByte);
        }

        if (!isIndeterminate && displayProgress >= 1f)
        {
            string pctText = $"{Math.Clamp((int)MathF.Round(displayProgress), 1, 100)}%";
            DrawPixelText(canvas, pctText, barLeft + px, labelBaselineY, fontScale, 255);
        }

        if (Visibility == ViewStates.Visible)
            PostInvalidateOnAnimation();
    }

    void DrawWoodenProgressBar(Canvas canvas, float l, float t, float r, float b, float px)
    {
        // Soft drop shadow beneath the wooden frame
        canvas.DrawRect(l + px, t + px * 2f, r + px, b + px * 2f, shadowPaint);

        // Notched pixel-art outer dark brown border (#3F0F08)
        solidPaint.Color = ColorOutline;
        canvas.DrawRect(l + px, t, r - px, b, solidPaint);
        canvas.DrawRect(l, t + px, r, b - px, solidPaint);

        // Wooden frame body (inset by 1 pixel unit)
        float wl = l + px;
        float wt = t + px;
        float wr = r - px;
        float wb = b - px;

        solidPaint.Color = ColorWoodMid;
        canvas.DrawRect(wl, wt, wr, wb, solidPaint);

        // Top bevel highlight & bottom/side bevel shade
        solidPaint.Color = ColorWoodLight;
        canvas.DrawRect(wl + px, wt, wr - px, wt + px, solidPaint);
        solidPaint.Color = ColorWoodDark;
        canvas.DrawRect(wl, wb - px, wr, wb, solidPaint);
        canvas.DrawRect(wl, wt, wl + px, wb, solidPaint);
        canvas.DrawRect(wr - px, wt, wr, wb, solidPaint);

        // Four corner rivets like Stardew Valley wooden signs
        solidPaint.Color = ColorRivet;
        canvas.DrawRect(wl + px, wt + px, wl + px * 2f, wt + px * 2f, solidPaint);
        canvas.DrawRect(wr - px * 2f, wt + px, wr - px, wt + px * 2f, solidPaint);
        canvas.DrawRect(wl + px, wb - px * 2f, wl + px * 2f, wb - px, solidPaint);
        canvas.DrawRect(wr - px * 2f, wb - px * 2f, wr - px, wb - px, solidPaint);

        // Inner dark outline around the track
        float il = l + px * 3f;
        float it = t + px * 3f;
        float ir = r - px * 3f;
        float ib = b - px * 3f;
        solidPaint.Color = ColorOutline;
        canvas.DrawRect(il - px, it - px, ir + px, ib + px, solidPaint);

        // Recessed dark wood track
        solidPaint.Color = ColorTrackBg;
        canvas.DrawRect(il, it, ir, ib, solidPaint);
        solidPaint.Color = ColorTrackShade;
        canvas.DrawRect(il, it, ir, it + px, solidPaint);

        float trackW = ir - il;
        float trackH = ib - it;
        if (trackW <= 0 || trackH <= 0)
            return;

        // Compute fill span
        float fillL = il;
        float fillR = il;
        if (isIndeterminate)
        {
            float segW = trackW * 0.28f;
            float cycle = (animPhase * 0.75f) % 2f;
            float pos = cycle <= 1f ? cycle : 2f - cycle;
            pos = pos * pos * (3f - 2f * pos);
            fillL = il + pos * (trackW - segW);
            fillR = fillL + segW;
        }
        else
        {
            float frac = Math.Clamp(displayProgress / 100f, 0f, 1f);
            fillR = il + trackW * frac;
        }

        if (fillR - fillL < px)
            return;

        // 3-tone golden honey fill (stands out crisply against green mountains & matches logo wood)
        float topBand = Math.Max(px, MathF.Round(trackH * 0.24f));
        float botBand = Math.Max(px, MathF.Round(trackH * 0.24f));

        solidPaint.Color = ColorFillMid;
        canvas.DrawRect(fillL, it, fillR, ib, solidPaint);

        solidPaint.Color = ColorFillTop;
        canvas.DrawRect(fillL, it, fillR, it + topBand, solidPaint);

        solidPaint.Color = ColorFillBot;
        canvas.DrawRect(fillL, ib - botBand, fillR, ib, solidPaint);

        // Subtle moving shimmer highlight inside the filled portion
        float shimmerSpan = Math.Max(trackW * 0.16f, 32f);
        float shimmerPos = ((animPhase * 0.65f) % 1.4f) - 0.2f;
        float sx0 = il + shimmerPos * trackW;
        float sx1 = sx0 + shimmerSpan;
        float clippedL = Math.Max(fillL, sx0);
        float clippedR = Math.Min(fillR, sx1);
        if (clippedR > clippedL)
        {
            using var shader = new LinearGradient(
                sx0, it, sx1, it,
                new int[] { Color.Argb(0, 255, 255, 230), Color.Argb(95, 255, 255, 230), Color.Argb(0, 255, 255, 230) },
                new float[] { 0f, 0.5f, 1f },
                Shader.TileMode.Clamp!);
            shimmerPaint.SetShader(shader);
            canvas.DrawRect(clippedL, it, clippedR, ib, shimmerPaint);
            shimmerPaint.SetShader(null);
        }

        // Crisp bright leading edge pixel on determinate fill
        if (!isIndeterminate && fillR < ir - px)
        {
            solidPaint.Color = ColorFillTip;
            canvas.DrawRect(fillR - px, it, fillR, ib, solidPaint);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            valleyBitmap?.Dispose();
            logoBitmap?.Dispose();
            fontBitmap?.Dispose();
        }
        base.Dispose(disposing);
    }
}
