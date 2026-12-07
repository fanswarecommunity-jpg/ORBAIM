using System.Numerics;
using Android.Content;
using Android.Graphics;
using Android.Opengl;
using Android.Views;
using Android.Widget;
using ORBAIMobile.Configuration;
using ORBAIMobile.Core;
using ORBAIMobile.Engine;
using ORBAIMobile.Overlay;
using ORBAIMobile.Rendering;
using ORBAIMobile.Scenarios;
using ORBAIMobile.Security;

namespace ORBAIMobile.UI;

public enum ArenaPhase
{
    Ready,
    Running,
    Paused,
    Results
}

public sealed class TouchArenaView : FrameLayout
{
    private readonly MobileTrainingEngine _engine;
    private readonly Func<UserSettings> _getSettings;
    private readonly Action<UserSettings> _saveSettings;
    private readonly Func<bool> _isIntegrityValid;
    private readonly Action<SessionMetrics, ScenarioConfig, AntiCheatReport, SessionPlayMode, Action<bool, EloMatchOutcome>> _onSessionCompleted;
    private readonly Action _onExitArena;
    private readonly Func<List<SavedProfileRecord>>? _getSavedProfiles;

    private readonly GLSurfaceView _glView;
    private readonly ArenaGlRenderer _renderer;
    private readonly CombatHudCanvasView _hudView;
    private readonly FrameLayout _modalLayer;

    private readonly object _inputSync = new();
    private ArenaPhase _phase = ArenaPhase.Ready;
    private float _pendingYawDelta;
    private float _pendingPitchDelta;
    private float _moveX;
    private float _moveFwd;
    private bool _firePressed;
    private bool _fireHeld;
    private bool _adsHeld;
    private bool _slidePressed;
    private bool _slideHeld;
    private bool _jumpPressed;
    private bool _lastEloPb;
    private EloMatchOutcome? _lastEloOutcome;
    private AntiCheatReport? _lastAcReport;

