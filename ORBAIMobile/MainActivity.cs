using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Android.Widget;
using ORBAIMobile.Audio;
using ORBAIMobile.Configuration;
using ORBAIMobile.Core;
using ORBAIMobile.Engine;
using ORBAIMobile.Overlay;
using ORBAIMobile.Platform;
using ORBAIMobile.Scenarios;
using ORBAIMobile.Security;
using ORBAIMobile.Storage;
using ORBAIMobile.UI;

namespace ORBAIMobile;

[Activity(
    Label = "@string/app_name",
    MainLauncher = true,
    Exported = true,
    Theme = "@style/OrbaimTheme",
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.KeyboardHidden)]
public sealed class MainActivity : Activity
{
    private MobileDb _db = null!;
    private MobileAudioEngine _audio = null!;
    private MobileTrainingEngine _engine = null!;
    private MobileUpdaterService _updater = null!;
    private MobileOnlineRankService _online = null!;
    private UserSettings _settings = new();
    private ScenarioConfig _selectedScenario = ScenarioPresets.All[0];
    private NavSection _activeTab = NavSection.Home;

    private LinearLayout _root = null!;
    private LinearLayout _topBar = null!;
    private FrameLayout _contentArea = null!;
    private HorizontalScrollView _navScroll = null!;
    private TouchArenaView? _arenaView;

    private ConfigDecodeResult? _lastDecode;
    private string _rawConfigInput = string.Empty;
    private string _decodedJsonDraft = string.Empty;
    private string _reencodedOutput = string.Empty;
    private string _profileNameDraft = "Roblox Rivals Mobile";
    private string _configApplyStatus = string.Empty;
    private MobileOnlineSnapshot? _onlineSnapshot;
    private bool _onlineLoading;
    private IReadOnlyList<MobileReleaseEntry> _releaseCatalog = [];
    private MobileReleaseEntry? _availableUpdate;
    private string _catalogStatus = "Tap 'Load Published Releases' to inspect ORBAIMobile versions.";

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        string dbPath = System.IO.Path.Combine(FilesDir!.AbsolutePath, "orbaim.db");
        _db = new MobileDb(dbPath);
        _settings = _db.LoadSettings();

        _audio = new MobileAudioEngine();
        _audio.SetVolume(_settings.MasterVolume);

        _engine = new MobileTrainingEngine();
        _engine.HitOccurred += killed => _audio.PlayHit(killed);
        _engine.MissOccurred += () => _audio.PlayMiss();
        _engine.SlideOccurred += () => _audio.PlaySlide();
        _engine.PlayerDamaged += () => _audio.PlayDamage();
        _engine.SessionCompleted += () => _audio.PlayComplete();
        _engine.PreparePreview(_selectedScenario, ArenaMapCatalog.ResolveForScenario(_selectedScenario, _settings.SelectedMapId).Id);

        _updater = new MobileUpdaterService();
        _online = new MobileOnlineRankService();

        BuildRootShell();
        RenderCurrentTab();

