using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ORBAIM.Core;
using ORBAIM.Input;
using ORBAIM.Scenarios;
using ORBAIM.Training;

namespace ORBAIM.Security;

public enum AntiCheatVerdict
{
    Clean = 0,
    Suspicious = 1,
    Flagged = 2
}

public sealed record AntiCheatReport(
    AntiCheatVerdict Verdict,
    IReadOnlyList<string> Flags,
    double HardwareInputRatio,
    long InjectedEvents,
    double ClockDriftRatio,
    bool IntegrityValid,
    string DetectedToolName,
    string Summary,
    string EvaluatedAtUtc)
{
    public bool IsRankedEligible => Verdict != AntiCheatVerdict.Flagged && IntegrityValid;
    public bool IsOnlineEligible => Verdict == AntiCheatVerdict.Clean && IntegrityValid;

    public string BadgeLabel => Verdict switch
    {
        AntiCheatVerdict.Clean when IntegrityValid => "Verified",
        AntiCheatVerdict.Flagged => "Flagged",
        _ => "Suspicious"
    };
}

/// <summary>
/// Cryptographic SHA-256 tamper seal for local SQLite ranked standings and Online Archnemesis submissions.
/// </summary>
public static class IntegritySeal
{
    private const string AppDomainSalt = "ORBAIM-AC-v1.0.3::8F4B9A2C-3E14-4C91-9A72-6D4E5F8A1201";

    public static string ComputeRankedProfileSeal(int elo, int peakElo, int matchesPlayed, string rankLabel)
    {
        string machineScope = Environment.MachineName ?? "LOCAL";
        string payload = string.Create(
            CultureInfo.InvariantCulture,
            $"RANK|{machineScope}|{elo}|{peakElo}|{matchesPlayed}|{rankLabel}|{AppDomainSalt}");
        return Sha256Hex(payload);
    }