    public TouchArenaView(
        Context context,
        MobileTrainingEngine engine,
        Func<UserSettings> getSettings,
        Action<UserSettings> saveSettings,
        Func<bool> isIntegrityValid,
        Action<SessionMetrics, ScenarioConfig, AntiCheatReport, SessionPlayMode, Action<bool, EloMatchOutcome>> onSessionCompleted,
        Action onExitArena,
        Func<List<SavedProfileRecord>>? getSavedProfiles = null) : base(context)
    {
        _engine = engine;
        _getSettings = getSettings;
        _saveSettings = saveSettings;
        _isIntegrityValid = isIntegrityValid;
        _onSessionCompleted = onSessionCompleted;
        _onExitArena = onExitArena;
        _getSavedProfiles = getSavedProfiles;

        _engine.SessionCompleted += HandleSessionFinished;

        _glView = new GLSurfaceView(context);
        _glView.SetEGLContextClientVersion(3);
        _renderer = new ArenaGlRenderer(_engine, _getSettings, () => _adsHeld, OnGlFrameTick);
        _glView.SetRenderer(_renderer);
        _glView.RenderMode = Rendermode.Continuously;
        AddView(_glView, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        _hudView = new CombatHudCanvasView(context, this);
        AddView(_hudView, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        _modalLayer = new FrameLayout(context);
        AddView(_modalLayer, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        ShowReadyCard();
    }

    public ArenaPhase Phase => _phase;

    public void PrepareDrill(ScenarioConfig scenario)
    {
        var map = ArenaMapCatalog.ResolveForScenario(scenario, _getSettings().SelectedMapId);
        _engine.PreparePreview(scenario, map.Id);
        ResetTransientInput();
        SetPhase(ArenaPhase.Ready);
    }

    public void StartDrill()
    {
        var settings = _getSettings();
        var map = ArenaMapCatalog.ResolveForScenario(_engine.ActiveConfig, settings.SelectedMapId);
        _lastEloOutcome = null;
        _lastAcReport = null;
        _lastEloPb = false;
        ResetTransientInput();
        _engine.Start(_engine.ActiveConfig, map.Id);
        SetPhase(ArenaPhase.Running);
    }

    public void PauseDrill()
    {
        if (_phase != ArenaPhase.Running) return;
        _engine.SetPaused(true);
        ResetTransientInput();
        SetPhase(ArenaPhase.Paused);
    }

    public void ResumeDrill()
    {
        if (_phase != ArenaPhase.Paused) return;
        _engine.SetPaused(false);
        SetPhase(ArenaPhase.Running);
    }

    public void OnPauseGl() => _glView.OnPause();
    public void OnResumeGl() => _glView.OnResume();

    private void SetPhase(ArenaPhase next)
    {
        _phase = next;
        Post(() =>
        {
            _modalLayer.RemoveAllViews();
            switch (next)
            {
                case ArenaPhase.Ready: ShowReadyCard(); break;
                case ArenaPhase.Paused: ShowPausedCard(); break;
                case ArenaPhase.Results: ShowResultsCard(); break;
                case ArenaPhase.Running: break;
            }
            _hudView.Invalidate();
        });
    }

    private void OnGlFrameTick(float dt)
    {
        float yaw, pitch, mx, mf;
        bool fireP, fireH, slideP, slideH, jumpP;
        lock (_inputSync)
        {
            yaw = _pendingYawDelta; _pendingYawDelta = 0f;
            pitch = _pendingPitchDelta; _pendingPitchDelta = 0f;
            mx = _moveX; mf = _moveFwd;
            fireP = _firePressed; _firePressed = false;
            fireH = _fireHeld || (_adsHeld && _getSettings().Controls.AutoFireOnAds);
            slideP = _slidePressed; _slidePressed = false;
            slideH = _slideHeld;
            jumpP = _jumpPressed; _jumpPressed = false;
        }

        var settings = _getSettings();
        TrainingWeaponKind activeWeapon = WeaponCatalog.ResolveForScenario(_engine.ActiveConfig, settings.Weapon);
        _engine.Update(dt, yaw, pitch, fireP, fireH, new MobileMoveInput(
            mx, mf, slideP, slideH, jumpP,
            settings.Controls.MoveSpeed,
            settings.Controls.SlideBoostSpeed,
            activeWeapon,
            settings.Controls.EasySlide,
            settings.Controls.AutoSprint));

        _hudView.PostInvalidate();
    }

    private void HandleSessionFinished()
    {
        var settings = _getSettings();
        var report = _engine.AntiCheat.EvaluateSession(_engine.Metrics, _engine.ActiveConfig, _isIntegrityValid());
        _lastAcReport = report;
        _onSessionCompleted(_engine.Metrics, _engine.ActiveConfig, report, settings.PlayMode, (pb, outcome) =>
        {
            _lastEloPb = pb;
            _lastEloOutcome = outcome;
            SetPhase(ArenaPhase.Results);
        });
    }

    private void ResetTransientInput()
    {
        lock (_inputSync)
        {
            _pendingYawDelta = 0f;
            _pendingPitchDelta = 0f;
            _moveX = 0f;
            _moveFwd = 0f;
            _firePressed = false;
            _fireHeld = false;
            _adsHeld = false;
            _slidePressed = false;
            _slideHeld = false;
            _jumpPressed = false;
        }
    }

    private void AccumulateLook(float dxPx, float dyPx)
    {
        var s = _getSettings();
        float adsScale = _adsHeld ? Math.Clamp(s.Controls.AdsSensitivityMultiplier, 0.2f, 1.5f) : 1f;
        float radPerPx = (float)(s.Controls.TouchSensitivity * 0.0024) * adsScale;
        float ySign = s.Controls.InvertY ? -1f : 1f;
        lock (_inputSync)
        {
            _pendingYawDelta += dxPx * radPerPx * Math.Clamp(s.Controls.SensitivityX, 0.2f, 3.0f);
            _pendingPitchDelta -= dyPx * radPerPx * Math.Clamp(s.Controls.SensitivityY, 0.2f, 3.0f) * ySign;
        }
    }

    private void SetMoveStick(float x, float fwd)
    {
        lock (_inputSync)
        {
            _moveX = Math.Clamp(x, -1f, 1f);
            _moveFwd = Math.Clamp(fwd, -1f, 1f);
        }
    }

    private void TriggerFire(bool down, bool held)
    {
        lock (_inputSync)
        {
            if (down) _firePressed = true;
            _fireHeld = held;
        }
    }

    private void SetAdsInput(bool isDown, bool justPressed)
    {
        bool toggleMode = _getSettings().Controls.AdsModeToggle;
        lock (_inputSync)
        {
            if (toggleMode)
            {
                if (justPressed) _adsHeld = !_adsHeld;
            }
            else
            {
                _adsHeld = isDown;
            }
        }
    }

    private void TriggerSlide(bool down, bool held)
    {
        lock (_inputSync)
        {
            if (down) _slidePressed = true;
            _slideHeld = held;
        }
    }

    private void TriggerJump()
    {
        lock (_inputSync) { _jumpPressed = true; }
    }

    private void ShowReadyCard()
    {
        var ctx = Context!;
        var settings = _getSettings();
        var scenario = _engine.ActiveConfig;
        var resolvedMap = ArenaMapCatalog.ResolveForScenario(scenario, settings.SelectedMapId);
        var resolvedWeapon = WeaponCatalog.ResolveForScenario(scenario, settings.Weapon);

        var card = CreateDarkCard(ctx);
        card.AddView(MakeTitleText(ctx, scenario.Name.ToUpperInvariant(), 20, "#F8FAFC"));
        card.AddView(MakeSubText(ctx, $"{scenario.Category} · {scenario.Difficulty} · {scenario.DurationSeconds}s\n{scenario.Description}", 13, "#94A3B8"));

        // Ranked vs Normal Selector Row
        card.AddView(MakeLabelText(ctx, "MATCH MODE", 11, "#818CF8"));
        var modeRow = new LinearLayout(ctx) { Orientation = Orientation.Horizontal };
        var rankedBtn = MakeChoiceChip(ctx, "Ranked (ELO Active)", settings.PlayMode == SessionPlayMode.Ranked, "#F59E0B");
        var normalBtn = MakeChoiceChip(ctx, "Normal (Unranked)", settings.PlayMode == SessionPlayMode.Normal, "#38BDF8");
        rankedBtn.Click += (_, _) =>
        {
            _saveSettings(_getSettings() with { PlayMode = SessionPlayMode.Ranked });
            ShowReadyCard();
        };
        normalBtn.Click += (_, _) =>
        {
            _saveSettings(_getSettings() with { PlayMode = SessionPlayMode.Normal });
            ShowReadyCard();
        };
        modeRow.AddView(rankedBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f) { RightMargin = Dp(6) });
        modeRow.AddView(normalBtn, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
        card.AddView(modeRow, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(4), BottomMargin = Dp(10) });

        // Weapon Loadout Selector
        card.AddView(MakeLabelText(ctx, "WEAPON LOADOUT", 11, "#818CF8"));
        var wpnBtn = MakeCycleButton(ctx, settings.Weapon.AutoMatchScenario
            ? $"Auto ({WeaponCatalog.GetDisplayName(resolvedWeapon)})"
            : WeaponCatalog.GetDisplayName(resolvedWeapon), () =>
        {
            var cur = _getSettings();
            int nextIdx = (WeaponCatalog.GetChoiceIndex(cur.Weapon) + 1) % WeaponCatalog.ChoiceLabels.Length;
            _saveSettings(cur with { Weapon = WeaponCatalog.ApplyChoiceIndex(cur.Weapon, nextIdx) });
            ShowReadyCard();
        });
        card.AddView(wpnBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(4), BottomMargin = Dp(10) });

        // Arena Map Selector
        card.AddView(MakeLabelText(ctx, "ARENA MAP", 11, "#818CF8"));
        string mapLabel = string.Equals(settings.SelectedMapId, "Auto", StringComparison.OrdinalIgnoreCase)
            ? $"Auto ({resolvedMap.Name})"
            : resolvedMap.Name;
        var mapBtn = MakeCycleButton(ctx, mapLabel, () =>
        {
            var cur = _getSettings();
            var all = ArenaMapCatalog.All;
            int idx = string.Equals(cur.SelectedMapId, "Auto", StringComparison.OrdinalIgnoreCase)
                ? -1
                : all.ToList().FindIndex(m => string.Equals(m.Id.ToString(), cur.SelectedMapId, StringComparison.OrdinalIgnoreCase));
            string nextMapId = idx + 1 >= all.Count ? "Auto" : all[idx + 1].Id.ToString();
            var updated = cur with { SelectedMapId = nextMapId };
            _saveSettings(updated);
            _engine.SetActiveMap(ArenaMapCatalog.ResolveForScenario(scenario, nextMapId).Id);
            ShowReadyCard();
        });
        card.AddView(mapBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(4), BottomMargin = Dp(10) });

        // Config Profile Switcher
        var savedProfiles = _getSavedProfiles?.Invoke() ?? [];
        card.AddView(MakeLabelText(ctx, "CONFIGURATION PROFILE", 11, "#818CF8"));
        string activeCfgLabel = string.IsNullOrWhiteSpace(settings.ActiveConfigProfileName)
            ? $"Manual Settings ({savedProfiles.Count} saved)"
            : $"Profile: {settings.ActiveConfigProfileName}";
        var cfgBtn = MakeCycleButton(ctx, activeCfgLabel, () =>
        {
            var profiles = _getSavedProfiles?.Invoke() ?? [];
            if (profiles.Count == 0) return;
            var cur = _getSettings();
            int curIdx = profiles.FindIndex(p => string.Equals(p.Name, cur.ActiveConfigProfileName, StringComparison.OrdinalIgnoreCase));
            var nextProf = profiles[(curIdx + 1) % profiles.Count];
            var res = MobileConfigApplier.ApplyFromProfile(nextProf, cur);
            _saveSettings(res.UpdatedSettings);
            ShowReadyCard();
        });
        card.AddView(cfgBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(4), BottomMargin = Dp(8) });

