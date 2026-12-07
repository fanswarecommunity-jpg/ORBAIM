using System.Numerics;
using System.Text.Json;
using ImGuiNET;
using ORBAIM.Configuration;
using ORBAIM.Configuration.Adapters.RobloxRivals;
using ORBAIM.Configuration.Comparison;
using ORBAIM.Configuration.Decoding;
using ORBAIM.Configuration.Detection;
using ORBAIM.Configuration.Export;
using ORBAIM.Configuration.Import;
using ORBAIM.Configuration.Parsing;
using ORBAIM.Core;
using ORBAIM.Graphics;
using ORBAIM.Platform;
using ORBAIM.Storage;

namespace ORBAIM.UI.Views;

public sealed class ConfigurationLabView
{
    private enum LabTab
    {
        Import,
        Explorer,
        Learning,
        Compare,
        Export,
        Adapters
    }

    private sealed record AdapterCard(string Id, string Name, bool Supported, string StatusLabel, string FormatSummary);

    private static readonly AdapterCard[] GameAdapters =
    [
        new("roblox-rivals", "Roblox Rivals", true, "Active & Verified",
            "Reversed string + ASCII (-1) shift -> JSON [key, value] tuple array."),
        new("roblox-generic", "Other Roblox Experiences", false, "Planned Adapter",
            "Per-experience export formats vary; generic JSON/key-value inspection available."),
        new("cs2", "Counter-Strike 2", false, "Planned Adapter",
            "Plain-text Source 2 CFG / ConVar format (adapter scheduled)."),
        new("valorant", "VALORANT", false, "Planned Adapter",
            "INI / Riot local settings structure (adapter scheduled)."),
        new("fortnite", "Fortnite", false, "Planned Adapter",
            "Unreal GameUserSettings.ini format (adapter scheduled).")
    ];

    private sealed record AnalyzedReport(
        ImportedConfigFile Imported,
        FormatDetectionResult Detection,
        DecodePipelineResult Decode,
        ParseResult Parse,
        IReadOnlyList<AnalyzedConfigField> Fields,
        string AdapterId,
        string AdapterName);

    private LabTab _activeTab = LabTab.Import;
    private string _stagedFileName = string.Empty;
    private string _stagedRawText = string.Empty;
    private byte[]? _stagedBytes;
    private AnalyzedReport? _report;
    private string? _statusMessage;

    // Explorer & Learning state
    private string _searchQuery = string.Empty;
    private int _categoryIdx;
    private int _confidenceIdx;
    private string _selectedFieldKey = string.Empty;

    // Comparison state
    private string _compareRightName = "Comparison B";
    private string _compareRightText = string.Empty;
    private AnalyzedReport? _compareRightReport;
    private ConfigComparisonReport? _comparisonReport;
    private bool _showDiffsOnly = true;
    private int _compareProfileComboIdx = -1;

    // Profiles & Export state
    private string _profileNameInput = "Roblox Rivals Profile";
    private string? _overwritePromptName;
    private bool _openOverwriteModal;
    private long? _renamingId;
    private string _renameDraft = string.Empty;

    private readonly DecoderPipeline _decoder = new();
    private readonly RobloxRivalsAdapter _rivalsAdapter = new();

    public void StageFileFromPath(string path, bool switchToLab = true)
    {
        if (!File.Exists(path))
        {
            _statusMessage = $"File not found: {path}";
            return;
        }

        try
        {
            var imported = ConfigFileImporter.ImportFromFile(path);
            _stagedFileName = imported.FileName;
            _stagedBytes = imported.RawBytes;
            _stagedRawText = imported.RawText;
            if (switchToLab) _activeTab = LabTab.Import;
            _statusMessage = $"Loaded \"{imported.FileName}\" ({imported.ByteLength:N0} bytes) into read-only preview.";
        }
        catch (Exception ex)
        {
            _statusMessage = $"Failed to read file: {ex.Message}";
        }
    }

