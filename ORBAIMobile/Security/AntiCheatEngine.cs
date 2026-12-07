using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using ORBAIMobile.Core;
using ORBAIMobile.Scenarios;

namespace ORBAIMobile.Security;

public enum AntiCheatVerdict
{
    Clean = 0,
    Suspicious = 1,
    Flagged = 2
}

public sealed record AntiCheatReport(
    AntiCheatVerdict Verdict,
    IReadOnlyList<string> Flags,
    double ClockDriftRatio,
    bool IntegrityValid,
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

public static class IntegritySeal
{
    // Identical domain salt to ORBAIM Desktop so Archnemesis Top 100 proofs verify identically across platforms
    private const string AppDomainSalt = "ORBAIM-AC-v1.0.3::8F4B9A2C-3E14-4C91-9A72-6D4E5F8A1201";

    public static string ComputeRankedProfileSeal(int elo, int peakElo, int matchesPlayed, string rankLabel)
    {
        string deviceScope = Android.OS.Build.Model ?? "ANDROID";
        string payload = string.Create(
            CultureInfo.InvariantCulture,
            $"RANK|{deviceScope}|{elo}|{peakElo}|{matchesPlayed}|{rankLabel}|{AppDomainSalt}");
        return Sha256Hex(payload);
    }

    public static bool VerifyRankedProfileSeal(int elo, int peakElo, int matchesPlayed, string rankLabel, string? storedHash)
    {
        if (elo == 0 && peakElo == 0 && matchesPlayed == 0 && string.IsNullOrWhiteSpace(storedHash))
            return true;
        if (string.IsNullOrWhiteSpace(storedHash))
            return false;
        return string.Equals(ComputeRankedProfileSeal(elo, peakElo, matchesPlayed, rankLabel), storedHash.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static string ComputeSessionSeal(string scenarioId, int score, int hits, int misses, double accuracyPercent, int eloAfter, string acStatus)
    {
        string deviceScope = Android.OS.Build.Model ?? "ANDROID";
        string payload = string.Create(
            CultureInfo.InvariantCulture,
            $"SESSION|{deviceScope}|{scenarioId}|{score}|{hits}|{misses}|{accuracyPercent:F2}|{eloAfter}|{acStatus}|{AppDomainSalt}");
        return Sha256Hex(payload);
    }

    public static string ComputeOnlineSubmissionProof(string playerHandle, int elo, int peakElo, int matchesPlayed, double avgAccuracy, string appVersion, string antiCheatBadge)
    {
        string payload = string.Create(
            CultureInfo.InvariantCulture,
            $"ONLINE|{playerHandle.Trim()}|{elo}|{peakElo}|{matchesPlayed}|{avgAccuracy:F2}|{appVersion}|{antiCheatBadge}|{AppDomainSalt}");
        return Sha256Hex(payload)[..24];
    }

    public static bool VerifyOnlineSubmissionProof(string playerHandle, int elo, int peakElo, int matchesPlayed, double avgAccuracy, string appVersion, string antiCheatBadge, string? storedProof)
    {
        if (string.IsNullOrWhiteSpace(storedProof))
            return false;
        string expected = ComputeOnlineSubmissionProof(playerHandle, elo, peakElo, matchesPlayed, avgAccuracy, appVersion, antiCheatBadge);
        return string.Equals(expected, storedProof.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static string Sha256Hex(string input)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(hash);
    }
}

public sealed class AntiCheatMonitor
{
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

    public AntiCheatReport LastReport { get; private set; } = CreateCleanBaseline();

    public static AntiCheatReport CreateCleanBaseline(bool integrityValid = true) => new(
        Verdict: integrityValid ? AntiCheatVerdict.Clean : AntiCheatVerdict.Flagged,
        Flags: integrityValid ? [] : ["Database Integrity Tamper"],
        ClockDriftRatio: 0.0,
        IntegrityValid: integrityValid,
        Summary: integrityValid
            ? "ORBAIM Fair-Play Shield active · Touch & Integrity verified."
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
            if (gap is >= 0 and < 5000)
                _shotIntervalsMs.Add(gap);
        }
        _lastShotTickMs = nowMs;

        if (hit && reactionMs is > 0)
            _reactionTimesMs.Add(reactionMs.Value);
    }

    public AntiCheatReport EvaluateSession(SessionMetrics metrics, ScenarioConfig scenario, bool integrityValid)
    {
        if (_isPaused) SetPaused(false);

        double wallSec = _sessionStartWallTickMs > 0
            ? Math.Max(0.1, (Environment.TickCount64 - _sessionStartWallTickMs - _pausedWallTickMs) / 1000.0)
            : metrics.ElapsedSeconds;
        double qpcSec = _sessionStartStopwatchTicks > 0
            ? Math.Max(0.1, (double)Math.Max(1L, Stopwatch.GetTimestamp() - _sessionStartStopwatchTicks - _pausedStopwatchTicks) / Stopwatch.Frequency)
            : metrics.ElapsedSeconds;

        double simSec = _simulatedElapsedSeconds > 0.5 ? _simulatedElapsedSeconds : metrics.ElapsedSeconds;
        double drift = (wallSec >= 8.0 && qpcSec >= 8.0 && simSec >= 5.0)
            ? Math.Round(Math.Abs(simSec - Math.Max(wallSec, qpcSec)) / Math.Max(wallSec, qpcSec), 4)
            : 0.0;

        var flags = new List<string>();
        bool flagged = false;
        bool suspicious = false;

        if (!integrityValid)
        {
            flags.Add("Database integrity check mismatch");
            flagged = true;
        }
        if (drift >= 0.25)
        {
            flags.Add($"Clock dilation detected ({drift * 100.0:F0}% drift)");
            flagged = true;
        }
        else if (drift >= 0.16)
        {
            flags.Add($"Elevated frame clock drift ({drift * 100.0:F0}%)");
            suspicious = true;
        }

        if (!scenario.IsTrackingMode && _shotIntervalsMs.Count >= 16)
        {
            double avgInterval = _shotIntervalsMs.Average();
            if (avgInterval < 28.0)
            {
                flags.Add($"Macro / autoclicker cadence ({1000.0 / avgInterval:F1} CPS)");
                flagged = true;
            }
        }

        if (!scenario.IsTrackingMode && _reactionTimesMs.Count >= 8)
        {
            double avgRx = _reactionTimesMs.Average();
            double stdDev = Math.Sqrt(_reactionTimesMs.Average(r => (r - avgRx) * (r - avgRx)));
            if (avgRx < 55.0)
            {
                flags.Add($"Inhuman reaction latency ({avgRx:F0} ms)");
                flagged = true;
            }
            else if (avgRx < 95.0 && stdDev < 5.0)
            {
                flags.Add($"Robotic low-variance cadence ({stdDev:F1} ms)");
                flagged = true;
            }
        }

        double safeDur = Math.Max(1.0, metrics.ElapsedSeconds);
        double maxHits = scenario.IsTrackingMode ? safeDur * 22.0 + 10.0 : safeDur * 28.0 + 10.0;
        if (metrics.Hits > maxHits || metrics.Score < 0 || metrics.AccuracyPercent > 100.01)
        {
            flags.Add("Score or hit count exceeds physical simulation bounds");
            flagged = true;
        }

        AntiCheatVerdict verdict = flagged ? AntiCheatVerdict.Flagged : (suspicious ? AntiCheatVerdict.Suspicious : AntiCheatVerdict.Clean);
        string summary = verdict switch
        {
            AntiCheatVerdict.Clean => "ORBAIM Anti-Cheat Verified · Clean touch input & valid telemetry.",
            AntiCheatVerdict.Suspicious => $"Anti-Cheat Warning: {string.Join("; ", flags)}",
            _ => $"Ranked/Online Voided ({flags.Count}): {string.Join("; ", flags)}"
        };

        LastReport = new AntiCheatReport(verdict, flags, drift, integrityValid, summary, DateTime.UtcNow.ToString("O"));
        return LastReport;
    }
}