        if (scenario.IsMovementCombatMode)
        {
            var c = settings.Controls;
            string slideLabel = c.EasySlide ? "Easy Slide (1-Tap)" : "Manual Slide (Hold)";
            string adsLabel = c.AdsModeToggle ? "Toggle ADS" : "Hold ADS";
            string handLabel = c.LeftHandedControls ? "Left-Handed HUD" : "Right-Handed HUD";
            card.AddView(MakeSubText(ctx,
                $"Adapted: {slideLabel} · Auto Sprint {(c.AutoSprint ? "On" : "Off")} · Move {c.MoveSpeed:F1} / Slide {c.SlideBoostSpeed:F1}\n" +
                $"Sens {c.TouchSensitivity:F2} (X:{c.SensitivityX:F2} Y:{c.SensitivityY:F2}) · FOV {settings.Fov:F0}° · {adsLabel} · {handLabel}",
                12, "#38BDF8"));

            var slideModeChip = MakeChoiceChip(ctx,
                c.EasySlide ? "Slide Mode: Easy (Tap to Lunge) — Tap to Switch" : "Slide Mode: Manual (Hold) — Tap to Switch",
                c.EasySlide,
                "#0284C7");
            slideModeChip.Click += (_, _) =>
            {
                var cur = _getSettings();
                _saveSettings(cur with { Controls = cur.Controls with { EasySlide = !cur.Controls.EasySlide } });
                ShowReadyCard();
            };
            card.AddView(slideModeChip, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(10) });
        }

        // Start & Back Buttons
        var startBtn = MakePrimaryButton(ctx, settings.PlayMode == SessionPlayMode.Ranked ? "START RANKED DRILL" : "START NORMAL DRILL", "#6366F1");
        startBtn.Click += (_, _) => StartDrill();
        card.AddView(startBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(8) });

        var backBtn = MakePrimaryButton(ctx, "Back to Hub", "#1E293B");
        backBtn.Click += (_, _) => _onExitArena();
        card.AddView(backBtn, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        MountCenteredCard(card);
    }

    private void ShowPausedCard()
    {
        var ctx = Context!;
        var card = CreateDarkCard(ctx);
        card.AddView(MakeTitleText(ctx, "PAUSED", 22, "#F8FAFC"));
        card.AddView(MakeSubText(ctx, $"{_engine.ActiveConfig.Name} · {_engine.Metrics.Score:N0} pts · {_engine.Metrics.AccuracyPercent:F1}% acc", 13, "#94A3B8"));

        var res = MakePrimaryButton(ctx, "Resume", "#6366F1");
        res.Click += (_, _) => ResumeDrill();
        card.AddView(res, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(12), BottomMargin = Dp(8) });

        var rst = MakePrimaryButton(ctx, "Restart Drill", "#334155");
        rst.Click += (_, _) => StartDrill();
        card.AddView(rst, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { BottomMargin = Dp(8) });

        var quit = MakePrimaryButton(ctx, "Quit to Hub", "#1E293B");
        quit.Click += (_, _) => _onExitArena();
        card.AddView(quit, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        MountCenteredCard(card);
    }

    private void ShowResultsCard()
    {
        var ctx = Context!;
        var m = _engine.Metrics;
        var card = CreateDarkCard(ctx);

        string badge = _lastEloPb ? "DRILL COMPLETE · NEW PERSONAL BEST!" : "DRILL COMPLETE";
        card.AddView(MakeTitleText(ctx, badge, 18, _lastEloPb ? "#34D399" : "#F8FAFC"));
        card.AddView(MakeSubText(ctx,
            $"{m.ScenarioName} ({(_getSettings().PlayMode == SessionPlayMode.Normal ? "Normal" : "Ranked")})\n" +
            $"Score: {m.Score:N0}   ·   Accuracy: {m.AccuracyPercent:F1}%\n" +
            $"Hits / Misses: {m.Hits} / {m.Misses}   ·   Elims: {m.TargetsDestroyed}   ·   HS: {m.Headshots}\n" +
            $"Reaction: {m.AverageReactionMs:F0} ms   ·   Pace: {m.HitsPerMinute:F1} HPM", 13, "#CBD5E1"));

        if (_lastEloOutcome is not null)
        {
            string eloColor = _lastEloOutcome.Applied ? (_lastEloOutcome.EloDelta >= 0 ? "#F59E0B" : "#F87171") : "#38BDF8";
            card.AddView(MakeSubText(ctx, $"{_lastEloOutcome.RankAfter.DisplayName} ({_lastEloOutcome.EloAfter} ELO)\n{_lastEloOutcome.Reason}", 13, eloColor));
        }

        if (_lastAcReport is not null)
            card.AddView(MakeSubText(ctx, $"Anti-Cheat [{_lastAcReport.BadgeLabel}]: {_lastAcReport.Summary}", 11, _lastAcReport.IsOnlineEligible ? "#34D399" : "#FBBF24"));

        var again = MakePrimaryButton(ctx, "Play Again", "#6366F1");
        again.Click += (_, _) => StartDrill();
        card.AddView(again, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(12), BottomMargin = Dp(8) });

        var exit = MakePrimaryButton(ctx, "Return to Hub", "#1E293B");
        exit.Click += (_, _) => _onExitArena();
        card.AddView(exit, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        MountCenteredCard(card);
    }

    private void MountCenteredCard(View card)
    {
        var scroll = new ScrollView(Context!) { FillViewport = false };
        scroll.AddView(card);
        var lp = new LayoutParams(Math.Min(Resources!.DisplayMetrics!.WidthPixels - Dp(32), Dp(460)), ViewGroup.LayoutParams.WrapContent, GravityFlags.Center);
        _modalLayer.RemoveAllViews();
        _modalLayer.AddView(scroll, lp);
    }

    private LinearLayout CreateDarkCard(Context ctx)
    {
        var l = new LinearLayout(ctx) { Orientation = Orientation.Vertical };
        l.SetPadding(Dp(18), Dp(16), Dp(18), Dp(16));
        var bg = new Android.Graphics.Drawables.GradientDrawable();
        bg.SetColor(Android.Graphics.Color.Argb(240, 14, 20, 34).ToArgb());
        bg.SetStroke(Dp(1), Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Argb(200, 62, 78, 128)));
        bg.SetCornerRadius(Dp(12));
        l.Background = bg;
        return l;
    }

    private Button MakePrimaryButton(Context ctx, string label, string hex)
    {
        var b = new Button(ctx) { Text = label };
        b.SetAllCaps(false);
        b.SetTextColor(Android.Graphics.Color.White);
        b.TextSize = 14f;
        var bg = new Android.Graphics.Drawables.GradientDrawable();
        bg.SetColor(ColorUtils.ParseArgb(hex));
        bg.SetCornerRadius(Dp(8));
        b.Background = bg;
        return b;
    }

    private Button MakeChoiceChip(Context ctx, string label, bool selected, string accentHex)
    {
        var b = new Button(ctx) { Text = label };
        b.SetAllCaps(false);
        b.SetTextColor(selected ? Android.Graphics.Color.White : Android.Graphics.Color.Argb(210, 180, 195, 220));
        b.TextSize = 12f;
        var bg = new Android.Graphics.Drawables.GradientDrawable();
        bg.SetColor(selected ? ColorUtils.ParseArgb(accentHex, 205) : Android.Graphics.Color.Argb(255, 24, 33, 52).ToArgb());
        bg.SetStroke(Dp(1), Android.Content.Res.ColorStateList.ValueOf(new Android.Graphics.Color(ColorUtils.ParseArgb(selected ? accentHex : "#334155"))));
        bg.SetCornerRadius(Dp(8));
        b.Background = bg;
        return b;
    }

    private Button MakeCycleButton(Context ctx, string label, Action onClick)
    {
        var b = new Button(ctx) { Text = $"{label}  ▸", Gravity = GravityFlags.CenterVertical | GravityFlags.Left };
        b.SetAllCaps(false);
        b.SetPadding(Dp(12), Dp(8), Dp(12), Dp(8));
        b.SetTextColor(Android.Graphics.Color.Argb(255, 226, 232, 240));
        b.TextSize = 13f;
        var bg = new Android.Graphics.Drawables.GradientDrawable();
        bg.SetColor(Android.Graphics.Color.Argb(255, 24, 33, 52).ToArgb());
        bg.SetStroke(Dp(1), Android.Content.Res.ColorStateList.ValueOf(Android.Graphics.Color.Argb(255, 51, 65, 85)));
        bg.SetCornerRadius(Dp(8));
        b.Background = bg;
        b.Click += (_, _) => onClick();
        return b;
    }

    private TextView MakeTitleText(Context ctx, string t, float sp, string hex)
    {
        var tv = new TextView(ctx) { Text = t, TextSize = sp };
        tv.SetTypeface(null, TypefaceStyle.Bold);
        tv.SetTextColor(new Android.Graphics.Color(ColorUtils.ParseArgb(hex)));
        return tv;
    }

    private TextView MakeLabelText(Context ctx, string t, float sp, string hex)
    {
        var tv = new TextView(ctx) { Text = t, TextSize = sp };
        tv.SetTypeface(null, TypefaceStyle.Bold);
        tv.SetTextColor(new Android.Graphics.Color(ColorUtils.ParseArgb(hex)));
        tv.SetPadding(0, Dp(4), 0, 0);
        return tv;
    }

    private TextView MakeSubText(Context ctx, string t, float sp, string hex)
    {
        var tv = new TextView(ctx) { Text = t, TextSize = sp };
        tv.SetTextColor(new Android.Graphics.Color(ColorUtils.ParseArgb(hex)));
        tv.SetPadding(0, Dp(4), 0, Dp(6));
        return tv;
    }

    private int Dp(float dp) => (int)(dp * (Resources?.DisplayMetrics?.Density ?? 2f));

    private sealed class CombatHudCanvasView : View
    {
        private readonly TouchArenaView _owner;
        private readonly Paint _paint = new(PaintFlags.AntiAlias);
        private readonly float _density;

        private int _lookPid = -1;
        private float _lookX, _lookY;
        private int _movePid = -1;
        private float _moveCenterX, _moveCenterY, _moveKnobX, _moveKnobY;
        private int _firePid = -1;
        private int _adsPid = -1;
        private int _slidePid = -1;

        public CombatHudCanvasView(Context ctx, TouchArenaView owner) : base(ctx)
        {
            _owner = owner;
            _density = ctx.Resources?.DisplayMetrics?.Density ?? 2f;
            SetWillNotDraw(false);
        }

        private float Dp(float d) => d * _density;
        private bool IsLeftHanded => _owner._getSettings().Controls.LeftHandedControls;

        private RectF FireRect => IsLeftHanded
            ? new(Dp(20), Height - Dp(124), Dp(96), Height - Dp(48))
            : new(Width - Dp(96), Height - Dp(124), Width - Dp(20), Height - Dp(48));

        private RectF AdsRect => IsLeftHanded
            ? new(Dp(108), Height - Dp(100), Dp(168), Height - Dp(40))
            : new(Width - Dp(168), Height - Dp(100), Width - Dp(108), Height - Dp(40));

        private RectF SlideRect => IsLeftHanded
            ? new(Dp(26), Height - Dp(198), Dp(96), Height - Dp(136))
            : new(Width - Dp(96), Height - Dp(198), Width - Dp(26), Height - Dp(136));

        private RectF JumpRect => IsLeftHanded
            ? new(Dp(108), Height - Dp(174), Dp(168), Height - Dp(114))
            : new(Width - Dp(168), Height - Dp(174), Width - Dp(108), Height - Dp(114));

        private RectF PauseRect => new(Width - Dp(156), Dp(14), Width - Dp(84), Dp(48));
        private RectF FinishRect => new(Width - Dp(76), Dp(14), Width - Dp(12), Dp(48));

        public override bool OnTouchEvent(MotionEvent? e)
        {
            if (e is null || _owner.Phase != ArenaPhase.Running)
                return false;

            int action = (int)e.ActionMasked;
            int idx = e.ActionIndex;
            int pid = e.GetPointerId(idx);

            switch (action)
            {
                case (int)MotionEventActions.Down:
                case (int)MotionEventActions.PointerDown:
                {
                    float x = e.GetX(idx), y = e.GetY(idx);
                    if (PauseRect.Contains(x, y)) { _owner.PauseDrill(); return true; }
                    if (FinishRect.Contains(x, y)) { _owner._engine.FinishEarly(); return true; }
                    if (FireRect.Contains(x, y)) { _firePid = pid; _owner.TriggerFire(true, true); return true; }
                    if (AdsRect.Contains(x, y)) { _adsPid = pid; _owner.SetAdsInput(true, true); return true; }

                    bool isCombat = _owner._engine.ActiveConfig.IsMovementCombatMode;
                    if (isCombat && SlideRect.Contains(x, y)) { _slidePid = pid; _owner.TriggerSlide(true, true); return true; }
                    if (isCombat && JumpRect.Contains(x, y)) { _owner.TriggerJump(); return true; }

                    bool inMoveZone = IsLeftHanded ? x > Width * 0.64f : x < Width * 0.36f;
                    if (isCombat && inMoveZone && _movePid == -1)
                    {
                        _movePid = pid;
                        _moveCenterX = x; _moveCenterY = y;
                        _moveKnobX = x; _moveKnobY = y;
                        return true;
                    }
                    if (_lookPid == -1)
                    {
                        _lookPid = pid;
                        _lookX = x; _lookY = y;
                        return true;
                    }
                    return true;
                }

                case (int)MotionEventActions.Move:
                {
                    for (int i = 0; i < e.PointerCount; i++)
                    {
                        int curPid = e.GetPointerId(i);
                        float x = e.GetX(i), y = e.GetY(i);
                        if (curPid == _lookPid)
                        {
                            _owner.AccumulateLook(x - _lookX, y - _lookY);
                            _lookX = x; _lookY = y;
                        }
                        else if (curPid == _movePid)
                        {
                            float maxR = Dp(52f);
                            float dx = x - _moveCenterX;
                            float dy = y - _moveCenterY;
                            float len = MathF.Sqrt(dx * dx + dy * dy);
                            if (len > maxR && len > 0.01f)
                            {
                                dx = dx / len * maxR;
                                dy = dy / len * maxR;
                            }
                            _moveKnobX = _moveCenterX + dx;
                            _moveKnobY = _moveCenterY + dy;
                            _owner.SetMoveStick(dx / maxR, -dy / maxR);
                        }
                    }
                    return true;
                }

                case (int)MotionEventActions.Up:
                case (int)MotionEventActions.PointerUp:
                {
                    if (pid == _lookPid) _lookPid = -1;
                    if (pid == _firePid) { _firePid = -1; _owner.TriggerFire(false, false); }
                    if (pid == _adsPid) { _adsPid = -1; _owner.SetAdsInput(false, false); }
                    if (pid == _slidePid) { _slidePid = -1; _owner.TriggerSlide(false, false); }
                    if (pid == _movePid) { _movePid = -1; _owner.SetMoveStick(0f, 0f); }
                    return true;
                }

                case (int)MotionEventActions.Cancel:
                {
                    _lookPid = _movePid = _firePid = _adsPid = _slidePid = -1;
                    _owner.ResetTransientInput();
                    return true;
                }
            }
            return true;
        }

        protected override void OnDraw(Canvas canvas)
        {
            base.OnDraw(canvas);
            if (_owner.Phase != ArenaPhase.Running) return;

            var eng = _owner._engine;
            var settings = _owner._getSettings();
            float cx = Width * 0.5f, cy = Height * 0.5f;

            // Sniper ADS Scope Vignette
            var activeWpn = WeaponCatalog.ResolveForScenario(eng.ActiveConfig, settings.Weapon);
            if (_owner._adsHeld && activeWpn == TrainingWeaponKind.Sniper)
            {
                float r = MathF.Min(Width, Height) * 0.34f;
                _paint.SetStyle(Paint.Style.Stroke);
                _paint.Color = Android.Graphics.Color.Argb(225, 8, 12, 22);
                _paint.StrokeWidth = MathF.Max(Width, Height);
                canvas.DrawCircle(cx, cy, r + _paint.StrokeWidth * 0.5f, _paint);
                _paint.Color = Android.Graphics.Color.Argb(180, 148, 163, 184);
                _paint.StrokeWidth = 2f;
                canvas.DrawLine(cx - r, cy, cx + r, cy, _paint);
                canvas.DrawLine(cx, cy - r, cx, cy + r, _paint);
            }

            // Projected Bot HP Bars
            foreach (var t in eng.ActiveTargets)
            {
                if (!t.Active || t.VisualKind != TargetVisualKind.Bot) continue;
                Vector3 headWorld = MobileTrainingEngine.GetBotHeadCenter(t) + new Vector3(0f, t.Radius * 0.72f, 0f);
                if (ArenaGlRenderer.TryProjectWorldToScreen(headWorld, eng, Width, Height, _owner._renderer.EffectiveFovDegrees, out var sp))
                {
                    float bw = Dp(44), bh = Dp(5);
                    float left = sp.X - bw * 0.5f, top = sp.Y - bh;
                    _paint.SetStyle(Paint.Style.Fill);
                    _paint.Color = Android.Graphics.Color.Argb(200, 12, 16, 26);
                    canvas.DrawRect(left, top, left + bw, top + bh, _paint);
                    float hp = Math.Clamp(t.DisplayHpNormalized, 0f, 1f);
                    _paint.Color = hp < 0.35f ? Android.Graphics.Color.Rgb(239, 68, 68) : (hp < 0.68f ? Android.Graphics.Color.Rgb(251, 191, 36) : Android.Graphics.Color.Rgb(52, 211, 153));
                    canvas.DrawRect(left, top, left + bw * hp, top + bh, _paint);
                }
            }

            // Damage flash + 360° directional indicator
            if (eng.PlayerDamageFlashTimer > 0f)
            {
                int flashA = (int)(Math.Clamp(eng.PlayerDamageFlashTimer / 0.28f, 0f, 1f) * 95f);
                canvas.DrawColor(Android.Graphics.Color.Argb(flashA, 239, 44, 44));
            }
            if (eng.LastDamageIndicatorTimer > 0f)
            {
                Vector3 toSrc = eng.LastDamageSourcePos - eng.PlayerPosition;
                float worldAngle = MathF.Atan2(toSrc.X, -toSrc.Z);
                float rel = worldAngle - eng.YawRadians;
                float indR = Dp(82);
                float ix = cx + MathF.Sin(rel) * indR, iy = cy - MathF.Cos(rel) * indR;
                _paint.SetStyle(Paint.Style.Fill);
                _paint.Color = Android.Graphics.Color.Argb(210, 248, 68, 68);
                canvas.DrawCircle(ix, iy, Dp(8), _paint);
            }

            // Crosshair
            float dynSpread = eng.IsSliding ? 6.5f : (eng.WeaponRecoilTimer > 0f ? settings.Crosshair.DynamicSpread : 0f);
            OverlayCrosshairView.DrawCrosshairOnCanvas(canvas, cx, cy, settings.Crosshair, _paint, eng.HitmarkerTimer > 0f, dynSpread);

            // Top-Center Telemetry Pill
            string modeTag = settings.PlayMode == SessionPlayMode.Normal ? "NORMAL" : "RANKED";
            string hudText = $"{eng.Metrics.TimeRemainingSeconds:F1}s  ·  {eng.Metrics.Score:N0} pts  ·  {eng.Metrics.AccuracyPercent:F1}%  ·  {modeTag}";
            _paint.SetStyle(Paint.Style.Fill);
            _paint.Color = Android.Graphics.Color.Argb(185, 13, 18, 30);
            float pillW = Dp(310);
            canvas.DrawRoundRect(cx - pillW * 0.5f, Dp(12), cx + pillW * 0.5f, Dp(46), Dp(12), Dp(12), _paint);
            _paint.Color = Android.Graphics.Color.White;
            _paint.TextSize = Dp(13);
            _paint.TextAlign = Paint.Align.Center;
            canvas.DrawText(hudText, cx, Dp(34), _paint);

            if (eng.HeadshotTimer > 0f)
            {
                _paint.Color = Android.Graphics.Color.Rgb(251, 191, 36);
                _paint.TextSize = Dp(14);
                canvas.DrawText("HEADSHOT!", cx, cy + Dp(42), _paint);
            }

            // Pause & Finish top-right controls
            DrawActionPill(canvas, PauseRect, "PAUSE", "#334155");
            DrawActionPill(canvas, FinishRect, "DONE", "#4F46E5");

            // Fire & ADS buttons
            DrawActionCircle(canvas, FireRect, "FIRE", _firePid != -1 ? "#EF4444" : "#DC2626");
            DrawActionCircle(canvas, AdsRect, _owner._adsHeld ? "ADS*" : "ADS", _owner._adsHeld ? "#6366F1" : "#334155");

            if (eng.ActiveConfig.IsMovementCombatMode)
            {
                DrawActionCircle(canvas, SlideRect, eng.IsSliding ? "SLIDE*" : "SLIDE", "#0284C7");
                DrawActionCircle(canvas, JumpRect, "JUMP", "#475569");

                // Player HP Bar + Adapted Mode Badge (top-left)
                _paint.SetStyle(Paint.Style.Fill);
                _paint.Color = Android.Graphics.Color.Argb(185, 13, 18, 30);
                canvas.DrawRoundRect(Dp(14), Dp(14), Dp(178), Dp(52), Dp(8), Dp(8), _paint);
                _paint.Color = Android.Graphics.Color.Rgb(34, 197, 94);
                float hpFrac = Math.Clamp(eng.PlayerHealth / eng.MaxPlayerHealth, 0f, 1f);
                canvas.DrawRoundRect(Dp(20), Dp(26), Dp(20) + Dp(150) * hpFrac, Dp(35), Dp(4), Dp(4), _paint);
                _paint.Color = Android.Graphics.Color.White;
                _paint.TextSize = Dp(10);
                _paint.TextAlign = Paint.Align.Left;
                canvas.DrawText($"HP {(int)eng.PlayerHealth}", Dp(20), Dp(23), _paint);
                _paint.Color = Android.Graphics.Color.Rgb(125, 211, 252);
                _paint.TextSize = Dp(9);
                string adaptTag = $"{(settings.Controls.EasySlide ? "EASY SLIDE" : "MANUAL SLIDE")} · {(settings.Controls.AutoSprint ? "SPRINT" : "WALK")}";
                canvas.DrawText(adaptTag, Dp(20), Dp(47), _paint);

                // Virtual Joystick visual (adapts to Right-Handed or Left-Handed controls)
                float defaultJx = IsLeftHanded ? Width - Dp(84) : Dp(84);
                float jx = _movePid != -1 ? _moveCenterX : defaultJx;
                float jy = _movePid != -1 ? _moveCenterY : Height - Dp(96);
                float kx = _movePid != -1 ? _moveKnobX : jx;
                float ky = _movePid != -1 ? _moveKnobY : jy;
                _paint.SetStyle(Paint.Style.Stroke);
                _paint.Color = Android.Graphics.Color.Argb(130, 148, 163, 184);
                _paint.StrokeWidth = Dp(2);
                canvas.DrawCircle(jx, jy, Dp(48), _paint);
                _paint.SetStyle(Paint.Style.Fill);
                _paint.Color = Android.Graphics.Color.Argb(165, 129, 140, 248);
                canvas.DrawCircle(kx, ky, Dp(22), _paint);
            }
        }

        private void DrawActionCircle(Canvas canvas, RectF rect, string label, string hex)
        {
            _paint.SetStyle(Paint.Style.Fill);
            _paint.Color = new Android.Graphics.Color(ColorUtils.ParseArgb(hex, 195));
            canvas.DrawOval(rect, _paint);
            _paint.SetStyle(Paint.Style.Stroke);
            _paint.Color = Android.Graphics.Color.Argb(200, 226, 232, 240);
            _paint.StrokeWidth = Dp(1.5f);
            canvas.DrawOval(rect, _paint);
            _paint.SetStyle(Paint.Style.Fill);
            _paint.Color = Android.Graphics.Color.White;
            _paint.TextSize = Dp(11);
            _paint.TextAlign = Paint.Align.Center;
            canvas.DrawText(label, rect.CenterX(), rect.CenterY() + Dp(4), _paint);
        }

        private void DrawActionPill(Canvas canvas, RectF rect, string label, string hex)
        {
            _paint.SetStyle(Paint.Style.Fill);
            _paint.Color = new Android.Graphics.Color(ColorUtils.ParseArgb(hex, 210));
            canvas.DrawRoundRect(rect, Dp(8), Dp(8), _paint);
            _paint.Color = Android.Graphics.Color.White;
            _paint.TextSize = Dp(11);
            _paint.TextAlign = Paint.Align.Center;
            canvas.DrawText(label, rect.CenterX(), rect.CenterY() + Dp(4), _paint);
        }
    }
}
