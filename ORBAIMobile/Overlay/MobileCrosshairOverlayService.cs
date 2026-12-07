using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Android.Views;
using ORBAIMobile.Core;
using ORBAIMobile.Storage;

namespace ORBAIMobile.Overlay;

[Service(Name = "com.orbaim.mobile.MobileCrosshairOverlayService", Exported = false, ForegroundServiceType = ForegroundService.TypeSpecialUse)]
public sealed class MobileCrosshairOverlayService : Service
{
    public const string ActionRefresh = "com.orbaim.mobile.ACTION_REFRESH_OVERLAY";
    private const string ChannelId = "orbaim_overlay_channel";
    private const int NotifId = 4109;

    private IWindowManager? _wm;
    private OverlayCrosshairView? _view;
    private CrosshairSettings _current = new();

    public static bool IsRunning { get; private set; }

    public override void OnCreate()
    {
        base.OnCreate();
        _wm = GetSystemService(WindowService)?.JavaCast<IWindowManager>();
        LoadSettingsFromDb();
        CreateOverlayView();
        StartForegroundCompat();
        IsRunning = true;
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        LoadSettingsFromDb();
        _view?.UpdateSettings(_current);
        return StartCommandResult.Sticky;
    }

    public override IBinder? OnBind(Intent? intent) => null;

    public override void OnDestroy()
    {
        base.OnDestroy();
        IsRunning = false;
        if (_view is not null && _wm is not null)
        {
            try { _wm.RemoveView(_view); } catch { }
            _view = null;
        }
    }

    private void LoadSettingsFromDb()
    {
        try
        {
            string dbPath = System.IO.Path.Combine(FilesDir!.AbsolutePath, "orbaim.db");
            using var db = new MobileDb(dbPath);
            _current = db.LoadSettings().Crosshair;
        }
        catch
        {
            _current = new CrosshairSettings();
        }
    }

    private void CreateOverlayView()
    {
        if (_wm is null || _view is not null) return;
        _view = new OverlayCrosshairView(this);
        _view.UpdateSettings(_current);

        WindowManagerTypes wType = OperatingSystem.IsAndroidVersionAtLeast(26)
            ? WindowManagerTypes.ApplicationOverlay
            : WindowManagerTypes.Phone;

        var lp = new WindowManagerLayoutParams(
            ViewGroup.LayoutParams.MatchParent,
            ViewGroup.LayoutParams.MatchParent,
            wType,
            WindowManagerFlags.NotFocusable | WindowManagerFlags.NotTouchable | WindowManagerFlags.LayoutInScreen,
            Format.Translucent);

        if (OperatingSystem.IsAndroidVersionAtLeast(28))
            lp.LayoutInDisplayCutoutMode = LayoutInDisplayCutoutMode.ShortEdges;

        _wm.AddView(_view, lp);
    }

    private void StartForegroundCompat()
    {
        var nm = GetSystemService(NotificationService)?.JavaCast<NotificationManager>();
        Notification.Builder builder;
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            var chan = new NotificationChannel(ChannelId, "ORBAIM Crosshair Overlay", NotificationImportance.Low);
            nm?.CreateNotificationChannel(chan);
            builder = new Notification.Builder(this, ChannelId);
        }
        else
        {
#pragma warning disable CS0618
            builder = new Notification.Builder(this);
#pragma warning restore CS0618
        }

        var notif = builder
            .SetContentTitle("ORBAIM Crosshair Active")
            .SetContentText("Floating reticle visible across apps & games.")
            .SetSmallIcon(Resource.Drawable.ic_orbaim)
            .SetOngoing(true)
            .Build()!;

        if (OperatingSystem.IsAndroidVersionAtLeast(34))
            StartForeground(NotifId, notif, ForegroundService.TypeSpecialUse);
        else
            StartForeground(NotifId, notif);
    }

    public static void RefreshOrStart(Context ctx)
    {
        if (!Android.Provider.Settings.CanDrawOverlays(ctx)) return;
        var intent = new Intent(ctx, typeof(MobileCrosshairOverlayService));
        intent.SetAction(ActionRefresh);
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            ctx.StartForegroundService(intent);
        else
            ctx.StartService(intent);
    }

    public static void StopOverlay(Context ctx)
    {
        ctx.StopService(new Intent(ctx, typeof(MobileCrosshairOverlayService)));
    }
}

public sealed class OverlayCrosshairView : View
{
    private CrosshairSettings _cfg = new();
    private readonly Paint _paint = new(PaintFlags.AntiAlias);

    public OverlayCrosshairView(Context ctx) : base(ctx)
    {
        SetWillNotDraw(false);
    }

    public void UpdateSettings(CrosshairSettings cfg)
    {
        _cfg = cfg;
        PostInvalidate();
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        DrawCrosshairOnCanvas(canvas, Width * 0.5f, Height * 0.5f, _cfg, _paint, hitmarkerActive: false, dynamicSpread: 0f);
    }

