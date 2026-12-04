using System.Numerics;
using ORBAIM.Core;

namespace ORBAIM.Overlay;

/// <summary>
/// Zero-allocation anti-aliased premultiplied-BGRA software rasterizer for CrosshairSettings.
/// Ensures the Windows transparent layered overlay renders the exact Crosshair Studio geometry.
/// </summary>
public static class CrosshairRasterizer
{
    public const int DefaultCanvasSize = 256;

    public static void Rasterize(
        Span<uint> bgraPixels,
        int width,
        int height,
        CrosshairSettings cfg,
        float dpiScale = 1.0f,
        float dynamicExtraGap = 0f)
    {
        bgraPixels.Clear();
        if (!cfg.Enabled || cfg.Opacity <= 0.01f) return;

        float scale = Math.Clamp(cfg.Scale, 0.35f, 3.0f) * Math.Clamp(dpiScale, 0.75f, 3.0f);
        float alphaMaster = Math.Clamp(cfg.Opacity, 0.05f, 1.0f);
        float outlineAlphaMaster = cfg.OutlineEnabled ? Math.Clamp(cfg.OutlineOpacity, 0.1f, 1.0f) * alphaMaster : 0f;
        float outlineThick = cfg.OutlineEnabled ? Math.Clamp(cfg.OutlineThickness, 0.5f, 3.5f) * Math.Clamp(dpiScale, 0.75f, 2.0f) : 0f;

        float cx = width * 0.5f + cfg.OffsetX * dpiScale;
        float cy = height * 0.5f + cfg.OffsetY * dpiScale;

        Vector4 barVec = ColorUtils.FromHex(cfg.BarColor, alphaMaster);
        Vector4 dotVec = ColorUtils.FromHex(cfg.DotColor, alphaMaster);

        float gap = (cfg.BarGap + (cfg.DynamicMode ? dynamicExtraGap : 0f)) * scale;
        float len = MathF.Max(1f, cfg.BarLength * scale);
        float thick = MathF.Max(1f, cfg.BarThickness * scale);
        float halfT = thick * 0.5f;

        string shape = string.IsNullOrWhiteSpace(cfg.Shape) ? "Classic" : cfg.Shape;

        bool drawCircle = cfg.CircleEnabled || string.Equals(shape, "Circle", StringComparison.OrdinalIgnoreCase);
        bool drawBars = cfg.BarsEnabled && !string.Equals(shape, "Dot", StringComparison.OrdinalIgnoreCase);

        // 1. Optional Outer Circle
        if (drawCircle)
        {
            float radius = MathF.Max(3f, cfg.CircleSize * scale);
            float ringHalf = MathF.Max(0.6f, cfg.CircleThickness * 0.5f * scale);
            if (cfg.OutlineEnabled)
            {
                DrawRing(bgraPixels, width, height, cx, cy, radius, ringHalf + outlineThick, 0f, 0f, 0f, outlineAlphaMaster);
            }
            DrawRing(bgraPixels, width, height, cx, cy, radius, ringHalf, barVec.X, barVec.Y, barVec.Z, barVec.W);
        }

        // 2. Shape-specific Geometry
        if (string.Equals(shape, "Square", StringComparison.OrdinalIgnoreCase) && drawBars)
        {
            float boxR = gap + len * 0.75f;
            float strokeHalf = halfT;
            if (cfg.HorizontalLinesEnabled)
            {
                DrawOutlinedRect(bgraPixels, width, height, cx - boxR, cy - boxR - strokeHalf, cx + boxR, cy - boxR + strokeHalf, cfg.OutlineEnabled, outlineThick, outlineAlphaMaster, barVec);
                DrawOutlinedRect(bgraPixels, width, height, cx - boxR, cy + boxR - strokeHalf, cx + boxR, cy + boxR + strokeHalf, cfg.OutlineEnabled, outlineThick, outlineAlphaMaster, barVec);
            }
            if (cfg.VerticalLinesEnabled)
            {
                DrawOutlinedRect(bgraPixels, width, height, cx - boxR - strokeHalf, cy - boxR, cx - boxR + strokeHalf, cy + boxR, cfg.OutlineEnabled, outlineThick, outlineAlphaMaster, barVec);
                DrawOutlinedRect(bgraPixels, width, height, cx + boxR - strokeHalf, cy - boxR, cx + boxR + strokeHalf, cy + boxR, cfg.OutlineEnabled, outlineThick, outlineAlphaMaster, barVec);
            }
        }
        else if (string.Equals(shape, "Chevron", StringComparison.OrdinalIgnoreCase) && drawBars)
        {
            float span = MathF.Max(4f, (gap + len) * 0.9f);
            float apexY = cy + gap * 0.45f;
            float legBottomY = apexY + span * 0.85f;

            if (cfg.OutlineEnabled)
            {
                DrawCapsule(bgraPixels, width, height, cx - span, legBottomY, cx, apexY, halfT + outlineThick, 0f, 0f, 0f, outlineAlphaMaster);
                DrawCapsule(bgraPixels, width, height, cx, apexY, cx + span, legBottomY, halfT + outlineThick, 0f, 0f, 0f, outlineAlphaMaster);
            }
            DrawCapsule(bgraPixels, width, height, cx - span, legBottomY, cx, apexY, halfT, barVec.X, barVec.Y, barVec.Z, barVec.W);
            DrawCapsule(bgraPixels, width, height, cx, apexY, cx + span, legBottomY, halfT, barVec.X, barVec.Y, barVec.Z, barVec.W);
        }
        else if (drawBars)
        {
            bool isTShape = string.Equals(shape, "T-Shape", StringComparison.OrdinalIgnoreCase);

            if (cfg.VerticalLinesEnabled)
            {
                if (!isTShape)
                    DrawOutlinedRect(bgraPixels, width, height, cx - halfT, cy - gap - len, cx + halfT, cy - gap, cfg.OutlineEnabled, outlineThick, outlineAlphaMaster, barVec);
                DrawOutlinedRect(bgraPixels, width, height, cx - halfT, cy + gap, cx + halfT, cy + gap + len, cfg.OutlineEnabled, outlineThick, outlineAlphaMaster, barVec);
            }

            if (cfg.HorizontalLinesEnabled)
            {
                DrawOutlinedRect(bgraPixels, width, height, cx - gap - len, cy - halfT, cx - gap, cy + halfT, cfg.OutlineEnabled, outlineThick, outlineAlphaMaster, barVec);
                DrawOutlinedRect(bgraPixels, width, height, cx + gap, cy - halfT, cx + gap + len, cy + halfT, cfg.OutlineEnabled, outlineThick, outlineAlphaMaster, barVec);
            }
        }

        // 3. Center Precision Dot
        bool drawDot = cfg.DotEnabled || string.Equals(shape, "Dot", StringComparison.OrdinalIgnoreCase);
        if (drawDot)
        {
            float r = MathF.Max(1.1f, (cfg.DotSize * 0.5f) * scale);
            if (cfg.OutlineEnabled)
                DrawDisc(bgraPixels, width, height, cx, cy, r + outlineThick, 0f, 0f, 0f, outlineAlphaMaster);
            DrawDisc(bgraPixels, width, height, cx, cy, r, dotVec.X, dotVec.Y, dotVec.Z, dotVec.W);
        }
    }

