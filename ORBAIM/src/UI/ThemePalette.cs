using System.Numerics;
using ImGuiNET;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Scenarios;

namespace ORBAIM.UI;

public static class ThemePalette
{
    private static readonly Dictionary<string, float> HoverWeights = new(StringComparer.Ordinal);
    private static IntPtr _rankBadgeAtlasTex;
    private static RankBadgeAtlasHeader _rankBadgeAtlasHeader;

    public const float SpaceXs = 8f;
    public const float SpaceSm = 12f;
    public const float SpaceMd = 16f;
    public const float SpaceLg = 24f;

    public static readonly Vector2 PagePadding = new(SpaceLg, SpaceLg);
    public static readonly Vector2 DefaultWindowPadding = new(SpaceMd, SpaceMd);

    public static readonly Vector4 BgApp = new(0.027f, 0.035f, 0.055f, 1f);        // #07090E
    public static readonly Vector4 BgSidebar = new(0.039f, 0.051f, 0.078f, 1f);    // #0A0D14
    public static readonly Vector4 BgCard = new(0.055f, 0.075f, 0.114f, 1f);       // #0E131D
    public static readonly Vector4 BgNested = new(0.075f, 0.098f, 0.149f, 1f);     // #131926
    public static readonly Vector4 BgElevated = new(0.094f, 0.125f, 0.196f, 1f);   // #182032
    public static readonly Vector4 Border = new(0.114f, 0.149f, 0.220f, 1f);       // #1D2638
    public static readonly Vector4 BorderSubtle = new(0.157f, 0.204f, 0.302f, 0.7f);
    public static readonly Vector4 TextPrimary = new(0.953f, 0.965f, 0.984f, 1f);  // #F3F6FB
    public static readonly Vector4 TextSecondary = new(0.592f, 0.651f, 0.741f, 1f); // #97A6BD
    public static readonly Vector4 TextMuted = new(0.388f, 0.451f, 0.549f, 1f);    // #63738C

    public static readonly Vector4 Emerald = new(0.180f, 0.835f, 0.608f, 1f);
    public static readonly Vector4 Amber = new(0.980f, 0.784f, 0.275f, 1f);
    public static readonly Vector4 Rose = new(0.976f, 0.412f, 0.506f, 1f);
    public static readonly Vector4 Sky = new(0.220f, 0.741f, 0.973f, 1f);         // #38BDF8 Electric Blue

    public static float SmoothWeight(string key, bool targetActive, float deltaSeconds, float speed = 15f)
    {
        float cur = HoverWeights.GetValueOrDefault(key, targetActive ? 1f : 0f);
        float target = targetActive ? 1f : 0f;
        float alpha = 1f - MathF.Exp(-MathF.Max(1f, speed) * Math.Clamp(deltaSeconds, 0.0005f, 0.1f));
        float next = cur + (target - cur) * alpha;
        HoverWeights[key] = next;
        return next;
    }

    public static Vector4 LerpColor(Vector4 a, Vector4 b, float t)
        => a + (b - a) * Math.Clamp(t, 0f, 1f);

    public static Vector4 AccentPrimary(string preset) => preset switch
    {
        "Blue" => new Vector4(0.145f, 0.388f, 0.922f, 1f),    // #2563EB
        "Violet" => new Vector4(0.486f, 0.227f, 0.929f, 1f),  // #7C3AED
        _ => new Vector4(0.357f, 0.290f, 0.969f, 1f)          // #5B4AF7
    };

    public static Vector4 AccentSoft(string preset) => preset switch
    {
        "Blue" => new Vector4(0.376f, 0.647f, 0.980f, 1f),
        "Violet" => new Vector4(0.655f, 0.545f, 0.980f, 1f),
        _ => new Vector4(0.545f, 0.580f, 0.996f, 1f)          // #8B94FE
    };

    public static Vector4 AccentSecondary(string preset) => preset switch
    {
        "Blue" => new Vector4(0.545f, 0.361f, 0.965f, 1f),    // Purple partner
        "Violet" => Sky,
        _ => Sky                                              // Electric Cyan-Blue partner
    };

    public static Vector4 DifficultyColor(string difficulty) => difficulty switch
    {
        "Beginner" => Emerald,
        "Standard" => Sky,
        "Hard" => Amber,
        "Master" => Rose,
        _ => new Vector4(0.655f, 0.545f, 0.980f, 1f)
    };