    public void Render(
        ImGuiController imgui,
        string accentPreset,
        IntPtr ownerHwnd,
        SqliteRepository db,
        IReadOnlyList<SavedProfileRecord> profiles,
        Action onProfilesChanged,
        Func<IReadOnlyList<ParsedConfigEntry>, string, ConfigApplyResult>? onApplyConfig = null)
    {
        var softAccent = ThemePalette.AccentSoft(accentPreset);
        float availW = ImGui.GetContentRegionAvail().X;

        // Header + Read-Only Security Notice
        const string badgeText = "Read-only analyzer · Never executes scripts or modifies game files";
        float badgeW = ImGui.CalcTextSize(badgeText).X + 28f;
        bool inlineBadge = availW >= badgeW + 420f;
        float headerStartX = ImGui.GetCursorPosX();

        ThemePalette.DrawPageHeader(
            imgui,
            "Configuration Lab",
            "Import, inspect, deobfuscate, explain, compare, and export game configurations safely.",
            rightReservedWidth: inlineBadge ? badgeW + 12f : 0f);

        if (inlineBadge)
        {
            ImGui.SameLine(headerStartX + availW - badgeW);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14f, 8f));
            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
            if (ImGui.BeginChild("cl_security_badge", new Vector2(badgeW, 34f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                DrawColoredText(ThemePalette.Emerald, badgeText);
            }
            ImGui.EndChild();
            ImGui.PopStyleColor();
            ImGui.PopStyleVar();
        }
        else
        {
            ImGui.Dummy(new Vector2(0, 4f));
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(14f, 8f));
            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
            if (ImGui.BeginChild("cl_security_badge", new Vector2(availW, 34f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                ThemePalette.TextColored(ThemePalette.Emerald, ThemePalette.TrimToWidth(badgeText, MathF.Max(120f, availW - 28f)));
            }
            ImGui.EndChild();
            ImGui.PopStyleColor();
            ImGui.PopStyleVar();
        }

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        // Sub-navigation Tabs
        RenderTabButton("Import & Decode", LabTab.Import, accentPreset);
        ImGui.SameLine(0f, 8f);
        RenderTabButton("Explorer", LabTab.Explorer, accentPreset);
        ImGui.SameLine(0f, 8f);
        RenderTabButton("Learning Mode", LabTab.Learning, accentPreset);
        ImGui.SameLine(0f, 8f);
        RenderTabButton("Comparison", LabTab.Compare, accentPreset);
        ImGui.SameLine(0f, 8f);
        RenderTabButton("Profiles & Export", LabTab.Export, accentPreset);
        ImGui.SameLine(0f, 8f);
        RenderTabButton("Game Adapters", LabTab.Adapters, accentPreset);

        if (!string.IsNullOrEmpty(_statusMessage))
        {
            ImGui.Dummy(new Vector2(0, ThemePalette.SpaceXs));
            ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0.11f, 0.14f, 0.24f, 1f));
            ImGui.PushStyleColor(ImGuiCol.Border, ThemePalette.AccentPrimary(accentPreset));
            if (ImGui.BeginChild("cl_status_bar", new Vector2(availW, 42f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                bool showImportActions = _report is not null && _report.Fields.Count > 0 && _activeTab == LabTab.Import;
                const float expBtnW = 156f;
                const float applyBtnW = 196f;
                float reservedRightW = showImportActions ? (expBtnW + applyBtnW + 20f) : 16f;
                float msgMaxW = MathF.Max(140f, availW - reservedRightW - 24f);
                ImGui.SetCursorPosY(11f);
                ThemePalette.TextColored(ThemePalette.TextPrimary, ThemePalette.TrimToWidth(_statusMessage, msgMaxW));
                if (showImportActions && _report is not null)
                {
                    float startBtnsX = MathF.Max(180f, availW - reservedRightW);
                    ImGui.SameLine(startBtnsX);
                    ImGui.SetCursorPosY(8f);
                    if (onApplyConfig is not null && ThemePalette.PrimaryButton("Apply to ORBAIM & Combat", accentPreset, new Vector2(applyBtnW, 24f)))
                    {
                        ApplyActiveReport(onApplyConfig);
                    }
                    ImGui.SameLine(0f, 8f);
                    ImGui.SetCursorPosY(8f);
                    if (ThemePalette.SecondaryButton($"Explorer ({_report.Fields.Count})", new Vector2(expBtnW, 24f)))
                        _activeTab = LabTab.Explorer;
                }
            }
            ImGui.EndChild();
            ImGui.PopStyleColor(2);
        }

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        switch (_activeTab)
        {
            case LabTab.Import:
                RenderImportTab(imgui, accentPreset, softAccent, ownerHwnd, availW);
                break;
            case LabTab.Explorer:
                RenderExplorerTab(imgui, accentPreset, availW, onApplyConfig);
                break;
            case LabTab.Learning:
                RenderLearningTab(imgui, accentPreset, softAccent, availW);
                break;
            case LabTab.Compare:
                RenderCompareTab(imgui, accentPreset, softAccent, ownerHwnd, profiles, availW);
                break;
            case LabTab.Export:
                RenderExportTab(imgui, accentPreset, softAccent, ownerHwnd, db, profiles, onProfilesChanged, availW, onApplyConfig);
                break;
            case LabTab.Adapters:
                RenderAdaptersTab(imgui, availW);
                break;
        }

        RenderOverwriteModal(accentPreset, db, onProfilesChanged);
    }

    private void RenderTabButton(string label, LabTab tab, string accentPreset)
    {
        if (_activeTab == tab)
        {
            if (ThemePalette.PrimaryButton($"{label}##labtab_{tab}", accentPreset, new Vector2(0f, 30f)))
                _activeTab = tab;
        }
        else
        {
            if (ImGui.Button($"{label}##labtab_{tab}", new Vector2(0f, 30f)))
                _activeTab = tab;
        }
    }

    private void RenderImportTab(ImGuiController imgui, string accentPreset, Vector4 softAccent, IntPtr ownerHwnd, float availW)
    {
        const float colsGap = 14f;
        float leftW = MathF.Floor((availW - colsGap) * 0.5f);
        float rightW = availW - colsGap - leftW;
        float panelH = MathF.Max(460f, ImGui.GetContentRegionAvail().Y);

        // Left Column: Drop zone / Browse / Sample + Raw Preview (guaranteed non-clipping footer button)
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
        ImGui.BeginChild("cl_import_left", new Vector2(leftW, panelH), ImGuiChildFlags.None, ImGuiWindowFlags.NoScrollbar);
        ImGui.PopStyleVar();

        const float dropCardH = 160f;
        const float cardGap = 12f;
        float leftInnerW = leftW - 32f;

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_drop_card", new Vector2(leftW, dropCardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Drag & Drop or Browse Configuration");
            ImGui.PopFont();
            ThemePalette.TextWrappedColored(ThemePalette.TextSecondary,
                "Drop any .txt, .json, .cfg, or unknown export onto the ORBAIM window, or open a file via Windows Explorer. Original bytes are preserved untouched.");

            ImGui.SetCursorPos(new Vector2(16f, dropCardH - 50f));
            if (ThemePalette.SecondaryButton("Browse File...", new Vector2(145f, 34f)))
            {
                string? chosen = NativeFileDialogs.ShowOpenDialog(ownerHwnd, "Import Configuration File (Read-Only)");
                if (!string.IsNullOrWhiteSpace(chosen))
                    StageFileFromPath(chosen, switchToLab: false);
            }
            ImGui.SameLine(0f, 8f);
            if (ThemePalette.PrimaryButton("Load Roblox Rivals Sample", accentPreset, new Vector2(MathF.Min(220f, leftInnerW - 153f), 34f)))
            {
                LoadRobloxSample();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.SetCursorPosY(dropCardH + cardGap);

        float rawCardH = MathF.Max(288f, panelH - dropCardH - cardGap);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_raw_card", new Vector2(leftW, rawCardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            string title = string.IsNullOrEmpty(_stagedFileName)
                ? "Original Raw Content Preview"
                : $"Original Raw Content Preview ({_stagedFileName})";
            string charLabel = $"{_stagedRawText.Length:N0} chars";
            float charW = ImGui.CalcTextSize(charLabel).X;

            ThemePalette.TextColored(ThemePalette.TextPrimary, ThemePalette.TrimToWidth(title, MathF.Max(140f, leftInnerW - charW - 12f)));
            ImGui.SameLine(16f + MathF.Max(150f, leftInnerW - charW));
            DrawColoredText(ThemePalette.TextSecondary, charLabel);

            ImGui.Dummy(new Vector2(0, 2f));
            float boxH = MathF.Max(120f, rawCardH - 114f);
            ImGui.PushFont(imgui.MonoFont);
            if (ImGui.InputTextMultiline("##raw_preview_edit", ref _stagedRawText, 262144u, new Vector2(leftInnerW, boxH)))
            {
                _stagedBytes = null;
                if (string.IsNullOrWhiteSpace(_stagedFileName))
                    _stagedFileName = "pasted_config.txt";
            }
            ImGui.PopFont();

            ImGui.SetCursorPos(new Vector2(16f, rawCardH - 54f));
            bool hasInput = !string.IsNullOrWhiteSpace(_stagedRawText);
            if (!hasInput) ImGui.BeginDisabled();
            if (ThemePalette.PrimaryButton("Decode & Analyze Configuration", accentPreset, new Vector2(leftInnerW, 38f)))
            {
                ProcessStagedInput();
            }
            if (!hasInput) ImGui.EndDisabled();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
        ImGui.EndChild();

        ImGui.SameLine(0f, colsGap);

        // Right Column: Decoder Pipeline Diagnostics
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_diag_card", new Vector2(rightW, panelH), ImGuiChildFlags.Border))
        {
            float diagInnerW = MathF.Max(260f, rightW - 44f);
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Decoder Pipeline Diagnostics");
            ImGui.PopFont();
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 6f));

            if (_report is null)
            {
                float emptyH = MathF.Max(220f, panelH - 84f);
                ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
                if (ImGui.BeginChild("cl_diag_empty", new Vector2(diagInnerW, emptyH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
                {
                    var dl = ImGui.GetWindowDrawList();
                    var ep0 = ImGui.GetWindowPos();
                    ThemePalette.DrawTopAccentStripe(dl, ep0, diagInnerW, softAccent, 1.5f);

                    float blockW = MathF.Min(420f, MathF.Max(200f, diagInnerW - 48f));
                    ImGui.SetCursorPos(new Vector2((diagInnerW - blockW) * 0.5f, MathF.Max(32f, (emptyH - 96f) * 0.5f)));
                    ImGui.BeginGroup();
                    ImGui.PushFont(imgui.HeadingFont);
                    ThemePalette.TextColored(ThemePalette.TextPrimary, "No configuration analyzed yet");
                    ImGui.PopFont();
                    ImGui.Dummy(new Vector2(0, 6f));
                    ThemePalette.TextWrappedColored(
                        ThemePalette.TextSecondary,
                        "Stage a local file or click Load Roblox Rivals Sample, inspect the raw preview, then run Decode & Analyze Configuration.",
                        ImGui.GetCursorPosX() + blockW);
                    ImGui.EndGroup();
                }
                ImGui.EndChild();
                ImGui.PopStyleColor();
            }
            else
            {
                const float tileGap = 10f;
                float tileW = MathF.Floor((diagInnerW - tileGap) * 0.5f);
                float tileRightW = diagInnerW - tileW - tileGap;

                ThemePalette.DrawStatCard("diag_enc", "Detected Encoding", _report.Imported.DetectedEncoding,
                    $"{_report.Imported.ByteLength:N0} bytes", ThemePalette.TextPrimary, imgui, tileW, 108f);
                ImGui.SameLine(0f, tileGap);
                ThemePalette.DrawStatCard("diag_fmt", "Detected Format", _report.Detection.FormatKind.ToString(),
                    $"Confidence {_report.Detection.Confidence:P0}", softAccent, imgui, tileRightW, 108f);

                string shortHash = _report.Imported.Sha256Hash.Length > 18
                    ? _report.Imported.Sha256Hash[..18] + "..."
                    : _report.Imported.Sha256Hash;
                ThemePalette.DrawStatCard("diag_sha", "SHA-256 Digest", shortHash,
                    "Unmodified source hash", ThemePalette.TextSecondary, imgui, tileW, 108f);
                ImGui.SameLine(0f, tileGap);
                ThemePalette.DrawStatCard("diag_cnt", "Extracted Fields", $"{_report.Fields.Count:N0}",
                    _report.Parse.StructureType, ThemePalette.TextPrimary, imgui, tileRightW, 108f);

                ImGui.Dummy(new Vector2(0, 6f));

                if (_report.Decode.IsEncryptedOrUnsupported || !_report.Decode.Success || !_report.Parse.Success)
                {
                    ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0.22f, 0.16f, 0.08f, 0.9f));
                    ImGui.PushStyleColor(ImGuiCol.Border, ThemePalette.Amber);
                    if (ImGui.BeginChild("cl_diag_warn", new Vector2(diagInnerW, 120f), ImGuiChildFlags.Border))
                    {
                        DrawColoredText(ThemePalette.Amber, "Decoding Incomplete or Unsupported Format");
                        ThemePalette.TextWrappedColored(ThemePalette.TextPrimary, _report.Decode.Explanation);
                        string? detail = _report.Decode.ErrorMessage ?? _report.Parse.ErrorMessage;
                        if (!string.IsNullOrWhiteSpace(detail))
                            ThemePalette.TextWrappedColored(ThemePalette.Amber, $"Detail: {detail}");
                    }
                    ImGui.EndChild();
                    ImGui.PopStyleColor(2);
                }
                else
                {
                    ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0.06f, 0.18f, 0.14f, 0.85f));
                    ImGui.PushStyleColor(ImGuiCol.Border, ThemePalette.Emerald);
                    if (ImGui.BeginChild("cl_diag_ok", new Vector2(diagInnerW, 112f), ImGuiChildFlags.Border))
                    {
                        DrawColoredText(ThemePalette.Emerald, "Deobfuscation & Structural Parse Verified");
                        ThemePalette.TextWrappedColored(ThemePalette.TextSecondary, _report.Decode.Explanation);
                        ThemePalette.TextWrappedColored(ThemePalette.TextPrimary, $"Pipeline: {string.Join(" -> ", _report.Decode.AppliedSteps)}");
                    }
                    ImGui.EndChild();
                    ImGui.PopStyleColor(2);

                    ImGui.Dummy(new Vector2(0, 6f));

                    int confirmed = _report.Fields.Count(f => f.Confidence == MeaningConfidence.Confirmed);
                    int inferred = _report.Fields.Count(f => f.Confidence == MeaningConfidence.Inferred);
                    int unknown = _report.Fields.Count(f => f.Confidence == MeaningConfidence.Unknown);
                    const float triGap = 10f;
                    float triW = MathF.Floor((diagInnerW - triGap * 2f) / 3f);
                    float triLastW = diagInnerW - (triW + triGap) * 2f;

                    ThemePalette.DrawStatCard("conf_ok", "Confirmed", $"{confirmed}", "Documented", ThemePalette.Emerald, imgui, triW, 108f);
                    ImGui.SameLine(0f, triGap);
                    ThemePalette.DrawStatCard("conf_inf", "Inferred", $"{inferred}", "Pattern", ThemePalette.Sky, imgui, triW, 108f);
                    ImGui.SameLine(0f, triGap);
                    ThemePalette.DrawStatCard("conf_unk", "Unknown", $"{unknown}", "Preserved", ThemePalette.Amber, imgui, triLastW, 108f);

                    ImGui.Dummy(new Vector2(0, 6f));
                    DrawColoredText(ThemePalette.TextSecondary, "Decoded Preview (First 600 chars)");
                    string preview = _report.Decode.DecodedText.Length > 600
                        ? _report.Decode.DecodedText[..600] + "\n..."
                        : _report.Decode.DecodedText;
                    ImGui.PushFont(imgui.MonoFont);
                    ImGui.InputTextMultiline("##decoded_preview_ro", ref preview, 1024u,
                        new Vector2(diagInnerW, MathF.Max(100f, ImGui.GetContentRegionAvail().Y - 4f)),
                        ImGuiInputTextFlags.ReadOnly);
                    ImGui.PopFont();
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private void RenderExplorerTab(
        ImGuiController imgui,
        string accentPreset,
        float availW,
        Func<IReadOnlyList<ParsedConfigEntry>, string, ConfigApplyResult>? onApplyConfig)
    {
        if (_report is null || _report.Fields.Count == 0)
        {
            RenderEmptyStateCard("No decoded configuration loaded",
                "Import and decode a file in Import & Decode first.",
                "Go to Import & Decode", accentPreset, () => _activeTab = LabTab.Import, availW);
            return;
        }

        var categories = GetCategories(_report);
        if (_categoryIdx >= categories.Length) _categoryIdx = 0;
        string[] confidences = ["All Confidence", "Confirmed", "Inferred", "Unknown"];

        // Filter bar
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_exp_filter", new Vector2(availW, 56f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            const float catW = 176f;
            const float confW = 176f;
            float searchW = MathF.Max(180f, availW - 32f - catW - confW - 16f);
            ImGui.SetCursorPosY(11f);
            ImGui.SetNextItemWidth(searchW);
            ImGui.InputText("##exp_search", ref _searchQuery, 256u);
            ImGui.SameLine(0f, 8f);
            ImGui.SetNextItemWidth(catW);
            ImGui.Combo("##exp_cat", ref _categoryIdx, categories, categories.Length);
            ImGui.SameLine(0f, 8f);
            ImGui.SetNextItemWidth(confW);
            ImGui.Combo("##exp_conf", ref _confidenceIdx, confidences, confidences.Length);
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        var filtered = GetFilteredFields(_report, categories[_categoryIdx], _confidenceIdx);

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));
        float tableCardH = MathF.Max(340f, ImGui.GetContentRegionAvail().Y);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_exp_table_card", new Vector2(availW, tableCardH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            DrawColoredText(ThemePalette.TextSecondary,
                $"Showing {filtered.Count} of {_report.Fields.Count} fields   ·   Adapter: {_report.AdapterName}");
            if (onApplyConfig is not null)
            {
                const float expApplyW = 224f;
                ImGui.SameLine(MathF.Max(320f, availW - expApplyW - 24f));
                if (ThemePalette.PrimaryButton("Apply Config to ORBAIM & Combat", accentPreset, new Vector2(expApplyW, 24f)))
                {
                    ApplyActiveReport(onApplyConfig);
                }
            }
            ImGui.Dummy(new Vector2(0, 4f));