        if (_settings.AutoCheckForUpdates)
            _ = AutoCheckOnStartupAsync();
    }

    protected override void OnResume()
    {
        base.OnResume();
        _arenaView?.OnResumeGl();
        if (_settings.OverlayEnabled && Android.Provider.Settings.CanDrawOverlays(this))
            MobileCrosshairOverlayService.RefreshOrStart(this);
    }

    protected override void OnPause()
    {
        base.OnPause();
        _arenaView?.OnPauseGl();
        if (_activeTab == NavSection.Play && _arenaView?.Phase == ArenaPhase.Running)
            _arenaView.PauseDrill();
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        _updater.Dispose();
        _online.Dispose();
        _db.Dispose();
    }

    private void SaveSettings(UserSettings next)
    {
        _settings = next;
        _db.SaveSettings(next);
        _audio.SetVolume(next.MasterVolume);
        if (next.OverlayEnabled && Android.Provider.Settings.CanDrawOverlays(this))
            MobileCrosshairOverlayService.RefreshOrStart(this);
        else if (!next.OverlayEnabled && MobileCrosshairOverlayService.IsRunning)
            MobileCrosshairOverlayService.StopOverlay(this);
    }

    private async Task AutoCheckOnStartupAsync()
    {
        var found = await _updater.CheckForUpdateAsync(_settings.IncludeBetaUpdates);
        if (found is not null)
        {
            _availableUpdate = found;
            RunOnUiThread(() => { if (_activeTab is NavSection.Home or NavSection.Settings) RenderCurrentTab(); });
        }
    }

    private void BuildRootShell()
    {
        _root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        _root.SetBackgroundColor(Android.Graphics.Color.Rgb(8, 12, 22));

        _topBar = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        _topBar.SetBackgroundColor(Android.Graphics.Color.Rgb(13, 19, 34));
        _topBar.SetPadding(Dp(14), Dp(10), Dp(14), Dp(10));
        _root.AddView(_topBar, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        _contentArea = new FrameLayout(this);
        _root.AddView(_contentArea, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));

        _navScroll = new HorizontalScrollView(this) { HorizontalScrollBarEnabled = false };
        _navScroll.SetBackgroundColor(Android.Graphics.Color.Rgb(12, 17, 30));
        _root.AddView(_navScroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        SetContentView(_root);
        RefreshChrome();
    }

    private void RefreshChrome()
    {
        bool inFullArena = _activeTab == NavSection.Play;
        _topBar.Visibility = inFullArena ? ViewStates.Gone : ViewStates.Visible;
        _navScroll.Visibility = inFullArena ? ViewStates.Gone : ViewStates.Visible;

        _topBar.RemoveAllViews();
        var title = MakeText("ORBAIMobile", 18, "#F8FAFC", bold: true);
        _topBar.AddView(title, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));

        var rank = RankCalculator.ResolveRank(_db.GetRankedProfile().Elo, _db.GetRankedProfile().MatchesPlayed);
        var verBadge = MakePill($"v{MobileManifestLogic.GetCurrentVersion()}", "#1E293B", "#94A3B8");
        var rankBadge = MakePill($"{rank.DisplayName} · {rank.Elo}", "#1E293B", rank.HexColor);
        _topBar.AddView(verBadge, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { RightMargin = Dp(6) });
        _topBar.AddView(rankBadge);

        var navRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        navRow.SetPadding(Dp(8), Dp(6), Dp(8), Dp(8));
        (NavSection Sec, string Label)[] tabs =
        [
            (NavSection.Home, "Home"),
            (NavSection.Training, "Scenarios"),
            (NavSection.Play, "3D Arena"),
            (NavSection.Ranked, "Ranked"),
            (NavSection.Leaderboards, "Top 100"),
            (NavSection.CrosshairOverlay, "Crosshair"),
            (NavSection.ConfigLab, "Config Lab"),
            (NavSection.Statistics, "Stats"),
            (NavSection.Settings, "Settings")
        ];
        foreach (var (sec, lbl) in tabs)
        {
            bool active = sec == _activeTab;
            var btn = MakeButton(lbl, active ? ColorUtils.AccentHex(_settings.AccentPreset) : "#172033", active ? "#FFFFFF" : "#94A3B8", 12f);
            btn.SetPadding(Dp(12), Dp(8), Dp(12), Dp(8));
            btn.Click += (_, _) => NavigateTo(sec);
            navRow.AddView(btn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { RightMargin = Dp(6) });
        }
        _navScroll.RemoveAllViews();
        _navScroll.AddView(navRow);
    }

    private void NavigateTo(NavSection section)
    {
        _activeTab = section;
        RefreshChrome();
        RenderCurrentTab();
    }

    private void LaunchScenario(ScenarioConfig scenario)
    {
        _selectedScenario = scenario;
        NavigateTo(NavSection.Play);
        _arenaView?.PrepareDrill(scenario);
    }

    private void RenderCurrentTab()
    {
        _contentArea.RemoveAllViews();
        if (_activeTab == NavSection.Play)
        {
            _arenaView ??= new TouchArenaView(
                this,
                _engine,
                () => _settings,
                SaveSettings,
                () => _db.IsRankedIntegrityValid(),
                (metrics, cfg, acReport, mode, cb) =>
                {
                    var outcome = _db.SaveSessionWithRank(metrics, cfg, acReport, mode);
                    RunOnUiThread(() => cb(outcome.IsPersonalBest, outcome.EloOutcome));
                },
                () => NavigateTo(NavSection.Training),
                () => _db.GetSavedProfiles());
            _contentArea.AddView(_arenaView, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            return;
        }

        var scroll = new ScrollView(this);
        var container = new LinearLayout(this) { Orientation = Orientation.Vertical };
        container.SetPadding(Dp(14), Dp(12), Dp(14), Dp(24));
        scroll.AddView(container);
        _contentArea.AddView(scroll, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        switch (_activeTab)
        {
            case NavSection.Home: BuildHomeView(container); break;
            case NavSection.Training: BuildScenariosView(container); break;
            case NavSection.Ranked: BuildRankedView(container); break;
            case NavSection.Leaderboards: BuildLeaderboardsView(container); break;
            case NavSection.CrosshairOverlay: BuildCrosshairView(container); break;
            case NavSection.ConfigLab: BuildConfigLabView(container); break;
            case NavSection.Statistics: BuildStatsView(container); break;
            case NavSection.Settings: BuildSettingsView(container); break;
        }
    }

    private void BuildHomeView(LinearLayout root)
    {
        var profile = _db.GetRankedProfile();
        var rank = RankCalculator.ResolveRank(profile.Elo, profile.MatchesPlayed);
        var sessions = _db.GetSessions(200);
        double avgAcc = sessions.Count > 0 ? sessions.Average(s => s.AccuracyPercent) : 0.0;

        var hero = MakeCard("#11182B", "#2E3B63");
        hero.AddView(MakeText("COMPETITIVE ANDROID AIM & MOVEMENT TRAINER", 11, "#818CF8", true));
        hero.AddView(MakeText("ORBAIMobile Command Hub", 22, "#F8FAFC", true));
        hero.AddView(MakeText($"Rank: {rank.DisplayName} ({rank.Elo} ELO)  ·  Peak: {profile.PeakElo} ELO  ·  Runs: {sessions.Count}  ·  Avg Acc: {avgAcc:F1}%", 13, "#CBD5E1"));

        var startBtn = MakeButton($"Launch {_selectedScenario.Name} ({(_settings.PlayMode == SessionPlayMode.Normal ? "Normal" : "Ranked")})", ColorUtils.AccentHex(_settings.AccentPreset), "#FFFFFF", 14f);
        startBtn.Click += (_, _) => LaunchScenario(_selectedScenario);
        hero.AddView(startBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(10) });

        if (_availableUpdate is not null)
        {
            var updBtn = MakeButton($"Update Available: {_availableUpdate.TagName} (Tap to Install)", "#15803D", "#FFFFFF", 13f);
            updBtn.Click += (_, _) => NavigateTo(NavSection.Settings);
            hero.AddView(updBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(8) });
        }
        root.AddView(hero, CardMargin());

        var gridCard = MakeCard("#11182B", "#26324E");
        gridCard.AddView(MakeText("QUICK LAUNCH DRILLS", 12, "#818CF8", true));
        foreach (string id in new[] { "Gridshot", "TacticalSlideCombat", "Tracking", "SniperPractice", "DummyPractice" })
        {
            var sc = ScenarioPresets.All.First(s => s.Id == id);
            var b = MakeButton($"{sc.Name} · {sc.Difficulty} ({sc.Category})", "#1B253D", "#E2E8F0", 13f);
            b.Click += (_, _) => LaunchScenario(sc);
            gridCard.AddView(b, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) });
        }
        root.AddView(gridCard, CardMargin());
    }

    private void BuildScenariosView(LinearLayout root)
    {
        var loadoutCard = MakeCard("#11182B", "#2E3B63");
        loadoutCard.AddView(MakeText("PRE-GAME LOADOUT & MATCH MODE", 12, "#818CF8", true));

        var modeRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var rBtn = MakeButton("Ranked (ELO Active)", _settings.PlayMode == SessionPlayMode.Ranked ? "#B45309" : "#1E293B", "#FFFFFF", 12f);
        var nBtn = MakeButton("Normal (Unranked)", _settings.PlayMode == SessionPlayMode.Normal ? "#0369A1" : "#1E293B", "#FFFFFF", 12f);
        rBtn.Click += (_, _) => { SaveSettings(_settings with { PlayMode = SessionPlayMode.Ranked }); RenderCurrentTab(); };
        nBtn.Click += (_, _) => { SaveSettings(_settings with { PlayMode = SessionPlayMode.Normal }); RenderCurrentTab(); };
        modeRow.AddView(rBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f) { RightMargin = Dp(6) });
        modeRow.AddView(nBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        loadoutCard.AddView(modeRow, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) });

        var resolvedWpn = WeaponCatalog.ResolveForScenario(_selectedScenario, _settings.Weapon);
        string wpnText = _settings.Weapon.AutoMatchScenario ? $"Weapon: Auto ({WeaponCatalog.GetDisplayName(resolvedWpn)})" : $"Weapon: {WeaponCatalog.GetDisplayName(resolvedWpn)}";
        var wpnBtn = MakeButton($"{wpnText}  ▸", "#1B253D", "#E2E8F0", 13f);
        wpnBtn.Click += (_, _) =>
        {
            int next = (WeaponCatalog.GetChoiceIndex(_settings.Weapon) + 1) % WeaponCatalog.ChoiceLabels.Length;
            SaveSettings(_settings with { Weapon = WeaponCatalog.ApplyChoiceIndex(_settings.Weapon, next) });
            RenderCurrentTab();
        };
        loadoutCard.AddView(wpnBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(8) });

        var resolvedMap = ArenaMapCatalog.ResolveForScenario(_selectedScenario, _settings.SelectedMapId);
        string mapText = string.Equals(_settings.SelectedMapId, "Auto", StringComparison.OrdinalIgnoreCase) ? $"Map: Auto ({resolvedMap.Name})" : $"Map: {resolvedMap.Name}";
        var mapBtn = MakeButton($"{mapText}  ▸", "#1B253D", "#E2E8F0", 13f);
        mapBtn.Click += (_, _) =>
        {
            var all = ArenaMapCatalog.All;
            int idx = string.Equals(_settings.SelectedMapId, "Auto", StringComparison.OrdinalIgnoreCase) ? -1
                : all.ToList().FindIndex(m => string.Equals(m.Id.ToString(), _settings.SelectedMapId, StringComparison.OrdinalIgnoreCase));
            string nextId = idx + 1 >= all.Count ? "Auto" : all[idx + 1].Id.ToString();
            SaveSettings(_settings with { SelectedMapId = nextId });
            RenderCurrentTab();
        };
        loadoutCard.AddView(mapBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) });

        var launchBtn = MakeButton($"Enter 3D Arena — {_selectedScenario.Name}", ColorUtils.AccentHex(_settings.AccentPreset), "#FFFFFF", 14f);
        launchBtn.Click += (_, _) => LaunchScenario(_selectedScenario);
        loadoutCard.AddView(launchBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(10) });
        root.AddView(loadoutCard, CardMargin());

        foreach (var sc in ScenarioPresets.All)
        {
            bool sel = sc.Id == _selectedScenario.Id;
            var c = MakeCard(sel ? "#18223D" : "#11182B", sel ? "#6366F1" : "#25314B");
            c.AddView(MakeText($"{sc.Name}  [{sc.Category} · {sc.Difficulty}]", 15, "#F8FAFC", true));
            c.AddView(MakeText(sc.Description, 12, "#94A3B8"));
            int best = _db.GetBestScore(sc.Name);
            c.AddView(MakeText($"Default Weapon: {WeaponCatalog.GetDisplayName(sc.PreferredWeapon)} · Best Score: {best:N0}", 11, "#818CF8"));
            var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            var selectB = MakeButton(sel ? "Selected" : "Select", sel ? "#4338CA" : "#1E293B", "#FFFFFF", 12f);
            var playB = MakeButton("Play Now", "#4F46E5", "#FFFFFF", 12f);
            selectB.Click += (_, _) => { _selectedScenario = sc; RenderCurrentTab(); };
            playB.Click += (_, _) => LaunchScenario(sc);
            row.AddView(selectB, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f) { RightMargin = Dp(6) });
            row.AddView(playB, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            c.AddView(row, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) });
            root.AddView(c, CardMargin());
        }
    }

    private void BuildRankedView(LinearLayout root)
    {
        var profile = _db.GetRankedProfile();
        var rank = RankCalculator.ResolveRank(profile.Elo, profile.MatchesPlayed);

        var card = MakeCard("#11182B", rank.HexColor);
        card.AddView(MakeText($"CURRENT RANK: {rank.DisplayName}", 20, rank.HexColor, true));
        card.AddView(MakeText($"Division: {rank.DivisionGroup}  ·  ELO: {rank.Elo}  ·  Peak: {profile.PeakElo}  ·  Ranked Matches: {profile.MatchesPlayed}", 13, "#E2E8F0"));
        card.AddView(MakeText($"Database Seal: {(_db.IsRankedIntegrityValid() ? "Verified Intact" : "Tamper Detected")}", 12, _db.IsRankedIntegrityValid() ? "#34D399" : "#EF4444"));
        root.AddView(card, CardMargin());

        var ladderCard = MakeCard("#11182B", "#26324E");
        ladderCard.AddView(MakeText("21-TIER COMPETITIVE LADDER", 12, "#818CF8", true));
        foreach (var tier in RankCalculator.Ladder)
        {
            bool cur = tier.Tier == rank.Tier;
            ladderCard.AddView(MakeText($"{(cur ? "▶ " : "   ")}{tier.Name,-14}  ({tier.MinElo}–{tier.NextThresholdElo} ELO)", 12, cur ? tier.HexColor : "#94A3B8", cur));
        }
        root.AddView(ladderCard, CardMargin());
    }

    private void BuildLeaderboardsView(LinearLayout root)
    {
        var profile = _db.GetRankedProfile();
        var sessions = _db.GetSessions(200);
        double avgAcc = sessions.Count > 0 ? sessions.Average(s => s.AccuracyPercent) : 0.0;

        var onlineCard = MakeCard("#11182B", "#F59E0B");
        onlineCard.AddView(MakeText("ONLINE ARCHNEMESIS TOP 100", 14, "#F59E0B", true));

        var handleEdit = new EditText(this) { Text = _settings.OnlineRank.PlayerHandle, Hint = "Player Handle" };
        handleEdit.SetTextColor(Android.Graphics.Color.White);
        onlineCard.AddView(handleEdit);

        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var syncBtn = MakeButton(_onlineLoading ? "Syncing..." : "Sync Top 100", "#4F46E5", "#FFFFFF", 12f);
        syncBtn.Click += async (_, _) =>
        {
            SaveSettings(_settings with { OnlineRank = _settings.OnlineRank with { PlayerHandle = handleEdit.Text ?? "ORBAIM_Mobile" } });
            _onlineLoading = true;
            RenderCurrentTab();
            _onlineSnapshot = await _online.RefreshAsync(_settings.OnlineRank.PlayerHandle, profile, avgAcc, AntiCheatMonitor.CreateCleanBaseline(_db.IsRankedIntegrityValid()));
            _onlineLoading = false;
            RunOnUiThread(RenderCurrentTab);
        };
        var submitBtn = MakeButton("Submit Claim", "#D97706", "#FFFFFF", 12f);
        submitBtn.Click += (_, _) =>
        {
            string h = handleEdit.Text ?? "ORBAIM_Mobile";
            string payload = _online.BuildSignedClaimPayload(h, profile, avgAcc, AntiCheatMonitor.CreateCleanBaseline(_db.IsRankedIntegrityValid()));
            CopyToClipboard("ORBAIM Claim", payload);
            MobileOnlineRankService.OpenSubmissionInBrowser(this, h, profile, payload);
        };
        row.AddView(syncBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f) { RightMargin = Dp(6) });
        row.AddView(submitBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        onlineCard.AddView(row, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) });

        if (_onlineSnapshot is not null)
        {
            onlineCard.AddView(MakeText(_onlineSnapshot.StatusMessage, 12, "#CBD5E1"));
            foreach (var e in _onlineSnapshot.Entries.Take(25))
                onlineCard.AddView(MakeText($"#{e.Standing}  {e.PlayerHandle}  ·  {e.Elo} ELO  ·  {e.AvgAccuracy:F1}%  [{e.AntiCheatBadge}]", 12, e.IsLocalPlayer ? "#F59E0B" : "#94A3B8", e.IsLocalPlayer));
        }
        root.AddView(onlineCard, CardMargin());

        var localCard = MakeCard("#11182B", "#26324E");
        localCard.AddView(MakeText("LOCAL TOP RUNS", 12, "#818CF8", true));
        foreach (var r in _db.GetTopRuns(15))
            localCard.AddView(MakeText($"{r.ScenarioName} ({r.PlayMode}) — {r.Score:N0} pts · {r.AccuracyPercent:F1}% · [{r.AntiCheatStatus}]", 12, "#CBD5E1"));
        root.AddView(localCard, CardMargin());
    }

    private void BuildCrosshairView(LinearLayout root)
    {
        var cfg = _settings.Crosshair;
        var card = MakeCard("#11182B", "#2E3B63");
        card.AddView(MakeText("FLOATING SYSTEM CROSSHAIR OVERLAY", 13, "#818CF8", true));

        bool hasPerm = Android.Provider.Settings.CanDrawOverlays(this);
        card.AddView(MakeText(hasPerm ? "Overlay Permission: Granted" : "Overlay Permission: Required to float over other games", 12, hasPerm ? "#34D399" : "#FBBF24"));

        if (!hasPerm)
        {
            var permBtn = MakeButton("Grant 'Display Over Other Apps' Permission", "#D97706", "#FFFFFF", 13f);
            permBtn.Click += (_, _) =>
            {
                var i = new Intent(Android.Provider.Settings.ActionManageOverlayPermission, Android.Net.Uri.Parse($"package:{PackageName}"));
                StartActivity(i);
            };
            card.AddView(permBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) });
        }

        var overlaySw = new Android.Widget.Switch(this) { Text = "Enable Floating Overlay Service", Checked = _settings.OverlayEnabled };
        overlaySw.SetTextColor(Android.Graphics.Color.White);
        overlaySw.CheckedChange += (_, ev) => SaveSettings(_settings with { OverlayEnabled = ev.IsChecked });
        card.AddView(overlaySw);

        string[] shapes = ["Classic", "Dot", "T-Shape", "Circle", "Square", "Chevron"];
        var shapeBtn = MakeButton($"Shape: {cfg.Shape}  ▸", "#1B253D", "#E2E8F0", 13f);
        shapeBtn.Click += (_, _) =>
        {
            int idx = (Array.IndexOf(shapes, cfg.Shape) + 1) % shapes.Length;
            SaveSettings(_settings with { Crosshair = cfg with { Shape = shapes[idx] } });
            RenderCurrentTab();
        };
        card.AddView(shapeBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) });

        AddSlider(card, $"Scale ({cfg.Scale:F2}x)", 35, 300, (int)(cfg.Scale * 100), v => SaveSettings(_settings with { Crosshair = _settings.Crosshair with { Scale = v / 100f } }));
        AddSlider(card, $"Bar Length ({cfg.BarLength:F0} px)", 2, 28, (int)cfg.BarLength, v => SaveSettings(_settings with { Crosshair = _settings.Crosshair with { BarLength = v } }));
        AddSlider(card, $"Bar Gap ({cfg.BarGap:F0} px)", 0, 24, (int)cfg.BarGap, v => SaveSettings(_settings with { Crosshair = _settings.Crosshair with { BarGap = v } }));

        string[] palette = ["#818CF8", "#22D3EE", "#34D399", "#F59E0B", "#F43F5E", "#FFFFFF"];
        var colBtn = MakeButton($"Cycle Bar Color ({cfg.BarColor})", "#1B253D", cfg.BarColor, 13f);
        colBtn.Click += (_, _) =>
        {
            int idx = (Array.IndexOf(palette, cfg.BarColor) + 1) % palette.Length;
            SaveSettings(_settings with { Crosshair = cfg with { BarColor = palette[idx] } });
            RenderCurrentTab();
        };
        card.AddView(colBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(8) });
        root.AddView(card, CardMargin());
    }

    private void BuildConfigLabView(LinearLayout root)
    {
        var card = MakeCard("#11182B", "#2E3B63");
        card.AddView(MakeText("ROBLOX RIVALS / GAME CONFIG DECODER & APPLIER", 13, "#818CF8", true));

        var rawEdit = new EditText(this) { Text = _rawConfigInput, Hint = "Paste Roblox Rivals encoded string, Base64, Hex, INI, or JSON..." };
        rawEdit.SetTextColor(Android.Graphics.Color.White);
        rawEdit.SetMinLines(3);
        card.AddView(rawEdit);

        var btnRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var decBtn = MakeButton("Decode", "#4F46E5", "#FFFFFF", 12f);
        var sampleBtn = MakeButton("Load Rivals Sample", "#334155", "#E2E8F0", 12f);
        var encBtn = MakeButton("Re-Encode", "#0369A1", "#FFFFFF", 12f);
        btnRow.AddView(decBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f) { RightMargin = Dp(4) });
        btnRow.AddView(sampleBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1.2f) { RightMargin = Dp(4) });
        btnRow.AddView(encBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        card.AddView(btnRow);

        var outEdit = new EditText(this) { Text = string.IsNullOrEmpty(_reencodedOutput) ? _decodedJsonDraft : _reencodedOutput };
        outEdit.SetTextColor(Android.Graphics.Color.Rgb(167, 243, 208));
        outEdit.SetMinLines(4);
        card.AddView(outEdit);

        var nameEdit = new EditText(this) { Text = _profileNameDraft, Hint = "Profile Name" };
        nameEdit.SetTextColor(Android.Graphics.Color.White);
        card.AddView(nameEdit);

        var actRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var applyBtn = MakeButton("Apply to ORBAIMobile & Combat", "#059669", "#FFFFFF", 12f);
        var saveProfBtn = MakeButton("Save Profile", "#4338CA", "#FFFFFF", 12f);
        actRow.AddView(applyBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1.4f) { RightMargin = Dp(6) });
        actRow.AddView(saveProfBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        card.AddView(actRow, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(4) });

        decBtn.Click += (_, _) =>
        {
            _rawConfigInput = rawEdit.Text ?? string.Empty;
            _lastDecode = ConfigLabDecoder.Decode(_rawConfigInput);
            _decodedJsonDraft = _lastDecode.PrettyJson;
            _reencodedOutput = string.Empty;
            _configApplyStatus = string.Empty;
            RenderCurrentTab();
        };
        sampleBtn.Click += (_, _) =>
        {
            _rawConfigInput = ConfigLabDecoder.SampleRivalsEncoded;
            _lastDecode = ConfigLabDecoder.Decode(_rawConfigInput);
            _decodedJsonDraft = _lastDecode.PrettyJson;
            _reencodedOutput = string.Empty;
            _profileNameDraft = "Roblox Rivals Sample";
            _configApplyStatus = "Loaded encoded Roblox Rivals preset.";
            RenderCurrentTab();
        };
        encBtn.Click += (_, _) =>
        {
            _decodedJsonDraft = outEdit.Text ?? string.Empty;
            _reencodedOutput = ConfigLabDecoder.EncodeRobloxRivals(_decodedJsonDraft);
            CopyToClipboard("Rivals Config", _reencodedOutput);
            RenderCurrentTab();
        };
        applyBtn.Click += (_, _) =>
        {
            _profileNameDraft = string.IsNullOrWhiteSpace(nameEdit.Text) ? "Custom Config" : nameEdit.Text.Trim();
            string candidate = !string.IsNullOrWhiteSpace(outEdit.Text) ? outEdit.Text! : (rawEdit.Text ?? string.Empty);
            var dec = ConfigLabDecoder.Decode(candidate);
            if (!dec.Success && _lastDecode is { Success: true })
                dec = _lastDecode;
            if (!dec.Success)
            {
                _configApplyStatus = "Decode a valid configuration first before applying.";
                RenderCurrentTab();
                return;
            }
            _lastDecode = dec;
            var res = MobileConfigApplier.Apply(dec, _settings, _profileNameDraft);
            SaveSettings(res.UpdatedSettings);
            _configApplyStatus = res.AppliedChanges.Count > 0
                ? $"Applied '{res.ProfileName}': {string.Join(", ", res.AppliedChanges.Take(5))}"
                : $"Applied '{res.ProfileName}' (profile active).";
            RenderCurrentTab();
        };
        saveProfBtn.Click += (_, _) =>
        {
            _profileNameDraft = string.IsNullOrWhiteSpace(nameEdit.Text) ? "Roblox Rivals Profile" : nameEdit.Text.Trim();
            _rawConfigInput = rawEdit.Text ?? _rawConfigInput;
            string jsonToSave = !string.IsNullOrWhiteSpace(_decodedJsonDraft) ? _decodedJsonDraft : (outEdit.Text ?? string.Empty);
            var dec = ConfigLabDecoder.Decode(string.IsNullOrWhiteSpace(jsonToSave) ? _rawConfigInput : jsonToSave);
            if (!dec.Success)
            {
                _configApplyStatus = "Cannot save profile: decode valid config first.";
                RenderCurrentTab();
                return;
            }
            _lastDecode = dec;
            _decodedJsonDraft = dec.PrettyJson;
            _db.SaveConfigProfile(_profileNameDraft, dec.DetectedFormat, _rawConfigInput, dec.PrettyJson, dec.Fields.Count);
            _configApplyStatus = $"Saved profile '{_profileNameDraft}' ({dec.Fields.Count} keys) to SQLite.";
            RenderCurrentTab();
        };

        if (!string.IsNullOrEmpty(_configApplyStatus))
            card.AddView(MakeText(_configApplyStatus, 12, "#34D399", true));

        if (_lastDecode is not null)
        {
            card.AddView(MakeText(_lastDecode.Success ? $"Detected: {_lastDecode.DetectedFormat} ({_lastDecode.Fields.Count} fields)" : _lastDecode.ErrorMessage, 12, _lastDecode.Success ? "#34D399" : "#F87171"));
            foreach (var f in _lastDecode.Fields.Take(12))
                card.AddView(MakeText($"• {f.Key} = {f.Value}  —  {f.Explanation}", 11, "#94A3B8"));
        }
        root.AddView(card, CardMargin());

        var profiles = _db.GetSavedProfiles();
        var profCard = MakeCard("#11182B", "#26324E");
        profCard.AddView(MakeText($"SAVED CONFIG PROFILES ({profiles.Count})", 13, "#818CF8", true));
        if (profiles.Count == 0)
            profCard.AddView(MakeText("No saved profiles yet. Decode or load sample above and tap 'Save Profile'.", 12, "#94A3B8"));
        foreach (var prof in profiles)
        {
            bool isActive = string.Equals(_settings.ActiveConfigProfileName, prof.Name, StringComparison.OrdinalIgnoreCase);
            profCard.AddView(MakeText($"{prof.Name} ({prof.FieldCount} keys){(isActive ? " · ACTIVE" : "")}", 13, isActive ? "#34D399" : "#E2E8F0", true));
            var pRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            var useBtn = MakeButton("Apply", "#059669", "#FFFFFF", 11f);
            var loadBtn = MakeButton("Inspect", "#334155", "#FFFFFF", 11f);
            var delBtn = MakeButton("Delete", "#7F1D1D", "#FFFFFF", 11f);
            useBtn.Click += (_, _) =>
            {
                var res = MobileConfigApplier.ApplyFromProfile(prof, _settings);
                SaveSettings(res.UpdatedSettings);
                _configApplyStatus = $"Applied profile '{prof.Name}' ({res.AppliedChanges.Count} updated settings).";
                RenderCurrentTab();
            };
            loadBtn.Click += (_, _) =>
            {
                _profileNameDraft = prof.Name;
                _rawConfigInput = string.IsNullOrWhiteSpace(prof.OriginalText) ? prof.DecodedJson : prof.OriginalText;
                _lastDecode = ConfigLabDecoder.Decode(string.IsNullOrWhiteSpace(prof.DecodedJson) ? _rawConfigInput : prof.DecodedJson);
                _decodedJsonDraft = _lastDecode.PrettyJson;
                _reencodedOutput = string.Empty;
                RenderCurrentTab();
            };
            delBtn.Click += (_, _) =>
            {
                _db.DeleteConfigProfile(prof.Id);
                RenderCurrentTab();
            };
            pRow.AddView(useBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f) { RightMargin = Dp(4) });
            pRow.AddView(loadBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f) { RightMargin = Dp(4) });
            pRow.AddView(delBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            profCard.AddView(pRow, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(8) });
        }
        root.AddView(profCard, CardMargin());
    }

    private void BuildStatsView(LinearLayout root)
    {
        var card = MakeCard("#11182B", "#26324E");
        card.AddView(MakeText("RECENT TRAINING HISTORY", 13, "#818CF8", true));
        var sessions = _db.GetSessions(40);
        if (sessions.Count == 0)
            card.AddView(MakeText("Complete any drill to populate Mobile SQLite telemetry.", 12, "#94A3B8"));
        foreach (var s in sessions)
            card.AddView(MakeText($"{s.ScenarioName} [{s.PlayMode}] · {s.Score:N0} pts · {s.AccuracyPercent:F1}% · ELO {s.EloBefore}→{s.EloAfter} ({(s.EloDelta >= 0 ? "+" : "")}{s.EloDelta})", 12, "#CBD5E1"));
        root.AddView(card, CardMargin());
    }

    private void BuildSettingsView(LinearLayout root)
    {
        var ctrlCard = MakeCard("#11182B", "#2E3B63");
        ctrlCard.AddView(MakeText("TOUCH CONTROLS, MOVEMENT & CAMERA", 13, "#818CF8", true));
        if (!string.IsNullOrWhiteSpace(_settings.ActiveConfigProfileName))
        {
            ctrlCard.AddView(MakeText($"Active Config Profile: {_settings.ActiveConfigProfileName}", 12, "#34D399", true));
            var clearTagBtn = MakeButton("Clear Active Profile Tag", "#1E293B", "#CBD5E1", 11f);
            clearTagBtn.Click += (_, _) => { SaveSettings(_settings with { ActiveConfigProfileName = string.Empty }); RenderCurrentTab(); };
            ctrlCard.AddView(clearTagBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(6) });
        }

        AddSlider(ctrlCard, $"Touch Sensitivity ({_settings.Controls.TouchSensitivity:F2})", 25, 400, (int)(_settings.Controls.TouchSensitivity * 100),
            v => SaveSettings(_settings with { Controls = _settings.Controls with { TouchSensitivity = v / 100.0 } }));
        AddSlider(ctrlCard, $"Horizontal Sensitivity X ({_settings.Controls.SensitivityX:F2}x)", 25, 300, (int)(_settings.Controls.SensitivityX * 100),
            v => SaveSettings(_settings with { Controls = _settings.Controls with { SensitivityX = v / 100f } }));
        AddSlider(ctrlCard, $"Vertical Sensitivity Y ({_settings.Controls.SensitivityY:F2}x)", 25, 300, (int)(_settings.Controls.SensitivityY * 100),
            v => SaveSettings(_settings with { Controls = _settings.Controls with { SensitivityY = v / 100f } }));
        AddSlider(ctrlCard, $"Field of View ({_settings.Fov:F0}°)", 70, 120, (int)_settings.Fov,
            v => SaveSettings(_settings with { Fov = v }));
        AddSlider(ctrlCard, $"ADS Sensitivity Ratio ({_settings.Controls.AdsSensitivityMultiplier:F2}x)", 20, 150, (int)(_settings.Controls.AdsSensitivityMultiplier * 100),
            v => SaveSettings(_settings with { Controls = _settings.Controls with { AdsSensitivityMultiplier = v / 100f } }));
        AddSlider(ctrlCard, $"ADS FOV Multiplier ({_settings.Controls.AdsFovMultiplier:F2}x)", 45, 98, (int)(_settings.Controls.AdsFovMultiplier * 100),
            v => SaveSettings(_settings with { Controls = _settings.Controls with { AdsFovMultiplier = v / 100f } }));
        AddSlider(ctrlCard, $"Walk / Sprint Move Speed ({_settings.Controls.MoveSpeed:F1})", 45, 120, (int)(_settings.Controls.MoveSpeed * 10),
            v => SaveSettings(_settings with { Controls = _settings.Controls with { MoveSpeed = v / 10f } }));
        AddSlider(ctrlCard, $"Slide Boost Speed ({_settings.Controls.SlideBoostSpeed:F1})", 85, 220, (int)(_settings.Controls.SlideBoostSpeed * 10),
            v => SaveSettings(_settings with { Controls = _settings.Controls with { SlideBoostSpeed = v / 10f } }));
        AddSlider(ctrlCard, $"Audio Volume ({(int)(_settings.MasterVolume * 100)}%)", 0, 100, (int)(_settings.MasterVolume * 100),
            v => SaveSettings(_settings with { MasterVolume = v / 100f }));

        AddSwitch(ctrlCard, "Easy Slide (One-Tap Forward Lunge vs Hold)", _settings.Controls.EasySlide,
            ch => SaveSettings(_settings with { Controls = _settings.Controls with { EasySlide = ch } }));
        AddSwitch(ctrlCard, "Auto Sprint (Full Walk Speed in Combat)", _settings.Controls.AutoSprint,
            ch => SaveSettings(_settings with { Controls = _settings.Controls with { AutoSprint = ch } }));
        AddSwitch(ctrlCard, "Invert Touch Pitch (Y-Axis)", _settings.Controls.InvertY,
            ch => SaveSettings(_settings with { Controls = _settings.Controls with { InvertY = ch } }));
        AddSwitch(ctrlCard, "Toggle ADS (Off = Hold ADS Button)", _settings.Controls.AdsModeToggle,
            ch => SaveSettings(_settings with { Controls = _settings.Controls with { AdsModeToggle = ch } }));
        AddSwitch(ctrlCard, "Auto-Fire While ADS Held", _settings.Controls.AutoFireOnAds,
            ch => SaveSettings(_settings with { Controls = _settings.Controls with { AutoFireOnAds = ch } }));
        AddSwitch(ctrlCard, "Left-Handed Touch Controls (Mirror HUD)", _settings.Controls.LeftHandedControls,
            ch => SaveSettings(_settings with { Controls = _settings.Controls with { LeftHandedControls = ch } }));
        root.AddView(ctrlCard, CardMargin());

        var updCard = MakeCard("#11182B", "#F59E0B");
        updCard.AddView(MakeText("APK UPDATES, BETA OPT-IN & ROLLBACK", 13, "#F59E0B", true));
        updCard.AddView(MakeText($"Installed: ORBAIMobile v{MobileManifestLogic.GetCurrentVersion()}", 12, "#E2E8F0"));
        updCard.AddView(MakeText(_updater.Snapshot.StatusMessage, 12, "#94A3B8"));

        var betaSw = new Android.Widget.Switch(this) { Text = "Receive -beta Pre-Release APK Updates", Checked = _settings.IncludeBetaUpdates };
        betaSw.SetTextColor(Android.Graphics.Color.White);
        betaSw.CheckedChange += (_, ev) => SaveSettings(_settings with { IncludeBetaUpdates = ev.IsChecked });
        updCard.AddView(betaSw);

        var checkBtn = MakeButton("Check GitHub Releases", "#4F46E5", "#FFFFFF", 13f);
        checkBtn.Click += async (_, _) =>
        {
            _availableUpdate = await _updater.CheckForUpdateAsync(_settings.IncludeBetaUpdates);
            RunOnUiThread(RenderCurrentTab);
        };
        updCard.AddView(checkBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(8) });

        if (_availableUpdate is not null)
        {
            var instBtn = MakeButton($"Download & Install {_availableUpdate.TagName}", "#15803D", "#FFFFFF", 13f);
            instBtn.Click += async (_, _) =>
            {
                string? path = await _updater.DownloadAndPrepareApkAsync(this, _availableUpdate);
                if (!string.IsNullOrEmpty(path))
                    RunOnUiThread(() => MobileUpdaterService.LaunchApkInstallIntent(this, path));
                else
                    RunOnUiThread(RenderCurrentTab);
            };
            updCard.AddView(instBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) });
        }

        updCard.AddView(MakeText("OPT-IN VERSION SWITCHER & DOWNGRADE", 11, "#FBBF24", true));
        var loadRelBtn = MakeButton("Load Published Releases", "#1E293B", "#E2E8F0", 12f);
        loadRelBtn.Click += async (_, _) =>
        {
            try
            {
                _releaseCatalog = await _updater.FetchMobileReleasesAsync(forceRefresh: true);
                _catalogStatus = _releaseCatalog.Count > 0 ? $"Loaded {_releaseCatalog.Count} ORBAIMobile release(s)." : "No published ORBAIMobile releases found yet.";
            }
            catch (Exception ex)
            {
                _catalogStatus = $"Could not load release list: {ex.Message}";
            }
            RunOnUiThread(RenderCurrentTab);
        };
        updCard.AddView(loadRelBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(6) });
        updCard.AddView(MakeText(_catalogStatus, 11, "#94A3B8"));

        foreach (var rel in _releaseCatalog)
        {
            int cmp = MobileManifestLogic.CompareVersions(rel.VersionLabel, MobileManifestLogic.GetCurrentVersion());
            string actionTag = cmp == 0 ? "Reinstall" : (cmp < 0 ? "Downgrade" : "Install");
            var rb = MakeButton($"{rel.TagName} {(rel.IsPrerelease ? "[Beta]" : "[Stable]")} — {actionTag}", cmp < 0 ? "#92400E" : "#1B253D", "#FFFFFF", 12f);
            rb.Click += async (_, _) =>
            {
                string? path = await _updater.DownloadAndPrepareApkAsync(this, rel);
                if (!string.IsNullOrEmpty(path))
                    RunOnUiThread(() => MobileUpdaterService.LaunchApkInstallIntent(this, path));
                else
                    RunOnUiThread(RenderCurrentTab);
            };
            updCard.AddView(rb, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(4) });
        }

        root.AddView(updCard, CardMargin());
    }

    private void AddSlider(LinearLayout parent, string label, int min, int max, int current, Action<int> onChanged)
    {
        var tv = MakeText(label, 12, "#CBD5E1");
        parent.AddView(tv);
        var seek = new SeekBar(this) { Max = max - min, Progress = Math.Clamp(current - min, 0, max - min) };
        seek.StopTrackingTouch += (_, _) => onChanged(min + seek.Progress);
        parent.AddView(seek);
    }

    private void AddSwitch(LinearLayout parent, string label, bool checkedState, Action<bool> onChanged)
    {
        var sw = new Android.Widget.Switch(this) { Text = label, Checked = checkedState };
        sw.SetTextColor(Android.Graphics.Color.Rgb(226, 232, 240));
        sw.TextSize = 12.5f;
        sw.CheckedChange += (_, ev) => onChanged(ev.IsChecked);
        parent.AddView(sw, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(4) });
    }

    private void CopyToClipboard(string label, string text)
    {
        var cm = GetSystemService(ClipboardService)?.JavaCast<ClipboardManager>();
        if (cm is not null)
            cm.PrimaryClip = ClipData.NewPlainText(label, text);
        Toast.MakeText(this, "Copied to clipboard", ToastLength.Short)?.Show();
    }

    private LinearLayout MakeCard(string bgHex, string borderHex)
    {
        var l = new LinearLayout(this) { Orientation = Orientation.Vertical };
        l.SetPadding(Dp(14), Dp(12), Dp(14), Dp(12));
        var d = new Android.Graphics.Drawables.GradientDrawable();
        d.SetColor(ColorUtils.ParseArgb(bgHex));
        d.SetStroke(Dp(1), Android.Content.Res.ColorStateList.ValueOf(new Android.Graphics.Color(ColorUtils.ParseArgb(borderHex))));
        d.SetCornerRadius(Dp(10));
        l.Background = d;
        return l;
    }

    private LinearLayout.LayoutParams CardMargin() => new(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(10) };

    private TextView MakeText(string text, float sp, string hex, bool bold = false)
    {
        var tv = new TextView(this) { Text = text, TextSize = sp };
        if (bold) tv.SetTypeface(null, TypefaceStyle.Bold);
        tv.SetTextColor(new Android.Graphics.Color(ColorUtils.ParseArgb(hex)));
        tv.SetPadding(0, Dp(2), 0, Dp(2));
        return tv;
    }

    private TextView MakePill(string text, string bgHex, string fgHex)
    {
        var tv = new TextView(this) { Text = text, TextSize = 11f };
        tv.SetTypeface(null, TypefaceStyle.Bold);
        tv.SetTextColor(new Android.Graphics.Color(ColorUtils.ParseArgb(fgHex)));
        tv.SetPadding(Dp(8), Dp(4), Dp(8), Dp(4));
        var d = new Android.Graphics.Drawables.GradientDrawable();
        d.SetColor(ColorUtils.ParseArgb(bgHex));
        d.SetCornerRadius(Dp(6));
        tv.Background = d;
        return tv;
    }

    private Button MakeButton(string text, string bgHex, string fgHex, float sp)
    {
        var b = new Button(this) { Text = text };
        b.SetAllCaps(false);
        b.TextSize = sp;
        b.SetTextColor(new Android.Graphics.Color(ColorUtils.ParseArgb(fgHex)));
        var d = new Android.Graphics.Drawables.GradientDrawable();
        d.SetColor(ColorUtils.ParseArgb(bgHex));
        d.SetCornerRadius(Dp(8));
        b.Background = d;
        return b;
    }

    private int Dp(float d) => (int)(d * (Resources?.DisplayMetrics?.Density ?? 2f));
}