    public static void DrawCrosshairOnCanvas(
        Canvas canvas,
        float cx,
        float cy,
        CrosshairSettings cfg,
        Paint paint,
        bool hitmarkerActive,
        float dynamicSpread)
    {
        if (!cfg.Enabled || cfg.Opacity <= 0.01f) return;

        float scale = Math.Clamp(cfg.Scale, 0.35f, 3.0f);
        int alpha = (int)(Math.Clamp(cfg.Opacity, 0.05f, 1.0f) * 255f);
        int outAlpha = (int)(Math.Clamp(cfg.OutlineOpacity, 0.1f, 1f) * alpha);
        int barCol = ColorUtils.ParseArgb(cfg.BarColor, alpha);
        int dotCol = ColorUtils.ParseArgb(cfg.DotColor, alpha);
        int outCol = Android.Graphics.Color.Argb(outAlpha, 0, 0, 0);
        float outW = cfg.OutlineEnabled ? Math.Clamp(cfg.OutlineThickness, 0.5f, 3.5f) : 0f;

        float gap = (cfg.BarGap + (cfg.DynamicMode ? dynamicSpread : 0f)) * scale;
        float len = MathF.Max(2f, cfg.BarLength * scale);
        float thick = MathF.Max(1.5f, cfg.BarThickness * scale);
        float halfT = thick * 0.5f;
        string shape = string.IsNullOrWhiteSpace(cfg.Shape) ? "Classic" : cfg.Shape;

        if (cfg.CircleEnabled || string.Equals(shape, "Circle", StringComparison.OrdinalIgnoreCase))
        {
            float r = MathF.Max(5f, cfg.CircleSize * scale);
            float rt = MathF.Max(1.5f, cfg.CircleThickness * scale);
            paint.SetStyle(Paint.Style.Stroke);
            if (cfg.OutlineEnabled)
            {
                paint.Color = new Android.Graphics.Color(outCol);
                paint.StrokeWidth = rt + outW * 2f;
                canvas.DrawCircle(cx, cy, r, paint);
            }
            paint.Color = new Android.Graphics.Color(barCol);
            paint.StrokeWidth = rt;
            canvas.DrawCircle(cx, cy, r, paint);
        }

        if (cfg.BarsEnabled && !string.Equals(shape, "Dot", StringComparison.OrdinalIgnoreCase))
        {
            paint.SetStyle(Paint.Style.Fill);
            void Bar(float l, float t, float r, float b)
            {
                if (cfg.OutlineEnabled)
                {
                    paint.Color = new Android.Graphics.Color(outCol);
                    canvas.DrawRect(l - outW, t - outW, r + outW, b + outW, paint);
                }
                paint.Color = new Android.Graphics.Color(barCol);
                canvas.DrawRect(l, t, r, b, paint);
            }

            if (string.Equals(shape, "Square", StringComparison.OrdinalIgnoreCase))
            {
                float boxR = gap + len * 0.75f;
                if (cfg.HorizontalLinesEnabled)
                {
                    Bar(cx - boxR, cy - boxR - halfT, cx + boxR, cy - boxR + halfT);
                    Bar(cx - boxR, cy + boxR - halfT, cx + boxR, cy + boxR + halfT);
                }
                if (cfg.VerticalLinesEnabled)
                {
                    Bar(cx - boxR - halfT, cy - boxR, cx - boxR + halfT, cy + boxR);
                    Bar(cx + boxR - halfT, cy - boxR, cx + boxR + halfT, cy + boxR);
                }
            }
            else if (string.Equals(shape, "Chevron", StringComparison.OrdinalIgnoreCase))
            {
                float span = MathF.Max(6f, (gap + len) * 0.9f);
                float apexY = cy + gap * 0.45f;
                float legY = apexY + span * 0.85f;
                paint.SetStyle(Paint.Style.Stroke);
                if (cfg.OutlineEnabled)
                {
                    paint.Color = new Android.Graphics.Color(outCol);
                    paint.StrokeWidth = thick + outW * 2f;
                    canvas.DrawLine(cx - span, legY, cx, apexY, paint);
                    canvas.DrawLine(cx, apexY, cx + span, legY, paint);
                }
                paint.Color = new Android.Graphics.Color(barCol);
                paint.StrokeWidth = thick;
                canvas.DrawLine(cx - span, legY, cx, apexY, paint);
                canvas.DrawLine(cx, apexY, cx + span, legY, paint);
            }
            else
            {
                bool isT = string.Equals(shape, "T-Shape", StringComparison.OrdinalIgnoreCase);
                if (cfg.VerticalLinesEnabled)
                {
                    if (!isT) Bar(cx - halfT, cy - gap - len, cx + halfT, cy - gap);
                    Bar(cx - halfT, cy + gap, cx + halfT, cy + gap + len);
                }
                if (cfg.HorizontalLinesEnabled)
                {
                    Bar(cx - gap - len, cy - halfT, cx - gap, cy + halfT);
                    Bar(cx + gap, cy - halfT, cx + gap + len, cy + halfT);
                }
            }
        }

        if (cfg.DotEnabled || string.Equals(shape, "Dot", StringComparison.OrdinalIgnoreCase))
        {
            float r = MathF.Max(1.6f, cfg.DotSize * 0.5f * scale);
            paint.SetStyle(Paint.Style.Fill);
            if (cfg.OutlineEnabled)
            {
                paint.Color = new Android.Graphics.Color(outCol);
                canvas.DrawCircle(cx, cy, r + outW, paint);
            }
            paint.Color = new Android.Graphics.Color(dotCol);
            canvas.DrawCircle(cx, cy, r, paint);
        }

        if (cfg.HitmarkerEnabled && hitmarkerActive)
        {
            paint.SetStyle(Paint.Style.Stroke);
            paint.StrokeWidth = 3f;
            paint.Color = Android.Graphics.Color.Argb(alpha, 248, 113, 113);
            canvas.DrawLine(cx - 16f, cy - 16f, cx - 7f, cy - 7f, paint);
            canvas.DrawLine(cx + 16f, cy - 16f, cx + 7f, cy - 7f, paint);
            canvas.DrawLine(cx - 16f, cy + 16f, cx - 7f, cy + 7f, paint);
            canvas.DrawLine(cx + 16f, cy + 16f, cx + 7f, cy + 7f, paint);
        }
    }
}