            const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.ScrollY;
            if (ImGui.BeginTable("cl_exp_table", 7, flags, new Vector2(availW - 32f, tableCardH - 68f)))
            {
                ImGui.TableSetupScrollFreeze(0, 1);
                ImGui.TableSetupColumn("Key", ImGuiTableColumnFlags.WidthStretch, 1.9f);
                ImGui.TableSetupColumn("Category", ImGuiTableColumnFlags.WidthStretch, 0.9f);
                ImGui.TableSetupColumn("Original Value", ImGuiTableColumnFlags.WidthStretch, 1.2f);
                ImGui.TableSetupColumn("Interpreted", ImGuiTableColumnFlags.WidthStretch, 1.2f);
                ImGui.TableSetupColumn("Type", ImGuiTableColumnFlags.WidthFixed, 84f);
                ImGui.TableSetupColumn("Confidence", ImGuiTableColumnFlags.WidthFixed, 92f);
                ImGui.TableSetupColumn("Action", ImGuiTableColumnFlags.WidthFixed, 72f);
                ImGui.TableHeadersRow();

                for (int i = 0; i < filtered.Count; i++)
                {
                    var f = filtered[i];
                    ImGui.TableNextRow();

                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(f.Key);

                    ImGui.TableNextColumn();
                    DrawColoredText(ThemePalette.TextSecondary, f.Category);

                    ImGui.TableNextColumn();
                    if (f.ValueType == ConfigValueType.ColorHex)
                    {
                        var colVec = ColorUtils.FromHex(f.DisplayValue);
                        ImGui.ColorButton($"##sw_{i}", colVec, ImGuiColorEditFlags.NoTooltip | ImGuiColorEditFlags.NoDragDrop, new Vector2(14f, 14f));
                        ImGui.SameLine();
                    }
                    ImGui.PushFont(imgui.MonoFont);
                    ImGui.TextUnformatted(f.DisplayValue);
                    ImGui.PopFont();

                    ImGui.TableNextColumn();
                    DrawColoredText(ThemePalette.TextSecondary, f.InterpretedValue);

                    ImGui.TableNextColumn();
                    ImGui.PushFont(imgui.MonoFont);
                    DrawColoredText(ThemePalette.TextSecondary, f.ValueType.ToString());
                    ImGui.PopFont();

                    ImGui.TableNextColumn();
                    DrawColoredText(GetConfidenceColor(f.Confidence), f.Confidence.ToString());

                    ImGui.TableNextColumn();
                    if (ImGui.SmallButton($"Learn##ln_{i}_{f.Index}"))
                    {
                        _selectedFieldKey = f.Key;
                        _activeTab = LabTab.Learning;
                    }
                }

                ImGui.EndTable();
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private void RenderLearningTab(ImGuiController imgui, string accentPreset, Vector4 softAccent, float availW)
    {
        if (_report is null || _report.Fields.Count == 0)
        {
            RenderEmptyStateCard("Load a configuration to start Learning Mode",
                "Import and decode a configuration file first to inspect field meanings.",
                "Import Configuration", accentPreset, () => _activeTab = LabTab.Import, availW);
            return;
        }

        var categories = GetCategories(_report);
        if (_categoryIdx >= categories.Length) _categoryIdx = 0;
        var filtered = GetFilteredFields(_report, categories[_categoryIdx], _confidenceIdx);
        var active = _report.Fields.FirstOrDefault(f => f.Key == _selectedFieldKey) ?? _report.Fields[0];

        const float colsGap = 14f;
        float leftW = MathF.Max(280f, MathF.Floor((availW - colsGap) * 0.38f));
        float rightW = MathF.Max(340f, availW - colsGap - leftW);
        float bodyH = MathF.Max(440f, ImGui.GetContentRegionAvail().Y);

        // Left: Field Selector List
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_learn_list", new Vector2(leftW, bodyH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            float leftInnerW = leftW - 32f;
            ImGui.SetNextItemWidth(leftInnerW);
            ImGui.InputText("##learn_search", ref _searchQuery, 256u);
            ImGui.Separator();

            ImGui.BeginChild("cl_learn_items", new Vector2(leftInnerW, bodyH - 74f), ImGuiChildFlags.None);
            foreach (var f in filtered)
            {
                bool isSel = f.Key == active.Key;
                if (ImGui.Selectable($"{f.Key}##lf_{f.Index}", isSel, ImGuiSelectableFlags.None, new Vector2(leftInnerW - 14f, 24f)))
                {
                    _selectedFieldKey = f.Key;
                }
            }
            ImGui.EndChild();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.SameLine(0f, colsGap);

        // Right: Learning Mode Explanation Panel
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_learn_detail", new Vector2(rightW, bodyH), ImGuiChildFlags.Border))
        {
            float rightInnerW = MathF.Max(260f, rightW - 44f);
            DrawColoredText(softAccent, $"Learning Mode · {active.Category}");
            ImGui.PushFont(imgui.DisplayFont);
            ImGui.TextUnformatted(ThemePalette.TrimToWidth(active.Key, rightInnerW));
            ImGui.PopFont();
            DrawColoredText(GetConfidenceColor(active.Confidence), $"{active.Confidence} Meaning");
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 6f));

            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
            if (ImGui.BeginChild("cl_learn_desc", new Vector2(rightInnerW, 114f), ImGuiChildFlags.Border))
            {
                DrawColoredText(ThemePalette.TextSecondary, "What This Setting Controls");
                ImGui.Dummy(new Vector2(0, 4f));
                ThemePalette.TextWrappedColored(ThemePalette.TextPrimary, active.Description);
            }
            ImGui.EndChild();
            ImGui.PopStyleColor();

            ImGui.Dummy(new Vector2(0, 6f));

            const float cardGap = 10f;
            float cardW = MathF.Floor((rightInnerW - cardGap) * 0.5f);
            float cardRightW = rightInnerW - cardW - cardGap;

            ThemePalette.DrawStatCard("ln_val", "Current Value", active.DisplayValue, active.InterpretedValue, softAccent, imgui, cardW, 108f);
            ImGui.SameLine(0f, cardGap);
            ThemePalette.DrawStatCard("ln_type", "Data Type", active.ValueType.ToString(), "Parsed structure", ThemePalette.TextPrimary, imgui, cardRightW, 108f);

            string stateLabel = active.IsEnabledState is null
                ? (active.IsNullLike ? "Unbound" : "Value")
                : (active.IsEnabledState.Value ? "Enabled" : "Disabled");
            ThemePalette.DrawStatCard("ln_state", "State", stateLabel, "Interpreted toggle", ThemePalette.TextPrimary, imgui, cardW, 108f);
            ImGui.SameLine(0f, cardGap);
            ThemePalette.DrawStatCard("ln_range", "Known Range", active.KnownRange ?? "Undocumented", "Safe bounds", ThemePalette.TextSecondary, imgui, cardRightW, 108f);

            ImGui.Dummy(new Vector2(0, 6f));
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 6f));
            ThemePalette.TextWrappedColored(ThemePalette.TextSecondary,
                "ORBAIM clearly separates Confirmed documented fields, Inferred structured bindings, and Unknown keys without inventing unverified claims.");
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private void RenderCompareTab(
        ImGuiController imgui,
        string accentPreset,
        Vector4 softAccent,
        IntPtr ownerHwnd,
        IReadOnlyList<SavedProfileRecord> profiles,
        float availW)
    {
        const float colsGap = 14f;
        float leftW = MathF.Floor((availW - colsGap) * 0.42f);
        float rightW = availW - colsGap - leftW;
        const float topRowH = 212f;

        // Top Row: Baseline A + Target B
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_cmp_a", new Vector2(leftW, topRowH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Configuration A (Baseline)");
            ImGui.PopFont();
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 4f));

            if (_report is not null && _report.Fields.Count > 0)
            {
                DrawColoredText(softAccent, _report.Imported.FileName);
                DrawColoredText(ThemePalette.TextSecondary, $"{_report.Fields.Count} parsed fields · {_report.AdapterName}");
                ImGui.SetCursorPos(new Vector2(16f, topRowH - 48f));
                if (ThemePalette.PrimaryButton("Clone A (FOV/Sens Diff)", accentPreset, new Vector2(210f, 32f)))
                    CloneBaselineForCompare();
            }
            else
            {
                ThemePalette.TextWrappedColored(ThemePalette.Amber, "Decode a file in Import & Decode first for Baseline A.");
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.SameLine(0f, colsGap);

        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_cmp_b", new Vector2(rightW, topRowH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            float rightInnerW = rightW - 32f;
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Configuration B (Comparison Target)");
            ImGui.PopFont();
            const float browseBW = 108f;
            ImGui.SameLine(16f + MathF.Max(220f, rightInnerW - browseBW));
            if (ThemePalette.SecondaryButton("Browse B...", new Vector2(browseBW, 26f)))
            {
                string? chosen = NativeFileDialogs.ShowOpenDialog(ownerHwnd, "Select Configuration B");
                if (!string.IsNullOrWhiteSpace(chosen))
                {
                    var imported = ConfigFileImporter.ImportFromFile(chosen);
                    _compareRightName = imported.FileName;
                    _compareRightText = imported.RawText;
                    _compareRightReport = AnalyzeImported(imported);
                    RecomputeComparison();
                }
            }

            if (profiles.Count > 0)
            {
                string[] profileNames = profiles.Select(p => $"{p.Name} ({p.FieldCount} fields)").ToArray();
                ImGui.SetNextItemWidth(rightInnerW);
                if (ImGui.Combo("##cmp_prof", ref _compareProfileComboIdx, profileNames, profileNames.Length) &&
                    _compareProfileComboIdx >= 0 && _compareProfileComboIdx < profiles.Count)
                {
                    var p = profiles[_compareProfileComboIdx];
                    _compareRightName = p.Name;
                    _compareRightText = p.DecodedJson;
                    _compareRightReport = AnalyzeText(p.Name, p.DecodedJson);
                    RecomputeComparison();
                }
            }

            float textH = profiles.Count > 0 ? 74f : 104f;
            ImGui.PushFont(imgui.MonoFont);
            ImGui.InputTextMultiline("##cmp_b_text", ref _compareRightText, 262144u, new Vector2(rightInnerW, textH));
            ImGui.PopFont();

            bool canCompare = !string.IsNullOrWhiteSpace(_compareRightText);
            if (!canCompare) ImGui.BeginDisabled();
            ImGui.SetCursorPos(new Vector2(16f, topRowH - 44f));
            if (ThemePalette.PrimaryButton("Run Comparison", accentPreset, new Vector2(168f, 28f)))
            {
                _compareRightReport = AnalyzeText(string.IsNullOrWhiteSpace(_compareRightName) ? "config_b.txt" : _compareRightName, _compareRightText);
                RecomputeComparison();
            }
            if (!canCompare) ImGui.EndDisabled();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.Dummy(new Vector2(0, ThemePalette.SpaceSm));

        // Diff Table
        float diffH = MathF.Max(260f, ImGui.GetContentRegionAvail().Y);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_cmp_results", new Vector2(availW, diffH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            float innerTableW = availW - 32f;
            if (_comparisonReport is null)
            {
                ThemePalette.TextWrappedColored(ThemePalette.TextSecondary,
                    "Load Configuration A and run Comparison B (or click Clone A) to view added, removed, and modified fields.");
            }
            else
            {
                ImGui.PushFont(imgui.MonoFont);
                DrawColoredText(ThemePalette.Amber, $"Modified: {_comparisonReport.ModifiedCount}");
                ImGui.SameLine(0f, 18f);
                DrawColoredText(ThemePalette.Emerald, $"Added: {_comparisonReport.AddedCount}");
                ImGui.SameLine(0f, 18f);
                DrawColoredText(ThemePalette.Rose, $"Removed: {_comparisonReport.RemovedCount}");
                ImGui.SameLine(0f, 18f);
                DrawColoredText(ThemePalette.TextSecondary, $"Identical: {_comparisonReport.IdenticalCount}   Unknown: {_comparisonReport.UnknownCount}");
                ImGui.PopFont();

                ImGui.SameLine(16f + MathF.Max(460f, innerTableW - 180f));
                ImGui.Checkbox("Show Changes Only", ref _showDiffsOnly);
                ImGui.Separator();

                var rows = _comparisonReport.Diffs
                    .Where(d => !_showDiffsOnly || d.Status != DiffStatus.Identical)
                    .ToList();

                const ImGuiTableFlags flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.BordersOuter | ImGuiTableFlags.ScrollY;
                if (ImGui.BeginTable("cl_cmp_table", 4, flags, new Vector2(innerTableW, diffH - 68f)))
                {
                    ImGui.TableSetupScrollFreeze(0, 1);
                    ImGui.TableSetupColumn("Key", ImGuiTableColumnFlags.WidthStretch, 1.8f);
                    ImGui.TableSetupColumn("Status", ImGuiTableColumnFlags.WidthFixed, 105f);
                    ImGui.TableSetupColumn("Config A", ImGuiTableColumnFlags.WidthStretch, 1.2f);
                    ImGui.TableSetupColumn("Config B", ImGuiTableColumnFlags.WidthStretch, 1.2f);
                    ImGui.TableHeadersRow();

                    foreach (var d in rows)
                    {
                        ImGui.TableNextRow();

                        ImGui.TableNextColumn();
                        ImGui.TextUnformatted(d.Key);

                        ImGui.TableNextColumn();
                        var stCol = d.Status switch
                        {
                            DiffStatus.Modified => ThemePalette.Amber,
                            DiffStatus.Added => ThemePalette.Emerald,
                            DiffStatus.Removed => ThemePalette.Rose,
                            _ => ThemePalette.TextMuted
                        };
                        DrawColoredText(stCol, d.Status.ToString());

                        ImGui.TableNextColumn();
                        ImGui.PushFont(imgui.MonoFont);
                        DrawColoredText(ThemePalette.TextSecondary, d.LeftValue ?? "—");
                        ImGui.PopFont();

                        ImGui.TableNextColumn();
                        ImGui.PushFont(imgui.MonoFont);
                        DrawColoredText(softAccent, d.RightValue ?? "—");
                        ImGui.PopFont();
                    }

                    ImGui.EndTable();
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private void RenderExportTab(
        ImGuiController imgui,
        string accentPreset,
        Vector4 softAccent,
        IntPtr ownerHwnd,
        SqliteRepository db,
        IReadOnlyList<SavedProfileRecord> profiles,
        Action onProfilesChanged,
        float availW,
        Func<IReadOnlyList<ParsedConfigEntry>, string, ConfigApplyResult>? onApplyConfig)
    {
        const float colsGap = 14f;
        float leftW = MathF.Max(340f, MathF.Floor((availW - colsGap) * 0.44f));
        float rightW = MathF.Max(340f, availW - colsGap - leftW);
        float bodyH = MathF.Max(440f, ImGui.GetContentRegionAvail().Y);

        // Left: Export & Save Active Configuration
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_exp_save", new Vector2(leftW, bodyH), ImGuiChildFlags.Border))
        {
            float leftInnerW = leftW - 32f;
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Export, Apply & Save Configuration");
            ImGui.PopFont();
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 6f));

            if (_report is null || !_report.Parse.Success)
            {
                ThemePalette.TextWrappedColored(ThemePalette.TextSecondary,
                    "Decode a valid configuration first to apply to ORBAIM / Tactical Slide & Combat, export lossless formats, or save a profile.");
            }
            else
            {
                if (onApplyConfig is not null)
                {
                    if (ThemePalette.PrimaryButton("Apply Active Config to ORBAIM & Combat", accentPreset, new Vector2(leftInnerW, 34f)))
                        ApplyActiveReport(onApplyConfig);
                    ImGui.Dummy(new Vector2(0, 6f));
                }

                DrawColoredText(ThemePalette.TextSecondary, "Local Profile Name");
                const float saveProfBtnW = 118f;
                float inputW = MathF.Max(140f, leftInnerW - saveProfBtnW - 8f);
                ImGui.SetNextItemWidth(inputW);
                ImGui.InputText("##prof_name", ref _profileNameInput, 128u);
                ImGui.SameLine(0f, 8f);
                if (ThemePalette.PrimaryButton("Save Profile", accentPreset, new Vector2(saveProfBtnW, 30f)))
                {
                    string clean = _profileNameInput.Trim();
                    if (!string.IsNullOrEmpty(clean))
                    {
                        if (db.ProfileExists(clean))
                        {
                            _overwritePromptName = clean;
                            _openOverwriteModal = true;
                        }
                        else
                        {
                            SaveActiveProfileToDb(clean, db, onProfilesChanged);
                        }
                    }
                }

                ImGui.Dummy(new Vector2(0, 6f));
                ImGui.Separator();
                ImGui.Dummy(new Vector2(0, 6f));
                DrawColoredText(ThemePalette.TextSecondary, "Lossless Native Exports");
                ImGui.Dummy(new Vector2(0, 4f));

                float btnW = MathF.Floor((leftInnerW - 8f) * 0.5f);
                float btnRightW = leftInnerW - btnW - 8f;
                if (ThemePalette.SecondaryButton("Original Unchanged", new Vector2(btnW, 38f)))
                {
                    string defaultName = string.IsNullOrWhiteSpace(_report.Imported.FileName) ? "original_config.txt" : _report.Imported.FileName;
                    string? dest = NativeFileDialogs.ShowSaveDialog(ownerHwnd, "Export Original Unchanged Bytes", defaultName, "txt");
                    if (!string.IsNullOrWhiteSpace(dest))
                    {
                        ConfigExporter.ExportOriginalUnchanged(_report.Imported, dest, confirmOverwrite: true);
                        _statusMessage = $"Exported untouched original bytes to {dest}.";
                    }
                }
                ImGui.SameLine(0f, 8f);
                if (ThemePalette.SecondaryButton("Decoded JSON", new Vector2(btnRightW, 38f)))
                {
                    string? dest = NativeFileDialogs.ShowSaveDialog(ownerHwnd, "Export Decoded Tuple JSON", "decoded_tuples.json", "json",
                        "JSON Files (*.json)\0*.json\0All Files (*.*)\0*.*\0\0");
                    if (!string.IsNullOrWhiteSpace(dest))
                    {
                        File.WriteAllText(dest, ConfigExporter.BuildDecodedTupleJson(_report.Parse.Entries));
                        _statusMessage = $"Exported Decoded JSON to {dest}.";
                    }
                }

                if (ThemePalette.SecondaryButton("Normalized JSON", new Vector2(btnW, 38f)))
                {
                    string? dest = NativeFileDialogs.ShowSaveDialog(ownerHwnd, "Export Normalized Config JSON", "normalized_config.json", "json",
                        "JSON Files (*.json)\0*.json\0All Files (*.*)\0*.*\0\0");
                    if (!string.IsNullOrWhiteSpace(dest))
                    {
                        File.WriteAllText(dest, ConfigExporter.BuildNormalizedJson(_report.Fields));
                        _statusMessage = $"Exported Normalized JSON to {dest}.";
                    }
                }
                ImGui.SameLine(0f, 8f);
                if (ThemePalette.SecondaryButton("Readable TXT Report", new Vector2(btnRightW, 38f)))
                {
                    string? dest = NativeFileDialogs.ShowSaveDialog(ownerHwnd, "Export Readable TXT Report", "orbaim_config_report.txt", "txt",
                        "Text Files (*.txt)\0*.txt\0All Files (*.*)\0*.*\0\0");
                    if (!string.IsNullOrWhiteSpace(dest))
                    {
                        string label = string.IsNullOrWhiteSpace(_profileNameInput) ? _report.Imported.FileName : _profileNameInput;
                        File.WriteAllText(dest, ConfigExporter.BuildReadableTxtReport(label, _report.Fields));
                        _statusMessage = $"Exported Readable TXT Report to {dest}.";
                    }
                }

                if (ThemePalette.SecondaryButton("Re-Encoded Rivals TXT", new Vector2(leftInnerW, 34f)))
                {
                    string? dest = NativeFileDialogs.ShowSaveDialog(ownerHwnd, "Export Re-Encoded Roblox Rivals Config", "rivals_reencoded.txt", "txt");
                    if (!string.IsNullOrWhiteSpace(dest))
                    {
                        File.WriteAllText(dest, ConfigExporter.EncodeRobloxRivals(_report.Parse.Entries));
                        _statusMessage = $"Exported Re-Encoded Roblox Rivals config to {dest}.";
                    }
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();

        ImGui.SameLine(0f, colsGap);

        // Right: Saved Local Profiles (SQLite)
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_saved_profiles", new Vector2(rightW, bodyH), ImGuiChildFlags.Border))
        {
            float rightInnerW = MathF.Max(260f, rightW - 44f);
            ImGui.PushFont(imgui.HeadingFont);
            ImGui.TextUnformatted("Saved Local Profiles (SQLite)");
            ImGui.PopFont();
            ImGui.Separator();
            ImGui.Dummy(new Vector2(0, 6f));

            if (profiles.Count == 0)
            {
                DrawColoredText(ThemePalette.TextSecondary, "No profiles saved yet.");
            }
            else
            {
                foreach (var p in profiles)
                {
                    ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgNested);
                    if (ImGui.BeginChild($"cl_prof_{p.Id}", new Vector2(rightInnerW, 74f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
                    {
                        float rowInnerW = rightInnerW - 28f;
                        if (_renamingId == p.Id)
                        {
                            float rnInputW = MathF.Max(120f, rowInnerW - 144f);
                            ImGui.SetNextItemWidth(rnInputW);
                            ImGui.InputText($"##rn_{p.Id}", ref _renameDraft, 128u);
                            ImGui.SameLine(0f, 6f);
                            if (ThemePalette.PrimaryButton($"Save##rns_{p.Id}", accentPreset, new Vector2(64f, 26f)))
                            {
                                if (db.RenameConfigProfile(p.Id, _renameDraft))
                                {
                                    _renamingId = null;
                                    _renameDraft = string.Empty;
                                    onProfilesChanged();
                                }
                            }
                            ImGui.SameLine(0f, 6f);
                            if (ThemePalette.SecondaryButton($"Cancel##rnc_{p.Id}", new Vector2(68f, 26f)))
                                _renamingId = null;
                        }
                        else
                        {
                            const float actionsW = 58f + 6f + 54f + 6f + 64f + 6f + 44f + 6f + 44f;
                            ThemePalette.TextColored(ThemePalette.TextPrimary, ThemePalette.TrimToWidth(p.Name, MathF.Max(80f, rowInnerW - actionsW - 10f)));
                            ImGui.SameLine(14f + MathF.Max(100f, rowInnerW - actionsW));
                            if (onApplyConfig is not null && ThemePalette.PrimaryButton($"Apply##ap_{p.Id}", accentPreset, new Vector2(58f, 24f)))
                            {
                                LoadSavedProfile(p, switchToExplorer: false);
                                ApplyActiveReport(onApplyConfig);
                            }
                            else if (onApplyConfig is null)
                            {
                                ImGui.Dummy(new Vector2(58f, 24f));
                            }
                            ImGui.SameLine(0f, 6f);
                            if (ThemePalette.SecondaryButton($"Load##ld_{p.Id}", new Vector2(54f, 24f)))
                            {
                                LoadSavedProfile(p, switchToExplorer: true);
                            }
                            ImGui.SameLine(0f, 6f);
                            if (ThemePalette.SecondaryButton($"Rename##rn_btn_{p.Id}", new Vector2(64f, 24f)))
                            {
                                _renamingId = p.Id;
                                _renameDraft = p.Name;
                            }
                            ImGui.SameLine(0f, 6f);
                            if (ThemePalette.SecondaryButton($"Dup##dp_{p.Id}", new Vector2(44f, 24f)))
                            {
                                db.DuplicateConfigProfile(p.Id);
                                onProfilesChanged();
                            }
                            ImGui.SameLine(0f, 6f);
                            ImGui.PushStyleColor(ImGuiCol.Text, ThemePalette.Rose);
                            if (ThemePalette.SecondaryButton($"Del##dl_{p.Id}", new Vector2(44f, 24f)))
                            {
                                db.DeleteConfigProfile(p.Id);
                                onProfilesChanged();
                            }
                            ImGui.PopStyleColor();
                        }

                        string dateText = DateTime.TryParse(p.UpdatedAtUtc, out var dt) ? dt.ToLocalTime().ToString("yyyy-MM-dd") : p.UpdatedAtUtc;
                        ImGui.PushFont(imgui.MonoFont);
                        DrawColoredText(ThemePalette.TextSecondary, $"{p.GameId} · {p.FieldCount} fields · {dateText}");
                        ImGui.PopFont();
                    }
                    ImGui.EndChild();
                    ImGui.PopStyleColor();
                }
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private void RenderAdaptersTab(ImGuiController imgui, float availW)
    {
        const float gap = 12f;
        float cardW = MathF.Floor((availW - gap * 2f) / 3f);
        float lastCardW = availW - (cardW + gap) * 2f;
        for (int i = 0; i < GameAdapters.Length; i++)
        {
            var a = GameAdapters[i];
            int col = i % 3;
            float thisCardW = col == 2 ? lastCardW : cardW;
            if (col != 0) ImGui.SameLine(0f, gap);

            ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
            if (ImGui.BeginChild($"cl_ad_{a.Id}", new Vector2(thisCardW, 138f), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
            {
                ImGui.PushFont(imgui.HeadingFont);
                ImGui.TextUnformatted(ThemePalette.TrimToWidth(a.Name, thisCardW - 32f));
                ImGui.PopFont();
                DrawColoredText(a.Supported ? ThemePalette.Emerald : ThemePalette.TextSecondary, a.StatusLabel);
                ImGui.Dummy(new Vector2(0, 4f));
                ThemePalette.TextWrappedColored(ThemePalette.TextSecondary, a.FormatSummary);
            }
            ImGui.EndChild();
            ImGui.PopStyleColor();
        }
    }

    private void RenderOverwriteModal(string accentPreset, SqliteRepository db, Action onProfilesChanged)
    {
        if (_openOverwriteModal)
        {
            ImGui.OpenPopup("Confirm Profile Overwrite");
            _openOverwriteModal = false;
        }

        bool modalOpen = true;
        if (ImGui.BeginPopupModal("Confirm Profile Overwrite", ref modalOpen, ImGuiWindowFlags.AlwaysAutoResize))
        {
            ImGui.TextUnformatted($"Profile \"{_overwritePromptName}\" already exists. Confirm overwrite?");
            ImGui.Spacing();
            if (ThemePalette.PrimaryButton("Confirm Overwrite", accentPreset, new Vector2(160f, 32f)))
            {
                if (!string.IsNullOrWhiteSpace(_overwritePromptName))
                    SaveActiveProfileToDb(_overwritePromptName, db, onProfilesChanged);
                _overwritePromptName = null;
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            if (ImGui.Button("Cancel", new Vector2(100f, 32f)))
            {
                _overwritePromptName = null;
                ImGui.CloseCurrentPopup();
            }
            ImGui.EndPopup();
        }
    }

    private void LoadRobloxSample()
    {
        string fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "roblox_rivals_sample.txt");
        if (!File.Exists(fixturePath))
        {
            fixturePath = Path.Combine(AppContext.BaseDirectory, "Tests", "Fixtures", "roblox_rivals_sample.txt");
        }
        if (!File.Exists(fixturePath))
        {
            _statusMessage = $"Sample fixture not found at {fixturePath}";
            return;
        }

        var imported = ConfigFileImporter.ImportFromFile(fixturePath);
        _stagedFileName = imported.FileName;
        _stagedBytes = imported.RawBytes;
        _stagedRawText = imported.RawText;
        _statusMessage = $"Staged \"{imported.FileName}\" ({imported.ByteLength:N0} bytes). Inspect raw preview below, then click Decode & Analyze Configuration.";
    }

    private void ProcessStagedInput()
    {
        string name = string.IsNullOrWhiteSpace(_stagedFileName) ? "pasted_config.txt" : _stagedFileName.Trim();
        var imported = _stagedBytes is not null
            ? ConfigFileImporter.ImportFromBytes(name, _stagedBytes)
            : ConfigFileImporter.ImportFromText(name, _stagedRawText);

        var nextReport = AnalyzeImported(imported);
        _report = nextReport;

        if (nextReport.Fields.Count > 0)
        {
            _selectedFieldKey = nextReport.Fields[0].Key;
            _categoryIdx = 0;
            _confidenceIdx = 0;
            _statusMessage = $"Decoded {nextReport.Fields.Count} fields via {string.Join(" -> ", nextReport.Decode.AppliedSteps)}.";
        }
        else
        {
            _statusMessage = nextReport.Decode.ErrorMessage ?? nextReport.Parse.ErrorMessage ?? "Decoding did not produce fields.";
        }
    }

    private AnalyzedReport AnalyzeText(string fileName, string rawText) =>
        AnalyzeImported(ConfigFileImporter.ImportFromText(fileName, rawText));

    private AnalyzedReport AnalyzeImported(ImportedConfigFile imported)
    {
        var detection = ConfigFormatDetector.Analyze(imported.RawText);
        var decode = _decoder.Decode(imported.RawText, detection);
        var parse = decode.Success
            ? ConfigStructureParser.Parse(decode.DecodedText)
            : new ParseResult(false, "None", [], decode.ErrorMessage);
        IReadOnlyList<AnalyzedConfigField> fields = parse.Success
            ? _rivalsAdapter.Analyze(parse.Entries)
            : Array.Empty<AnalyzedConfigField>();

        return new AnalyzedReport(imported, detection, decode, parse, fields, _rivalsAdapter.AdapterId, _rivalsAdapter.GameName);
    }

    private void CloneBaselineForCompare()
    {
        if (_report is null || !_report.Parse.Success) return;

        var pairs = _report.Parse.Entries.Select(e =>
        {
            object? val = e.Key switch
            {
                "Camera FOV" => 103,
                "Camera Sensitivity" => 0.8,
                _ => e.RawValue
            };
            return new[] { e.Key, val };
        }).ToList();

        string json = JsonSerializer.Serialize(pairs, new JsonSerializerOptions { WriteIndented = true });
        _compareRightName = $"{_report.Imported.FileName} (Tuned B)";
        _compareRightText = json;
        _compareRightReport = AnalyzeText("tuned_compare.json", json);
        RecomputeComparison();
    }

    private void RecomputeComparison()
    {
        if (_report is not null && _compareRightReport is not null)
            _comparisonReport = ConfigComparator.Compare(_report.Fields, _compareRightReport.Fields);
        else
            _comparisonReport = null;
    }

    private void SaveActiveProfileToDb(string name, SqliteRepository db, Action onProfilesChanged)
    {
        if (_report is null || !_report.Parse.Success) return;
        string decodedJson = ConfigExporter.BuildDecodedTupleJson(_report.Parse.Entries);
        db.SaveConfigProfile(name, _report.AdapterId, _report.Imported.RawText, decodedJson, _report.Fields.Count);
        _statusMessage = $"Saved profile \"{name}\" to SQLite.";
        onProfilesChanged();
    }

    private void ApplyActiveReport(Func<IReadOnlyList<ParsedConfigEntry>, string, ConfigApplyResult> onApplyConfig)
    {
        if (_report is null || !_report.Parse.Success || _report.Parse.Entries.Count == 0)
            return;

        string label = string.IsNullOrWhiteSpace(_profileNameInput)
            ? Path.GetFileNameWithoutExtension(_report.Imported.FileName)
            : _profileNameInput.Trim();
        var res = onApplyConfig(_report.Parse.Entries, label);
        if (res.AppliedChanges.Count > 0)
        {
            string preview = string.Join(", ", res.AppliedChanges.Take(5));
            string extra = res.AppliedChanges.Count > 5 ? $" (+{res.AppliedChanges.Count - 5} more)" : string.Empty;
            _statusMessage = $"Applied \"{res.ProfileName}\" to ORBAIM & Combat: {preview}{extra}.";
        }
        else
        {
            _statusMessage = $"No matching ORBAIM camera/movement/crosshair keys found in \"{label}\".";
        }
    }

    private void LoadSavedProfile(SavedProfileRecord profile, bool switchToExplorer = true)
    {
        _stagedFileName = $"{profile.Name}.json";
        _stagedBytes = null;
        _stagedRawText = profile.DecodedJson;
        _report = AnalyzeText(_stagedFileName, profile.DecodedJson);
        _profileNameInput = profile.Name;
        if (_report.Fields.Count > 0) _selectedFieldKey = _report.Fields[0].Key;
        if (switchToExplorer) _activeTab = LabTab.Explorer;
        _statusMessage = $"Loaded saved profile \"{profile.Name}\".";
    }

    private static string[] GetCategories(AnalyzedReport report)
    {
        var list = new List<string> { "All" };
        foreach (var f in report.Fields)
        {
            if (!list.Contains(f.Category))
                list.Add(f.Category);
        }
        return [.. list];
    }

    private List<AnalyzedConfigField> GetFilteredFields(AnalyzedReport report, string category, int confidenceIdx)
    {
        string q = _searchQuery.Trim();
        return report.Fields.Where(f =>
        {
            if (category != "All" && !string.Equals(f.Category, category, StringComparison.Ordinal))
                return false;
            if (confidenceIdx == 1 && f.Confidence != MeaningConfidence.Confirmed) return false;
            if (confidenceIdx == 2 && f.Confidence != MeaningConfidence.Inferred) return false;
            if (confidenceIdx == 3 && f.Confidence != MeaningConfidence.Unknown) return false;
            if (string.IsNullOrEmpty(q)) return true;
            return f.Key.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   f.DisplayValue.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                   f.Category.Contains(q, StringComparison.OrdinalIgnoreCase);
        }).ToList();
    }

    private static Vector4 GetConfidenceColor(MeaningConfidence c) => c switch
    {
        MeaningConfidence.Confirmed => ThemePalette.Emerald,
        MeaningConfidence.Inferred => ThemePalette.Sky,
        _ => ThemePalette.Amber
    };

    private static void DrawColoredText(Vector4 color, string text)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextUnformatted(text);
        ImGui.PopStyleColor();
    }

    private static void RenderEmptyStateCard(
        string heading,
        string subtitle,
        string ctaLabel,
        string accentPreset,
        Action onCta,
        float availW)
    {
        const float boxH = 220f;
        ImGui.PushStyleColor(ImGuiCol.ChildBg, ThemePalette.BgCard);
        if (ImGui.BeginChild("cl_empty_state", new Vector2(availW, boxH), ImGuiChildFlags.Border, ImGuiWindowFlags.NoScrollbar))
        {
            var dl = ImGui.GetWindowDrawList();
            ThemePalette.DrawTopAccentStripe(dl, ImGui.GetWindowPos(), availW, ThemePalette.AccentSoft(accentPreset), 2f);

            float contentW = MathF.Min(480f, MathF.Max(240f, availW - 64f));
            ImGui.SetCursorPos(new Vector2((availW - contentW) * 0.5f, 44f));
            ImGui.BeginGroup();
            ImGui.TextUnformatted(heading);
            ImGui.Dummy(new Vector2(0, 4f));
            ThemePalette.TextWrappedColored(ThemePalette.TextSecondary, subtitle, ImGui.GetCursorPosX() + contentW);
            ImGui.Dummy(new Vector2(0, 12f));
            if (ThemePalette.PrimaryButton(ctaLabel, accentPreset, new Vector2(210f, 34f)))
                onCta();
            ImGui.EndGroup();
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }
}