    private static void DrawOutlinedRect(
        Span<uint> buf,
        int w,
        int h,
        float x0,
        float y0,
        float x1,
        float y1,
        bool outlineEnabled,
        float outlineThick,
        float outlineAlpha,
        Vector4 fillColor)
    {
        if (outlineEnabled)
            DrawRect(buf, w, h, x0 - outlineThick, y0 - outlineThick, x1 + outlineThick, y1 + outlineThick, 0f, 0f, 0f, outlineAlpha);
        DrawRect(buf, w, h, x0, y0, x1, y1, fillColor.X, fillColor.Y, fillColor.Z, fillColor.W);
    }

    private static void DrawDisc(Span<uint> buf, int w, int h, float cx, float cy, float radius, float r, float g, float b, float a)
    {
        int x0 = Math.Max(0, (int)MathF.Floor(cx - radius - 1.5f));
        int x1 = Math.Min(w - 1, (int)MathF.Ceiling(cx + radius + 1.5f));
        int y0 = Math.Max(0, (int)MathF.Floor(cy - radius - 1.5f));
        int y1 = Math.Min(h - 1, (int)MathF.Ceiling(cy + radius + 1.5f));

        for (int y = y0; y <= y1; y++)
        {
            float dy = (y + 0.5f) - cy;
            for (int x = x0; x <= x1; x++)
            {
                float dx = (x + 0.5f) - cx;
                float dist = MathF.Sqrt(dx * dx + dy * dy) - radius;
                float cov = Math.Clamp(0.5f - dist, 0f, 1f);
                if (cov > 0.001f)
                    BlendPixel(ref buf[y * w + x], r, g, b, a * cov);
            }
        }
    }