    public static void ApplyStyle(string accentPreset)
    {
        var style = ImGui.GetStyle();
        style.WindowPadding = DefaultWindowPadding;
        style.FramePadding = new Vector2(12f, 7f);
        style.CellPadding = new Vector2(10f, 8f);
        style.ItemSpacing = new Vector2(10f, 8f);
        style.ItemInnerSpacing = new Vector2(8f, 6f);
        style.WindowRounding = 8f;
        style.ChildRounding = 8f;
        style.FrameRounding = 6f;
        style.PopupRounding = 7f;
        style.ScrollbarRounding = 4f;
        style.GrabRounding = 4f;
        style.TabRounding = 6f;
        style.WindowBorderSize = 1f;
        style.ChildBorderSize = 1f;
        style.FrameBorderSize = 1f;
        style.ScrollbarSize = 8f;

        var accent = AccentPrimary(accentPreset);
        var accentSoft = AccentSoft(accentPreset);
        var accentHover = new Vector4(MathF.Min(1f, accent.X + 0.09f), MathF.Min(1f, accent.Y + 0.09f), MathF.Min(1f, accent.Z + 0.09f), 1f);

        var c = style.Colors;
        c[(int)ImGuiCol.Text] = TextPrimary;
        c[(int)ImGuiCol.TextDisabled] = TextMuted;
        c[(int)ImGuiCol.WindowBg] = BgApp;
        c[(int)ImGuiCol.ChildBg] = BgCard;
        c[(int)ImGuiCol.PopupBg] = BgNested;
        c[(int)ImGuiCol.Border] = Border;
        c[(int)ImGuiCol.BorderShadow] = new Vector4(0, 0, 0, 0);
        c[(int)ImGuiCol.FrameBg] = BgNested;
        c[(int)ImGuiCol.FrameBgHovered] = new Vector4(0.118f, 0.153f, 0.231f, 1f);
        c[(int)ImGuiCol.FrameBgActive] = new Vector4(0.145f, 0.192f, 0.294f, 1f);
        c[(int)ImGuiCol.TitleBg] = BgSidebar;
        c[(int)ImGuiCol.TitleBgActive] = BgSidebar;
        c[(int)ImGuiCol.ScrollbarBg] = new Vector4(BgApp.X, BgApp.Y, BgApp.Z, 0.55f);
        c[(int)ImGuiCol.ScrollbarGrab] = new Vector4(0.20f, 0.26f, 0.37f, 0.90f);
        c[(int)ImGuiCol.ScrollbarGrabHovered] = new Vector4(0.28f, 0.36f, 0.50f, 1f);
        c[(int)ImGuiCol.ScrollbarGrabActive] = accent;
        c[(int)ImGuiCol.CheckMark] = accentSoft;
        c[(int)ImGuiCol.SliderGrab] = accent;
        c[(int)ImGuiCol.SliderGrabActive] = accentHover;
        c[(int)ImGuiCol.Button] = BgElevated;
        c[(int)ImGuiCol.ButtonHovered] = new Vector4(0.137f, 0.180f, 0.278f, 1f);
        c[(int)ImGuiCol.ButtonActive] = accent;
        c[(int)ImGuiCol.Header] = new Vector4(accent.X, accent.Y, accent.Z, 0.24f);
        c[(int)ImGuiCol.HeaderHovered] = new Vector4(accent.X, accent.Y, accent.Z, 0.35f);
        c[(int)ImGuiCol.HeaderActive] = new Vector4(accent.X, accent.Y, accent.Z, 0.48f);
        c[(int)ImGuiCol.Separator] = Border;
        c[(int)ImGuiCol.SeparatorHovered] = accent;
        c[(int)ImGuiCol.SeparatorActive] = accent;
        c[(int)ImGuiCol.TableHeaderBg] = BgNested;
        c[(int)ImGuiCol.TableBorderStrong] = Border;
        c[(int)ImGuiCol.TableBorderLight] = new Vector4(Border.X, Border.Y, Border.Z, 0.65f);
        c[(int)ImGuiCol.TableRowBg] = new Vector4(0, 0, 0, 0);
        c[(int)ImGuiCol.TableRowBgAlt] = new Vector4(0.068f, 0.090f, 0.138f, 0.50f);
        c[(int)ImGuiCol.Tab] = BgNested;
        c[(int)ImGuiCol.TabHovered] = accentHover;
        c[(int)ImGuiCol.TabSelected] = accent;
        c[(int)ImGuiCol.NavHighlight] = new Vector4(accent.X, accent.Y, accent.Z, 0.40f);
        c[(int)ImGuiCol.NavWindowingHighlight] = new Vector4(accentSoft.X, accentSoft.Y, accentSoft.Z, 0.35f);
    }

    public static void TextColored(Vector4 color, string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    public static void TextWrappedColored(Vector4 color, string text, float wrapWidth = 0f)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.PushTextWrapPos(wrapWidth);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.PopStyleColor();
    }