    public static bool VerifyRankedProfileSeal(int elo, int peakElo, int matchesPlayed, string rankLabel, string? storedHash)
    {
        if (elo == 0 && peakElo == 0 && matchesPlayed == 0 && string.IsNullOrWhiteSpace(storedHash))
            return true;

        if (string.IsNullOrWhiteSpace(storedHash))
            return false;

        string expected = ComputeRankedProfileSeal(elo, peakElo, matchesPlayed, rankLabel);
        return string.Equals(expected, storedHash.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static string ComputeSessionSeal(
        string scenarioId,
        int score,
        int hits,
        int misses,
        double accuracyPercent,
        int eloAfter,
        string antiCheatStatus)
    {
        string machineScope = Environment.MachineName ?? "LOCAL";
        string payload = string.Create(
            CultureInfo.InvariantCulture,
            $"SESSION|{machineScope}|{scenarioId}|{score}|{hits}|{misses}|{accuracyPercent:F2}|{eloAfter}|{antiCheatStatus}|{AppDomainSalt}");
        return Sha256Hex(payload);
    }

    public static string ComputeOnlineSubmissionProof(
        string playerHandle,
        int elo,
        int peakElo,
        int matchesPlayed,
        double avgAccuracy,
        string appVersion,
        string antiCheatBadge)
    {
        string payload = string.Create(
            CultureInfo.InvariantCulture,
            $"ONLINE|{playerHandle.Trim()}|{elo}|{peakElo}|{matchesPlayed}|{avgAccuracy:F2}|{appVersion}|{antiCheatBadge}|{AppDomainSalt}");
        return Sha256Hex(payload)[..24];
    }

    public static bool VerifyOnlineSubmissionProof(
        string playerHandle,
        int elo,
        int peakElo,
        int matchesPlayed,
        double avgAccuracy,
        string appVersion,
        string antiCheatBadge,
        string? storedProof)
    {
        if (string.IsNullOrWhiteSpace(storedProof))
            return false;

        string expected = ComputeOnlineSubmissionProof(
            playerHandle,
            elo,
            peakElo,
            matchesPlayed,
            avgAccuracy,
            appVersion,
            antiCheatBadge);
        return string.Equals(expected, storedProof.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static string Sha256Hex(string input)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(hash);
    }
}

/// <summary>
/// Pure, deterministic anti-cheat evaluation logic + runtime session telemetry collector.
/// Validates Windows Raw Input hardware device origin, monotonic vs wall clock drift,
/// inhuman click/reaction cadences, score sanity bounds, and known tamper tools.
/// </summary>
public sealed class AntiCheatMonitor
{
    public static readonly string[] ProhibitedProcessSignatures =
    [
        "cheatengine",
        "x64dbg",
        "x32dbg",
        "ollydbg",
        "artmoney"
    ];

    private long _sessionStartStopwatchTicks;
    private long _sessionStartWallTickMs;
    private bool _isPaused;
    private long _pauseStartStopwatchTicks;
    private long _pauseStartWallTickMs;
    private long _pausedStopwatchTicks;
    private long _pausedWallTickMs;
    private double _simulatedElapsedSeconds;
    private readonly List<double> _shotIntervalsMs = new(256);
    private readonly List<double> _reactionTimesMs = new(256);
    private long _lastShotTickMs;
    private string _cachedToolHit = string.Empty;

    public AntiCheatReport LastReport { get; private set; } = CreateCleanBaseline();

    public static AntiCheatReport CreateCleanBaseline(bool integrityValid = true) => new(
        Verdict: integrityValid ? AntiCheatVerdict.Clean : AntiCheatVerdict.Flagged,
        Flags: integrityValid ? [] : ["Database Integrity Tamper"],
        HardwareInputRatio: 1.0,
        InjectedEvents: 0,
        ClockDriftRatio: 0.0,
        IntegrityValid: integrityValid,
        DetectedToolName: string.Empty,
        Summary: integrityValid
            ? "ORBAIM Fair-Play Shield active · Hardware Raw Input & Integrity verified."
            : "Local ranked profile integrity check failed.",
        EvaluatedAtUtc: DateTime.UtcNow.ToString("O"));

    public void BeginSession()
    {
        _sessionStartStopwatchTicks = Stopwatch.GetTimestamp();
        _sessionStartWallTickMs = Environment.TickCount64;
        _isPaused = false;
        _pauseStartStopwatchTicks = 0;
        _pauseStartWallTickMs = 0;
        _pausedStopwatchTicks = 0;
        _pausedWallTickMs = 0;
        _simulatedElapsedSeconds = 0;
        _shotIntervalsMs.Clear();
        _reactionTimesMs.Clear();
        _lastShotTickMs = 0;
        _cachedToolHit = string.Empty;

        // Asynchronous read-only check so UI/render loop never stalls
        Task.Run(() =>
        {
            _cachedToolHit = ScanRunningProhibitedTool();
        });
    }

    public void SetPaused(bool paused)
    {
        if (paused && !_isPaused)
        {
            _isPaused = true;
            _pauseStartStopwatchTicks = Stopwatch.GetTimestamp();
            _pauseStartWallTickMs = Environment.TickCount64;
        }
        else if (!paused && _isPaused)
        {
            _pausedStopwatchTicks += Math.Max(0L, Stopwatch.GetTimestamp() - _pauseStartStopwatchTicks);
            _pausedWallTickMs += Math.Max(0L, Environment.TickCount64 - _pauseStartWallTickMs);
            _isPaused = false;
        }
    }

    public void RecordFrame(double deltaSeconds)
    {
        if (deltaSeconds > 0 && !_isPaused)
            _simulatedElapsedSeconds += deltaSeconds;
    }

    public void RecordShot(bool hit, double? reactionMs = null)
    {
        long nowMs = Stopwatch.GetTimestamp() * 1000L / Stopwatch.Frequency;
        if (_lastShotTickMs > 0)
        {
            double gap = nowMs - _lastShotTickMs;
            if (gap >= 0 && gap < 5000)
                _shotIntervalsMs.Add(gap);
        }
        _lastShotTickMs = nowMs;

        if (hit && reactionMs.HasValue && reactionMs.Value > 0)
            _reactionTimesMs.Add(reactionMs.Value);
    }

    public AntiCheatReport EvaluateSession(
        SessionMetrics metrics,
        ScenarioConfig scenario,
        RawInputManager.InputAuthenticitySnapshot inputSnap,
        bool integrityValid,
        string? preScannedTool = null)
    {
        if (_isPaused)
            SetPaused(false);

        double wallElapsedSec = _sessionStartWallTickMs > 0
            ? Math.Max(0.1, (Environment.TickCount64 - _sessionStartWallTickMs - _pausedWallTickMs) / 1000.0)
            : metrics.ElapsedSeconds;
        double qpcElapsedSec = _sessionStartStopwatchTicks > 0
            ? Math.Max(0.1, (double)Math.Max(1L, Stopwatch.GetTimestamp() - _sessionStartStopwatchTicks - _pausedStopwatchTicks) / Stopwatch.Frequency)
            : metrics.ElapsedSeconds;

        double simElapsed = _simulatedElapsedSeconds > 0.5 ? _simulatedElapsedSeconds : metrics.ElapsedSeconds;
        double driftRatio = ComputeClockDriftRatio(simElapsed, wallElapsedSec, qpcElapsedSec);

        string tool = !string.IsNullOrWhiteSpace(preScannedTool)
            ? preScannedTool
            : (string.IsNullOrWhiteSpace(_cachedToolHit) ? ScanRunningProhibitedTool() : _cachedToolHit);

        LastReport = EvaluateTelemetry(
            metrics,
            scenario,
            inputSnap,
            driftRatio,
            _shotIntervalsMs,
            _reactionTimesMs,
            integrityValid,
            tool);
        return LastReport;
    }

    public static double ComputeClockDriftRatio(double simulatedSeconds, double wallSeconds, double qpcSeconds)
    {
        if (wallSeconds < 8.0 || qpcSeconds < 8.0 || simulatedSeconds < 5.0)
            return 0.0;

        double reference = Math.Max(wallSeconds, qpcSeconds);
        double diff = Math.Abs(simulatedSeconds - reference);
        return Math.Round(diff / reference, 4);
    }

    public static AntiCheatReport EvaluateTelemetry(
        SessionMetrics metrics,
        ScenarioConfig scenario,
        RawInputManager.InputAuthenticitySnapshot inputSnap,
        double clockDriftRatio,
        IReadOnlyList<double> shotIntervalsMs,
        IReadOnlyList<double> reactionTimesMs,
        bool integrityValid,
        string detectedToolName = "")
    {
        var flags = new List<string>();
        bool flagged = false;
        bool suspicious = false;

        long totalMoves = inputSnap.HardwareMoveEvents + inputSnap.InjectedMoveEvents;
        long totalClicks = inputSnap.HardwareLeftClicks + inputSnap.InjectedLeftClicks;
        long injectedTotal = inputSnap.InjectedMoveEvents + inputSnap.InjectedLeftClicks;

        double hwRatio = 1.0;
        if (totalMoves + totalClicks > 0)
        {
            hwRatio = (double)(inputSnap.HardwareMoveEvents + inputSnap.HardwareLeftClicks) / (totalMoves + totalClicks);
        }

        // 1. Database integrity tamper
        if (!integrityValid)
        {
            flags.Add("Database integrity check mismatch");
            flagged = true;
        }

        // 2. Prohibited memory / macro software open
        if (!string.IsNullOrWhiteSpace(detectedToolName))
        {
            flags.Add($"Prohibited external tool detected ({detectedToolName})");
            flagged = true;
        }

        // 3. Synthetic / Injected Raw Input clicks or aimbot movement (tolerant of OS/touchpad/driver zero-handle events)
        double injectedClickRatio = totalClicks > 0 ? (double)inputSnap.InjectedLeftClicks / totalClicks : 0.0;
        if (inputSnap.InjectedLeftClicks >= 8 && (inputSnap.HardwareLeftClicks == 0 || injectedClickRatio >= 0.35))
        {
            flags.Add($"Synthetic mouse click injection detected ({inputSnap.InjectedLeftClicks} events)");
            flagged = true;
        }
        else if (inputSnap.InjectedMoveEvents >= 40 && hwRatio < 0.65)
        {
            flags.Add($"External software cursor injection ({100.0 * (1.0 - hwRatio):F0}% non-hardware)");
            flagged = true;
        }
        else if ((inputSnap.InjectedLeftClicks >= 5 && injectedClickRatio >= 0.25) ||
                 (inputSnap.InjectedMoveEvents >= 25 && hwRatio < 0.75))
        {
            flags.Add($"Minor synthetic input activity ({injectedTotal} events)");
            suspicious = true;
        }

        // 4. Time dilation / speedhack clock drift check
        if (clockDriftRatio >= 0.25)
        {
            flags.Add($"Speedhack / clock dilation detected ({clockDriftRatio * 100.0:F0}% drift)");
            flagged = true;
        }
        else if (clockDriftRatio >= 0.16)
        {
            flags.Add($"Elevated frame clock drift ({clockDriftRatio * 100.0:F0}%)");
            suspicious = true;
        }

        // 5. Inhuman auto-clicker / triggerbot telemetry check
        if (!scenario.IsTrackingMode && shotIntervalsMs.Count >= 16)
        {
            double avgInterval = shotIntervalsMs.Average();
            if (avgInterval < 28.0) // > 35.7 CPS sustained single-click firing
            {
                flags.Add($"Macro / autoclicker cadence ({1000.0 / avgInterval:F1} CPS)");
                flagged = true;
            }
        }

        if (!scenario.IsTrackingMode && reactionTimesMs.Count >= 8)
        {
            double avgRx = reactionTimesMs.Average();
            double variance = reactionTimesMs.Average(r => (r - avgRx) * (r - avgRx));
            double stdDev = Math.Sqrt(variance);
            if (avgRx < 55.0)
            {
                flags.Add($"Inhuman flick reaction latency ({avgRx:F0} ms avg)");
                flagged = true;
            }
            else if (avgRx < 95.0 && stdDev < 5.0)
            {
                flags.Add($"Robotic low-variance trigger cadence ({stdDev:F1} ms jitter)");
                flagged = true;
            }
        }

        // 6. Metric & Score physical upper-bound sanity validation
        double safeDuration = Math.Max(1.0, metrics.ElapsedSeconds);
        double maxTheoreticalHits = scenario.IsTrackingMode
            ? safeDuration * 22.0 + 10.0
            : safeDuration * 28.0 + 10.0;
        if (metrics.Hits > maxTheoreticalHits || metrics.Score < 0 || metrics.AccuracyPercent > 100.01)
        {
            flags.Add("Score or hit count exceeds physical simulation bounds");
            flagged = true;
        }

        AntiCheatVerdict verdict = flagged
            ? AntiCheatVerdict.Flagged
            : (suspicious ? AntiCheatVerdict.Suspicious : AntiCheatVerdict.Clean);

        string summary = verdict switch
        {
            AntiCheatVerdict.Clean => "ORBAIM Anti-Cheat Verified · Clean hardware Raw Input & valid telemetry.",
            AntiCheatVerdict.Suspicious => $"Anti-Cheat Warning: {string.Join("; ", flags)}",
            _ => $"Ranked/Online Voided ({flags.Count} violation{(flags.Count == 1 ? "" : "s")}): {string.Join("; ", flags)}"
        };

        return new AntiCheatReport(
            Verdict: verdict,
            Flags: flags,
            HardwareInputRatio: Math.Round(hwRatio, 4),
            InjectedEvents: injectedTotal,
            ClockDriftRatio: clockDriftRatio,
            IntegrityValid: integrityValid,
            DetectedToolName: detectedToolName,
            Summary: summary,
            EvaluatedAtUtc: DateTime.UtcNow.ToString("O"));
    }

    public static string ScanRunningProhibitedTool()
    {
        if (!OperatingSystem.IsWindows())
            return string.Empty;

        try
        {
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    string name = proc.ProcessName.ToLowerInvariant();
                    foreach (string sig in ProhibitedProcessSignatures)
                    {
                        if (name.Contains(sig, StringComparison.Ordinal))
                            return proc.ProcessName;
                    }
                }
                catch
                {
                    // Access denied on protected OS processes
                }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        catch
        {
            // Non-fatal fallback if process enumeration is restricted
        }

        return string.Empty;
    }
}