    private static void DrawRing(Span<uint> buf, int w, int h, float cx, float cy, float radius, float halfThickness, float r, float g, float b, float a)
    {
        float outer = radius + halfThickness + 1.5f;
        int x0 = Math.Max(0, (int)MathF.Floor(cx - outer));
        int x1 = Math.Min(w - 1, (int)MathF.Ceiling(cx + outer));
        int y0 = Math.Max(0, (int)MathF.Floor(cy - outer));
        int y1 = Math.Min(h - 1, (int)MathF.Ceiling(cy + outer));

        for (int y = y0; y <= y1; y++)
        {
            float dy = (y + 0.5f) - cy;
            for (int x = x0; x <= x1; x++)
            {
                float dx = (x + 0.5f) - cx;
                float dist = MathF.Abs(MathF.Sqrt(dx * dx + dy * dy) - radius) - halfThickness;
                float cov = Math.Clamp(0.5f - dist, 0f, 1f);
                if (cov > 0.001f)
                    BlendPixel(ref buf[y * w + x], r, g, b, a * cov);
            }
        }
    }

    private static void DrawRect(Span<uint> buf, int w, int h, float minX, float minY, float maxX, float maxY, float r, float g, float b, float a)
    {
        int x0 = Math.Max(0, (int)MathF.Floor(minX - 1f));
        int x1 = Math.Min(w - 1, (int)MathF.Ceiling(maxX + 1f));
        int y0 = Math.Max(0, (int)MathF.Floor(minY - 1f));
        int y1 = Math.Min(h - 1, (int)MathF.Ceiling(maxY + 1f));

        for (int y = y0; y <= y1; y++)
        {
            float py = y + 0.5f;
            float covY = Math.Clamp(MathF.Min(py - minY + 0.5f, maxY - py + 0.5f), 0f, 1f);
            if (covY <= 0.001f) continue;

            for (int x = x0; x <= x1; x++)
            {
                float px = x + 0.5f;
                float covX = Math.Clamp(MathF.Min(px - minX + 0.5f, maxX - px + 0.5f), 0f, 1f);
                float cov = covX * covY;
                if (cov > 0.001f)
                    BlendPixel(ref buf[y * w + x], r, g, b, a * cov);
            }
        }
    }

    private static void DrawCapsule(Span<uint> buf, int w, int h, float ax, float ay, float bx, float by, float radius, float r, float g, float b, float a)
    {
        int x0 = Math.Max(0, (int)MathF.Floor(MathF.Min(ax, bx) - radius - 1.5f));
        int x1 = Math.Min(w - 1, (int)MathF.Ceiling(MathF.Max(ax, bx) + radius + 1.5f));
        int y0 = Math.Max(0, (int)MathF.Floor(MathF.Min(ay, by) - radius - 1.5f));
        int y1 = Math.Min(h - 1, (int)MathF.Ceiling(MathF.Max(ay, by) + radius + 1.5f));

        float abx = bx - ax;
        float aby = by - ay;
        float abLenSq = MathF.Max(0.0001f, abx * abx + aby * aby);

        for (int y = y0; y <= y1; y++)
        {
            float py = y + 0.5f;
            for (int x = x0; x <= x1; x++)
            {
                float px = x + 0.5f;
                float apx = px - ax;
                float apy = py - ay;
                float t = Math.Clamp((apx * abx + apy * aby) / abLenSq, 0f, 1f);
                float dx = apx - abx * t;
                float dy = apy - aby * t;
                float dist = MathF.Sqrt(dx * dx + dy * dy) - radius;
                float cov = Math.Clamp(0.5f - dist, 0f, 1f);
                if (cov > 0.001f)
                    BlendPixel(ref buf[y * w + x], r, g, b, a * cov);
            }
        }
    }

    private static void BlendPixel(ref uint dstPacked, float sr, float sg, float sb, float sa)
    {
        if (sa <= 0.001f) return;

        float srcPa = sa;
        float srcPr = sr * sa;
        float srcPg = sg * sa;
        float srcPb = sb * sa;

        uint d = dstPacked;
        float da = ((d >> 24) & 0xFF) / 255f;
        float dr = ((d >> 16) & 0xFF) / 255f;
        float dg = ((d >> 8) & 0xFF) / 255f;
        float db = (d & 0xFF) / 255f;

        float invSa = 1f - srcPa;
        float outA = Math.Clamp(srcPa + da * invSa, 0f, 1f);
        float outR = Math.Clamp(srcPr + dr * invSa, 0f, outA);
        float outG = Math.Clamp(srcPg + dg * invSa, 0f, outA);
        float outB = Math.Clamp(srcPb + db * invSa, 0f, outA);

        uint ia = (uint)MathF.Round(outA * 255f);
        uint ir = (uint)MathF.Round(outR * 255f);
        uint ig = (uint)MathF.Round(outG * 255f);
        uint ib = (uint)MathF.Round(outB * 255f);
        dstPacked = (ia << 24) | (ir << 16) | (ig << 8) | ib;
    }
}