    public static string TrimToWidth(string text, float maxWidth)
    {
        if (string.IsNullOrEmpty(text) || maxWidth <= 12f)
            return string.Empty;

        if (ImGui.CalcTextSize(text).X <= maxWidth)
            return text;

        const string ellipsis = "…";
        float ellW = ImGui.CalcTextSize(ellipsis).X;
        int lo = 0;
        int hi = text.Length;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            string slice = text[..mid];
            if (ImGui.CalcTextSize(slice).X + ellW <= maxWidth)
                lo = mid;
            else
                hi = mid - 1;
        }
        return lo > 0 ? string.Concat(text.AsSpan(0, lo).TrimEnd(), ellipsis) : ellipsis;
    }

    public static void DrawPageHeader(ImGuiController imgui, string title, string subtitle, float rightReservedWidth = 0f)
    {
        float availW = ImGui.GetContentRegionAvail().X;
        float wrapW = rightReservedWidth > 0f
            ? MathF.Max(240f, availW - rightReservedWidth - SpaceMd)
            : 0f;

        ImGui.BeginGroup();
        ImGui.PushFont(imgui.HeadingFont);
        ImGui.TextUnformatted(title);
        ImGui.PopFont();
        if (!string.IsNullOrEmpty(subtitle))
        {
            TextWrappedColored(TextSecondary, subtitle, wrapW > 0f ? ImGui.GetCursorPosX() + wrapW : 0f);
        }
        ImGui.EndGroup();
    }

    public static void DrawSectionHeading(ImGuiController imgui, string title, Vector4? color = null)
    {
        ImGui.PushFont(imgui.HeadingFont);
        if (color.HasValue)
            TextColored(color.Value, title);
        else
            ImGui.TextUnformatted(title);
        ImGui.PopFont();
    }

    public static bool PrimaryButton(string label, string accentPreset, Vector2 size = default)
    {
        var accent = AccentPrimary(accentPreset);
        var hover = new Vector4(MathF.Min(1f, accent.X + 0.09f), MathF.Min(1f, accent.Y + 0.09f), MathF.Min(1f, accent.Z + 0.09f), 1f);
        var active = new Vector4(MathF.Max(0f, accent.X - 0.06f), MathF.Max(0f, accent.Y - 0.06f), MathF.Max(0f, accent.Z - 0.06f), 1f);
        var border = new Vector4(MathF.Min(1f, accent.X + 0.24f), MathF.Min(1f, accent.Y + 0.24f), MathF.Min(1f, accent.Z + 0.24f), 0.7f);
        ImGui.PushStyleColor(ImGuiCol.Button, accent);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, hover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, active);
        ImGui.PushStyleColor(ImGuiCol.Border, border);
        bool clicked = ImGui.Button(label, size);
        ImGui.PopStyleColor(4);
        return clicked;
    }

    public static bool SecondaryButton(string label, Vector2 size = default)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, BgElevated);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.145f, 0.192f, 0.294f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.180f, 0.235f, 0.353f, 1f));
        ImGui.PushStyleColor(ImGuiCol.Border, BorderSubtle);
        bool clicked = ImGui.Button(label, size);
        ImGui.PopStyleColor(4);
        return clicked;
    }

    public static void DrawTopAccentStripe(ImDrawListPtr dl, Vector2 cardMin, float cardWidth, Vector4 color, float thickness = 2f)
    {
        float inset = cardWidth > 28f ? 6f : 1f;
        dl.AddRectFilled(
            new Vector2(cardMin.X + inset, cardMin.Y + 1f),
            new Vector2(cardMin.X + cardWidth - inset, cardMin.Y + 1f + thickness),
            ImGui.GetColorU32(color),
            thickness * 0.5f);
    }

    public static void DrawBrandEmblem(ImDrawListPtr dl, Vector2 center, float radius, string accentPreset)
    {
        var accent = AccentPrimary(accentPreset);
        var soft = AccentSoft(accentPreset);
        var secondary = AccentSecondary(accentPreset);
        uint bgCol = ImGui.GetColorU32(new Vector4(0.035f, 0.045f, 0.082f, 1f));
        uint ringCol = ImGui.GetColorU32(soft);
        uint orbCol = ImGui.GetColorU32(accent);
        uint specCol = ImGui.GetColorU32(new Vector4(0.92f, 0.96f, 1f, 0.9f));
        uint tickCol = ImGui.GetColorU32(secondary);

        dl.AddCircleFilled(center, radius, bgCol, 24);
        dl.AddCircleFilled(center, radius * 0.52f, orbCol, 24);
        dl.AddCircleFilled(center + new Vector2(-radius * 0.16f, -radius * 0.18f), radius * 0.16f, specCol, 16);
        dl.AddCircle(center, radius * 0.88f, ringCol, 28, 1.6f);

        float inner = radius * 0.62f;
        float outer = radius * 1.06f;
        dl.AddLine(new Vector2(center.X - outer, center.Y), new Vector2(center.X - inner, center.Y), tickCol, 1.6f);
        dl.AddLine(new Vector2(center.X + inner, center.Y), new Vector2(center.X + outer, center.Y), tickCol, 1.6f);
        dl.AddLine(new Vector2(center.X, center.Y - outer), new Vector2(center.X, center.Y - inner), tickCol, 1.6f);
        dl.AddLine(new Vector2(center.X, center.Y + inner), new Vector2(center.X, center.Y + outer), tickCol, 1.6f);
    }

    public static void SetRankBadgeAtlas(IntPtr textureId, RankBadgeAtlasHeader header)
    {
        _rankBadgeAtlasTex = textureId;
        _rankBadgeAtlasHeader = header;
    }

    public static void ClearRankBadgeAtlas()
    {
        _rankBadgeAtlasTex = IntPtr.Zero;
        _rankBadgeAtlasHeader = default;
    }

    public static void DrawRankBadge(ImDrawListPtr dl, Vector2 center, float radius, RankInfo rank, bool drawBackdropFrame = true)
        => DrawRankBadge(dl, center, radius, rank.Tier, rank.PrimaryColor, rank.AccentColor, drawBackdropFrame);

    public static void DrawRankBadge(
        ImDrawListPtr dl,
        Vector2 center,
        float radius,
        RankTier tier,
        Vector4 primaryColor,
        Vector4 accentColor,
        bool drawBackdropFrame = true)
    {
        if (_rankBadgeAtlasTex != IntPtr.Zero &&
            RankBadgeAtlasLayout.TryGetTileUv(tier, _rankBadgeAtlasHeader, out var uvMin, out var uvMax))
        {
            if (drawBackdropFrame)
            {
                uint glow = ImGui.GetColorU32(new Vector4(primaryColor.X, primaryColor.Y, primaryColor.Z, 0.22f));
                uint plate = ImGui.GetColorU32(BgApp);
                uint ring = ImGui.GetColorU32(new Vector4(primaryColor.X, primaryColor.Y, primaryColor.Z, 0.65f));
                dl.AddCircleFilled(center, radius * 1.06f, glow, 28);
                dl.AddCircleFilled(center, radius * 0.96f, plate, 28);
                dl.AddCircle(center, radius * 0.96f, ring, 28, 1.6f);
            }
            else
            {
                uint subtleGlow = ImGui.GetColorU32(new Vector4(primaryColor.X, primaryColor.Y, primaryColor.Z, 0.16f));
                dl.AddCircleFilled(center, radius * 0.92f, subtleGlow, 20);
            }

            float half = drawBackdropFrame ? radius * 0.88f : radius;
            dl.AddImage(
                _rankBadgeAtlasTex,
                new Vector2(center.X - half, center.Y - half),
                new Vector2(center.X + half, center.Y + half),
                uvMin,
                uvMax,
                0xFFFFFFFF);
            return;
        }

        uint bgCol = ImGui.GetColorU32(BgApp);
        uint glowCol = ImGui.GetColorU32(new Vector4(primaryColor.X, primaryColor.Y, primaryColor.Z, 0.24f));
        uint ringCol = ImGui.GetColorU32(primaryColor);
        uint highCol = ImGui.GetColorU32(accentColor);
        uint coreDark = ImGui.GetColorU32(BgNested);

        dl.AddCircleFilled(center, radius * 1.06f, glowCol, 28);
        dl.AddCircleFilled(center, radius * 0.94f, bgCol, 28);
        dl.AddCircle(center, radius * 0.94f, ringCol, 28, 2.2f);

        // Inner tactical diamond / shield polygon (used for No Rank and headless fallback)
        float r = radius * 0.62f;
        var top = new Vector2(center.X, center.Y - r);
        var right = new Vector2(center.X + r * 0.85f, center.Y - r * 0.12f);
        var bottom = new Vector2(center.X, center.Y + r * 0.92f);
        var left = new Vector2(center.X - r * 0.85f, center.Y - r * 0.12f);

        dl.AddQuadFilled(top, right, bottom, left, coreDark);
        dl.AddQuad(top, right, bottom, left, highCol, 1.8f);

        if (tier == RankTier.NoRank)
        {
            dl.AddLine(new Vector2(center.X - r * 0.35f, center.Y), new Vector2(center.X + r * 0.35f, center.Y), highCol, 2.2f);
            return;
        }

        if (tier == RankTier.Archnemesis)
        {
            dl.AddTriangleFilled(
                new Vector2(center.X - r * 0.55f, center.Y - r * 0.45f),
                new Vector2(center.X - r * 0.25f, center.Y - r * 0.95f),
                new Vector2(center.X, center.Y - r * 0.55f),
                highCol);
            dl.AddTriangleFilled(
                new Vector2(center.X + r * 0.55f, center.Y - r * 0.45f),
                new Vector2(center.X + r * 0.25f, center.Y - r * 0.95f),
                new Vector2(center.X, center.Y - r * 0.55f),
                highCol);
            dl.AddCircleFilled(center, r * 0.28f, ringCol, 16);
        }
        else if (tier == RankTier.Nemesis)
        {
            dl.AddCircleFilled(center, r * 0.32f, ringCol, 16);
            dl.AddLine(new Vector2(center.X - r * 0.52f, center.Y - r * 0.32f), new Vector2(center.X + r * 0.52f, center.Y + r * 0.32f), highCol, 2f);
            dl.AddLine(new Vector2(center.X + r * 0.52f, center.Y - r * 0.32f), new Vector2(center.X - r * 0.52f, center.Y + r * 0.32f), highCol, 2f);
        }
        else
        {
            int pips = ((int)tier - 1) % 3 + 1;
            float spacing = r * 0.24f;
            float baseY = center.Y + r * 0.16f - (pips - 1) * spacing * 0.45f;
            for (int p = 0; p < pips; p++)
            {
                float y = baseY + p * spacing;
                dl.AddLine(new Vector2(center.X - r * 0.36f, y), new Vector2(center.X, y - r * 0.22f), highCol, 2f);
                dl.AddLine(new Vector2(center.X, y - r * 0.22f), new Vector2(center.X + r * 0.36f, y), highCol, 2f);
            }
        }
    }

    public static void DrawNavIcon(ImDrawListPtr dl, Vector2 center, float half, NavSection section, uint col)
    {
        float t = 1.5f;
        switch (section)
        {
            case NavSection.Home:
            {
                var top = new Vector2(center.X, center.Y - half * 0.85f);
                var left = new Vector2(center.X - half * 0.85f, center.Y - half * 0.05f);
                var right = new Vector2(center.X + half * 0.85f, center.Y - half * 0.05f);
                dl.AddLine(left, top, col, t);
                dl.AddLine(top, right, col, t);
                dl.AddRect(
                    new Vector2(center.X - half * 0.58f, center.Y - half * 0.05f),
                    new Vector2(center.X + half * 0.58f, center.Y + half * 0.78f),
                    col, 1f, ImDrawFlags.None, t);
                dl.AddCircleFilled(new Vector2(center.X, center.Y + half * 0.36f), 1.6f, col, 10);
                break;
            }
            case NavSection.Play:
            {
                dl.AddTriangleFilled(
                    new Vector2(center.X - half * 0.45f, center.Y - half * 0.65f),
                    new Vector2(center.X - half * 0.45f, center.Y + half * 0.65f),
                    new Vector2(center.X + half * 0.72f, center.Y),
                    col);
                break;
            }
            case NavSection.Training:
            {
                dl.AddCircle(center, half * 0.78f, col, 18, t);
                dl.AddCircle(center, half * 0.35f, col, 14, t);
                dl.AddLine(new Vector2(center.X - half, center.Y), new Vector2(center.X - half * 0.45f, center.Y), col, t);
                dl.AddLine(new Vector2(center.X + half * 0.45f, center.Y), new Vector2(center.X + half, center.Y), col, t);
                break;
            }
            case NavSection.Ranked:
            {
                var pTop = new Vector2(center.X, center.Y - half * 0.88f);
                var pRight = new Vector2(center.X + half * 0.72f, center.Y - half * 0.10f);
                var pBot = new Vector2(center.X, center.Y + half * 0.88f);
                var pLeft = new Vector2(center.X - half * 0.72f, center.Y - half * 0.10f);
                dl.AddQuad(pTop, pRight, pBot, pLeft, col, t);
                dl.AddCircleFilled(new Vector2(center.X, center.Y - half * 0.05f), 2.0f, col, 10);
                break;
            }
            case NavSection.CrosshairOverlay:
            {
                float c = half * 0.78f;
                float g = half * 0.32f;
                dl.AddLine(new Vector2(center.X - c, center.Y - c), new Vector2(center.X - g, center.Y - c), col, t);
                dl.AddLine(new Vector2(center.X - c, center.Y - c), new Vector2(center.X - c, center.Y - g), col, t);
                dl.AddLine(new Vector2(center.X + c, center.Y - c), new Vector2(center.X + g, center.Y - c), col, t);
                dl.AddLine(new Vector2(center.X + c, center.Y - c), new Vector2(center.X + c, center.Y - g), col, t);
                dl.AddLine(new Vector2(center.X - c, center.Y + c), new Vector2(center.X - g, center.Y + c), col, t);
                dl.AddLine(new Vector2(center.X - c, center.Y + c), new Vector2(center.X - c, center.Y + g), col, t);
                dl.AddLine(new Vector2(center.X + c, center.Y + c), new Vector2(center.X + g, center.Y + c), col, t);
                dl.AddLine(new Vector2(center.X + c, center.Y + c), new Vector2(center.X + c, center.Y + g), col, t);
                dl.AddCircleFilled(center, 2.1f, col, 12);
                break;
            }
            case NavSection.ConfigLab:
            {
                dl.AddLine(new Vector2(center.X - half * 0.25f, center.Y - half * 0.65f), new Vector2(center.X - half * 0.75f, center.Y), col, t);
                dl.AddLine(new Vector2(center.X - half * 0.75f, center.Y), new Vector2(center.X - half * 0.25f, center.Y + half * 0.65f), col, t);
                dl.AddLine(new Vector2(center.X + half * 0.25f, center.Y - half * 0.65f), new Vector2(center.X + half * 0.75f, center.Y), col, t);
                dl.AddLine(new Vector2(center.X + half * 0.75f, center.Y), new Vector2(center.X + half * 0.25f, center.Y + half * 0.65f), col, t);
                dl.AddLine(new Vector2(center.X - half * 0.08f, center.Y + half * 0.65f), new Vector2(center.X + half * 0.12f, center.Y - half * 0.65f), col, t);
                break;
            }
            case NavSection.Statistics:
            {
                float bw = half * 0.34f;
                dl.AddRectFilled(new Vector2(center.X - half * 0.78f, center.Y + half * 0.08f), new Vector2(center.X - half * 0.78f + bw, center.Y + half * 0.75f), col, 1f);
                dl.AddRectFilled(new Vector2(center.X - bw * 0.5f, center.Y - half * 0.72f), new Vector2(center.X + bw * 0.5f, center.Y + half * 0.75f), col, 1f);
                dl.AddRectFilled(new Vector2(center.X + half * 0.78f - bw, center.Y - half * 0.25f), new Vector2(center.X + half * 0.78f, center.Y + half * 0.75f), col, 1f);
                break;
            }
            case NavSection.Leaderboards:
            {
                var p1 = new Vector2(center.X - half * 0.75f, center.Y + half * 0.55f);
                var p2 = new Vector2(center.X - half * 0.75f, center.Y - half * 0.35f);
                var p3 = new Vector2(center.X - half * 0.30f, center.Y + half * 0.05f);
                var p4 = new Vector2(center.X, center.Y - half * 0.65f);
                var p5 = new Vector2(center.X + half * 0.30f, center.Y + half * 0.05f);
                var p6 = new Vector2(center.X + half * 0.75f, center.Y - half * 0.35f);
                var p7 = new Vector2(center.X + half * 0.75f, center.Y + half * 0.55f);
                dl.AddLine(p1, p2, col, t);
                dl.AddLine(p2, p3, col, t);
                dl.AddLine(p3, p4, col, t);
                dl.AddLine(p4, p5, col, t);
                dl.AddLine(p5, p6, col, t);
                dl.AddLine(p6, p7, col, t);
                dl.AddLine(p1, p7, col, t);
                break;
            }
            case NavSection.Settings:
            {
                dl.AddCircle(center, half * 0.50f, col, 16, t);
                dl.AddCircleFilled(center, half * 0.16f, col, 10);
                for (int i = 0; i < 6; i++)
                {
                    float a = i * (MathF.PI / 3f);
                    var a0 = center + new Vector2(MathF.Cos(a) * half * 0.56f, MathF.Sin(a) * half * 0.56f);
                    var a1 = center + new Vector2(MathF.Cos(a) * half * 0.88f, MathF.Sin(a) * half * 0.88f);
                    dl.AddLine(a0, a1, col, 1.8f);
                }
                break;
            }
        }
    }

    public static void DrawScenarioThumbnail(ImDrawListPtr dl, Vector2 min, Vector2 max, ScenarioConfig sc, string accentPreset)
    {
        float w = max.X - min.X;
        float h = max.Y - min.Y;
        var center = (min + max) * 0.5f;

        uint bg = ImGui.GetColorU32(BgApp);
        uint gridCol = ImGui.GetColorU32(new Vector4(0.13f, 0.18f, 0.28f, 0.65f));
        uint borderCol = ImGui.GetColorU32(BorderSubtle);
        var accent = AccentPrimary(accentPreset);
        var soft = AccentSoft(accentPreset);
        uint orbFill = ImGui.GetColorU32(accent);
        uint orbGlow = ImGui.GetColorU32(new Vector4(soft.X, soft.Y, soft.Z, 0.26f));
        uint orbCore = ImGui.GetColorU32(new Vector4(0.86f, 0.92f, 1f, 0.95f));
        uint skyLine = ImGui.GetColorU32(Sky);

        dl.AddRectFilled(min, max, bg, 5f);
        dl.AddRect(min, max, borderCol, 5f);

        float hy = min.Y + h * 0.72f;
        dl.AddLine(new Vector2(min.X + 4f, hy), new Vector2(max.X - 4f, hy), gridCol, 1f);
        dl.AddLine(new Vector2(center.X, hy), new Vector2(min.X + w * 0.12f, max.Y - 2f), gridCol, 1f);
        dl.AddLine(new Vector2(center.X, hy), new Vector2(max.X - w * 0.12f, max.Y - 2f), gridCol, 1f);

        void DrawOrb(Vector2 pos, float r)
        {
            dl.AddCircleFilled(pos, r * 1.55f, orbGlow, 18);
            dl.AddCircleFilled(pos, r, orbFill, 18);
            dl.AddCircleFilled(pos + new Vector2(-r * 0.28f, -r * 0.28f), MathF.Max(1.2f, r * 0.26f), orbCore, 10);
        }

        void DrawBotSilhouette(Vector2 feetCenter, float scale, float hpRatio)
        {
            float bw = 9f * scale;
            float bh = 13f * scale;
            var torsoMin = new Vector2(feetCenter.X - bw * 0.5f, feetCenter.Y - bh - 3f * scale);
            var torsoMax = new Vector2(feetCenter.X + bw * 0.5f, feetCenter.Y - 3f * scale);
            dl.AddRectFilled(torsoMin, torsoMax, orbFill, 2f);
            dl.AddCircleFilled(new Vector2(feetCenter.X, torsoMin.Y - 4f * scale), 3.6f * scale, orbCore, 12);

            float barW = 22f * scale;
            var hpMin = new Vector2(feetCenter.X - barW * 0.5f, torsoMin.Y - 12f * scale);
            var hpMax = new Vector2(feetCenter.X + barW * 0.5f, torsoMin.Y - 9f * scale);
            dl.AddRectFilled(hpMin, hpMax, ImGui.GetColorU32(BgElevated), 1f);
            dl.AddRectFilled(hpMin, new Vector2(hpMin.X + barW * hpRatio, hpMax.Y), ImGui.GetColorU32(Emerald), 1f);
        }

        switch (sc.Kind)
        {
            case ScenarioKind.Gridshot:
            {
                for (int gx = -2; gx <= 2; gx++)
                {
                    for (int gy = -1; gy <= 1; gy++)
                    {
                        var p = center + new Vector2(gx * w * 0.14f, gy * h * 0.20f - 2f);
                        dl.AddCircleFilled(p, 1.4f, gridCol, 8);
                    }
                }
                DrawOrb(center + new Vector2(-w * 0.14f, -h * 0.20f - 2f), 5.5f);
                DrawOrb(center + new Vector2(0f, -2f), 5.5f);
                DrawOrb(center + new Vector2(w * 0.28f, h * 0.18f - 2f), 5.5f);
                break;
            }
            case ScenarioKind.Microshot:
            {
                dl.AddCircle(center, 15f, skyLine, 24, 1f);
                dl.AddLine(new Vector2(center.X - 22f, center.Y), new Vector2(center.X + 22f, center.Y), gridCol, 1f);
                dl.AddLine(new Vector2(center.X, center.Y - 18f), new Vector2(center.X, center.Y + 18f), gridCol, 1f);
                DrawOrb(center + new Vector2(5f, -3f), 3.6f);
                break;
            }
            case ScenarioKind.Sixshot:
            {
                Vector2[] pts =
                [
                    new(-0.30f, -0.22f), new(-0.08f, -0.10f), new(0.26f, -0.24f),
                    new(-0.22f, 0.14f), new(0.06f, 0.08f), new(0.32f, 0.12f)
                ];
                foreach (var pt in pts)
                    DrawOrb(center + new Vector2(pt.X * w, pt.Y * h - 2f), 3.2f);
                break;
            }
            case ScenarioKind.Flicking:
            {
                var pA = center + new Vector2(-w * 0.28f, 3f);
                var pB = center + new Vector2(w * 0.26f, -9f);
                dl.AddLine(pA, pB, skyLine, 1.5f);
                DrawOrb(pA, 5.2f);
                DrawOrb(pB, 5.2f);
                break;
            }
            case ScenarioKind.Tracking:
            {
                var p0 = center + new Vector2(-w * 0.34f, 4f);
                var p1 = center + new Vector2(-w * 0.10f, -10f);
                var p2 = center + new Vector2(w * 0.14f, 6f);
                var p3 = center + new Vector2(w * 0.34f, -6f);
                dl.AddBezierCubic(p0, p1, p2, p3, skyLine, 1.8f, 16);
                DrawOrb(p2 - new Vector2(4f, 4f), 5.6f);
                break;
            }
            case ScenarioKind.ReactiveTracking:
            {
                Vector2[] z =
                [
                    center + new Vector2(-w * 0.34f, 6f),
                    center + new Vector2(-w * 0.16f, -11f),
                    center + new Vector2(w * 0.02f, 8f),
                    center + new Vector2(w * 0.22f, -10f),
                    center + new Vector2(w * 0.34f, 2f)
                ];
                for (int i = 1; i < z.Length; i++)
                    dl.AddLine(z[i - 1], z[i], ImGui.GetColorU32(Amber), 1.6f);
                DrawOrb(z[3], 5.0f);
                break;
            }
            case ScenarioKind.TargetSwitching:
            {
                Vector2[] sw =
                [
                    center + new Vector2(-w * 0.26f, -4f),
                    center + new Vector2(0f, 6f),
                    center + new Vector2(w * 0.26f, -8f)
                ];
                dl.AddLine(sw[0], sw[1], skyLine, 1.2f);
                dl.AddLine(sw[1], sw[2], skyLine, 1.2f);
                foreach (var pos in sw)
                {
                    DrawOrb(pos, 5.0f);
                    dl.AddRectFilled(pos + new Vector2(-7f, -10f), pos + new Vector2(7f, -8f), ImGui.GetColorU32(Emerald));
                }
                break;
            }
            case ScenarioKind.Precision:
            {
                dl.AddCircle(center, 11f, ImGui.GetColorU32(Rose), 20, 1.2f);
                DrawOrb(center, 2.7f);
                break;
            }
            case ScenarioKind.SpeedTraining:
            {
                DrawOrb(center + new Vector2(-w * 0.28f, -4f), 7.2f);
                DrawOrb(center + new Vector2(-w * 0.06f, 6f), 6.5f);
                DrawOrb(center + new Vector2(w * 0.14f, -8f), 7.0f);
                DrawOrb(center + new Vector2(w * 0.30f, 5f), 6.0f);
                break;
            }
            case ScenarioKind.DummyPractice:
            {
                DrawBotSilhouette(center + new Vector2(-w * 0.18f, h * 0.24f), 1.0f, 0.72f);
                DrawBotSilhouette(center + new Vector2(w * 0.20f, h * 0.22f), 0.9f, 0.44f);
                dl.AddLine(center + new Vector2(-w * 0.18f, 0f), center + new Vector2(w * 0.20f, -2f), skyLine, 1.2f);
                break;
            }
            case ScenarioKind.SniperPractice:
            {
                var scopeC = center + new Vector2(w * 0.12f, -2f);
                DrawBotSilhouette(center + new Vector2(w * 0.12f, h * 0.28f), 0.78f, 1.0f);
                dl.AddCircle(scopeC, 14f, ImGui.GetColorU32(Amber), 24, 1.4f);
                dl.AddLine(scopeC - new Vector2(20f, 0f), scopeC + new Vector2(20f, 0f), gridCol, 1f);
                dl.AddLine(scopeC - new Vector2(0f, 18f), scopeC + new Vector2(0f, 18f), gridCol, 1f);
                break;
            }
            case ScenarioKind.TacticalSlideCombat:
            {
                // Motion slide streaks + flanking bots & incoming tracer
                DrawBotSilhouette(center + new Vector2(-w * 0.24f, h * 0.25f), 0.85f, 0.85f);
                DrawBotSilhouette(center + new Vector2(w * 0.24f, h * 0.22f), 0.75f, 0.50f);
                uint tracer = ImGui.GetColorU32(Rose);
                dl.AddLine(center + new Vector2(w * 0.20f, -6f), center + new Vector2(-w * 0.05f, 4f), tracer, 1.6f);
                dl.AddLine(center + new Vector2(-w * 0.30f, h * 0.28f), center + new Vector2(w * 0.08f, h * 0.28f), skyLine, 2.0f);
                break;
            }
            default:
            {
                dl.AddRect(center - new Vector2(18f, 12f), center + new Vector2(18f, 12f), skyLine, 3f, ImDrawFlags.None, 1.3f);
                DrawOrb(center - new Vector2(7f, 0f), 4.5f);
                DrawOrb(center + new Vector2(8f, -2f), 4.5f);
                break;
            }
        }
    }

    public static void DrawWindowControlButtons(
        bool isMaximized,
        Action onMinimize,
        Action onToggleMaximize,
        Action onClose)
    {
        var dl = ImGui.GetWindowDrawList();
        const float btnW = 34f;
        const float btnH = 28f;

        // Minimize Button
        ImGui.PushStyleColor(ImGuiCol.Button, BgElevated);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.16f, 0.21f, 0.30f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.20f, 0.26f, 0.36f, 1f));
        if (ImGui.Button("##win_min", new Vector2(btnW, btnH)))
            onMinimize();
        {
            var rMin = ImGui.GetItemRectMin();
            var rMax = ImGui.GetItemRectMax();
            var c = (rMin + rMax) * 0.5f;
            dl.AddLine(new Vector2(c.X - 5f, c.Y + 2f), new Vector2(c.X + 5f, c.Y + 2f), ImGui.GetColorU32(TextPrimary), 1.6f);
        }
        ImGui.PopStyleColor(3);

        ImGui.SameLine(0, 6f);

        // Maximize / Restore Button
        ImGui.PushStyleColor(ImGuiCol.Button, BgElevated);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.16f, 0.21f, 0.30f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.20f, 0.26f, 0.36f, 1f));
        if (ImGui.Button("##win_max", new Vector2(btnW, btnH)))
            onToggleMaximize();
        {
            var rMin = ImGui.GetItemRectMin();
            var rMax = ImGui.GetItemRectMax();
            var c = (rMin + rMax) * 0.5f;
            uint col = ImGui.GetColorU32(TextPrimary);
            if (isMaximized)
            {
                dl.AddRect(new Vector2(c.X - 3f, c.Y - 5f), new Vector2(c.X + 5f, c.Y + 3f), col, 0f, ImDrawFlags.None, 1.4f);
                dl.AddRect(new Vector2(c.X - 5f, c.Y - 2f), new Vector2(c.X + 3f, c.Y + 5f), col, 0f, ImDrawFlags.None, 1.4f);
            }
            else
            {
                dl.AddRect(new Vector2(c.X - 5f, c.Y - 5f), new Vector2(c.X + 5f, c.Y + 5f), col, 0f, ImDrawFlags.None, 1.5f);
            }
        }
        ImGui.PopStyleColor(3);

        ImGui.SameLine(0, 6f);

        // Close Button
        ImGui.PushStyleColor(ImGuiCol.Button, BgElevated);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.82f, 0.17f, 0.26f, 1f));
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.68f, 0.12f, 0.20f, 1f));
        if (ImGui.Button("##win_close", new Vector2(btnW, btnH)))
            onClose();
        {
            var rMin = ImGui.GetItemRectMin();
            var rMax = ImGui.GetItemRectMax();
            var c = (rMin + rMax) * 0.5f;
            uint col = ImGui.GetColorU32(TextPrimary);
            dl.AddLine(new Vector2(c.X - 4.5f, c.Y - 4.5f), new Vector2(c.X + 4.5f, c.Y + 4.5f), col, 1.6f);
            dl.AddLine(new Vector2(c.X + 4.5f, c.Y - 4.5f), new Vector2(c.X - 4.5f, c.Y + 4.5f), col, 1.6f);
        }
        ImGui.PopStyleColor(3);
    }

    public static void DrawStatCard(
        string id,
        string label,
        string value,
        string sublabel,
        Vector4 valueColor,
        ImGuiController imgui,
        float width,
        float height = 108f,
        Vector4? topAccent = null)
    {
        float safeHeight = MathF.Max(height, 108f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14f, 11f));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8f, 4f));
        ImGui.PushStyleColor(ImGuiCol.ChildBg, BgNested);
        if (ImGui.BeginChild(id, new Vector2(width, safeHeight), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            if (topAccent.HasValue)
                DrawTopAccentStripe(ImGui.GetWindowDrawList(), ImGui.GetWindowPos(), width, topAccent.Value, 2f);

            float innerW = MathF.Max(40f, width - 28f);
            TextColored(TextSecondary, TrimToWidth(label, innerW));
            ImGui.PushFont(imgui.DisplayFont);
            TextColored(valueColor, TrimToWidth(value, innerW));
            ImGui.PopFont();
            if (!string.IsNullOrEmpty(sublabel))
                TextWrappedColored(TextMuted, sublabel);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
        ImGui.PopStyleVar(2);
    }
}
