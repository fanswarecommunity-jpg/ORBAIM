using System.Text.Json;
using Microsoft.Data.Sqlite;
using ORBAIMobile.Core;
using ORBAIMobile.Scenarios;
using ORBAIMobile.Security;

namespace ORBAIMobile.Storage;

public sealed class MobileDb : IDisposable
{
    private readonly SqliteConnection _connection;

    public MobileDb(string dbPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        _connection = new SqliteConnection($"Data Source={dbPath}");
        _connection.Open();
        InitializeSchema();
    }

    private void InitializeSchema()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS training_sessions (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                scenario_id TEXT NOT NULL,
                scenario_name TEXT NOT NULL,
                difficulty TEXT NOT NULL,
                score INTEGER NOT NULL,
                hits INTEGER NOT NULL,
                misses INTEGER NOT NULL,
                targets_destroyed INTEGER NOT NULL,
                accuracy_percent REAL NOT NULL,
                avg_reaction_ms REAL NOT NULL,
                hits_per_minute REAL NOT NULL,
                duration_seconds REAL NOT NULL,
                created_at_utc TEXT NOT NULL,
                elo_before INTEGER NOT NULL DEFAULT 0,
                elo_after INTEGER NOT NULL DEFAULT 0,
                elo_delta INTEGER NOT NULL DEFAULT 0,
                rank_label TEXT NOT NULL DEFAULT 'No Rank',
                anti_cheat_status TEXT NOT NULL DEFAULT 'Verified',
                play_mode TEXT NOT NULL DEFAULT 'Ranked',
                integrity_hash TEXT NOT NULL DEFAULT ''
            );
            CREATE TABLE IF NOT EXISTS config_profiles (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL UNIQUE,
                game_id TEXT NOT NULL,
                original_text TEXT NOT NULL,
                decoded_json TEXT NOT NULL,
                field_count INTEGER NOT NULL DEFAULT 0,
                created_at_utc TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS app_settings (
                key TEXT PRIMARY KEY,
                value_json TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS ranked_profile (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                elo INTEGER NOT NULL DEFAULT 0,
                peak_elo INTEGER NOT NULL DEFAULT 0,
                matches_played INTEGER NOT NULL DEFAULT 0,
                rank_label TEXT NOT NULL DEFAULT 'No Rank',
                integrity_hash TEXT NOT NULL DEFAULT '',
                updated_at_utc TEXT NOT NULL
            );
            INSERT OR IGNORE INTO ranked_profile (id, elo, peak_elo, matches_played, rank_label, integrity_hash, updated_at_utc)
            VALUES (1, 0, 0, 0, 'No Rank', '', datetime('now'));
        """;
        cmd.ExecuteNonQuery();
    }

    public UserSettings LoadSettings()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT value_json FROM app_settings WHERE key = 'user_settings';";
        object? raw = cmd.ExecuteScalar();
        if (raw is not string json || string.IsNullOrWhiteSpace(json))
            return new UserSettings();
        try { return JsonSerializer.Deserialize<UserSettings>(json) ?? new UserSettings(); }
        catch { return new UserSettings(); }
    }

    public void SaveSettings(UserSettings settings)
    {
        string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO app_settings (key, value_json, updated_at_utc)
            VALUES ('user_settings', $json, $now)
            ON CONFLICT(key) DO UPDATE SET value_json = excluded.value_json, updated_at_utc = excluded.updated_at_utc;
        """;
        cmd.Parameters.AddWithValue("$json", json);
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public RankedProfile GetRankedProfile()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT elo, peak_elo, matches_played, rank_label, updated_at_utc FROM ranked_profile WHERE id = 1;";
        using var r = cmd.ExecuteReader();
        if (r.Read())
            return new RankedProfile { Elo = r.GetInt32(0), PeakElo = r.GetInt32(1), MatchesPlayed = r.GetInt32(2), RankLabel = r.GetString(3), UpdatedAtUtc = r.GetString(4) };
        return new RankedProfile();
    }

    public bool IsRankedIntegrityValid()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT elo, peak_elo, matches_played, rank_label, integrity_hash FROM ranked_profile WHERE id = 1;";
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return true;
        return IntegritySeal.VerifyRankedProfileSeal(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2), r.GetString(3), r.IsDBNull(4) ? "" : r.GetString(4));
    }

    public void SaveRankedProfile(RankedProfile profile)
    {
        int safeElo = Math.Max(0, profile.Elo);
        int safePeak = Math.Max(0, profile.PeakElo);
        int safeMatches = Math.Max(0, profile.MatchesPlayed);
        string rank = string.IsNullOrWhiteSpace(profile.RankLabel) ? "No Rank" : profile.RankLabel;
        string now = DateTime.UtcNow.ToString("O");
        string seal = IntegritySeal.ComputeRankedProfileSeal(safeElo, safePeak, safeMatches, rank);

        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            UPDATE ranked_profile SET elo = $elo, peak_elo = $peak, matches_played = $matches, rank_label = $rank, integrity_hash = $seal, updated_at_utc = $now WHERE id = 1;
        """;
        cmd.Parameters.AddWithValue("$elo", safeElo);
        cmd.Parameters.AddWithValue("$peak", safePeak);
        cmd.Parameters.AddWithValue("$matches", safeMatches);
        cmd.Parameters.AddWithValue("$rank", rank);
        cmd.Parameters.AddWithValue("$seal", seal);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.ExecuteNonQuery();
    }

    public void ResetRankedProfile() => SaveRankedProfile(new RankedProfile());

    public int GetBestScore(string scenarioName)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(MAX(score), 0) FROM training_sessions WHERE scenario_name = $name;";
        cmd.Parameters.AddWithValue("$name", scenarioName);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public (bool IsPersonalBest, EloMatchOutcome EloOutcome) SaveSessionWithRank(
        SessionMetrics metrics,
        ScenarioConfig scenario,
        AntiCheatReport acReport,
        SessionPlayMode playMode)
    {
        int prevBest = GetBestScore(metrics.ScenarioName);
        bool pb = metrics.Score > prevBest && metrics.Score > 0;
        metrics.IsPersonalBest = pb;

        var profile = GetRankedProfile();
        var beforeRank = RankCalculator.ResolveRank(profile.Elo, profile.MatchesPlayed);
        EloMatchOutcome eloOutcome;

        if (playMode == SessionPlayMode.Normal)
        {
            eloOutcome = new EloMatchOutcome(false, false, profile.Elo, profile.Elo, 0, beforeRank, beforeRank,
                "Normal (Unranked) match — Competitive ELO unchanged.");
        }
        else if (!acReport.IsRankedEligible)
        {
            eloOutcome = new EloMatchOutcome(false, false, profile.Elo, profile.Elo, 0, beforeRank, beforeRank,
                $"Ranked ELO withheld by Anti-Cheat: {acReport.Summary}");
            pb = false;
            metrics.IsPersonalBest = false;
        }
        else
        {
            eloOutcome = RankCalculator.EvaluateMatchElo(profile.Elo, profile.MatchesPlayed, metrics, scenario.Id, scenario.Difficulty, scenario.DurationSeconds);
            if (eloOutcome.Applied)
            {
                SaveRankedProfile(new RankedProfile
                {
                    Elo = eloOutcome.EloAfter,
                    PeakElo = Math.Max(profile.PeakElo, eloOutcome.EloAfter),
                    MatchesPlayed = profile.MatchesPlayed + 1,
                    RankLabel = eloOutcome.RankAfter.DisplayName,
                    UpdatedAtUtc = DateTime.UtcNow.ToString("O")
                });
            }
        }

        string seal = IntegritySeal.ComputeSessionSeal(scenario.Id, metrics.Score, metrics.Hits, metrics.Misses, metrics.AccuracyPercent, eloOutcome.EloAfter, acReport.BadgeLabel);
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO training_sessions (
                scenario_id, scenario_name, difficulty, score, hits, misses, targets_destroyed,
                accuracy_percent, avg_reaction_ms, hits_per_minute, duration_seconds, created_at_utc,
                elo_before, elo_after, elo_delta, rank_label, anti_cheat_status, play_mode, integrity_hash
            ) VALUES (
                $sid, $sname, $diff, $sc, $h, $m, $td, $acc, $rx, $hpm, $dur, $now,
                $eb, $ea, $ed, $rl, $ac, $pm, $seal
            );
        """;
        cmd.Parameters.AddWithValue("$sid", scenario.Id);
        cmd.Parameters.AddWithValue("$sname", metrics.ScenarioName);
        cmd.Parameters.AddWithValue("$diff", scenario.Difficulty);
        cmd.Parameters.AddWithValue("$sc", metrics.Score);
        cmd.Parameters.AddWithValue("$h", metrics.Hits);
        cmd.Parameters.AddWithValue("$m", metrics.Misses);
        cmd.Parameters.AddWithValue("$td", metrics.TargetsDestroyed);
        cmd.Parameters.AddWithValue("$acc", metrics.AccuracyPercent);
        cmd.Parameters.AddWithValue("$rx", metrics.AverageReactionMs);
        cmd.Parameters.AddWithValue("$hpm", metrics.HitsPerMinute);
        cmd.Parameters.AddWithValue("$dur", metrics.ElapsedSeconds);
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$eb", eloOutcome.EloBefore);
        cmd.Parameters.AddWithValue("$ea", eloOutcome.EloAfter);
        cmd.Parameters.AddWithValue("$ed", eloOutcome.EloDelta);
        cmd.Parameters.AddWithValue("$rl", eloOutcome.RankAfter.DisplayName);
        cmd.Parameters.AddWithValue("$ac", acReport.BadgeLabel);
        cmd.Parameters.AddWithValue("$pm", playMode == SessionPlayMode.Normal ? "Normal" : "Ranked");
        cmd.Parameters.AddWithValue("$seal", seal);
        cmd.ExecuteNonQuery();

        return (pb, eloOutcome);
    }

    public List<TrainingSessionRecord> GetSessions(int limit = 150)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, scenario_id, scenario_name, difficulty, score, hits, misses, targets_destroyed,
                   accuracy_percent, avg_reaction_ms, hits_per_minute, duration_seconds, created_at_utc,
                   elo_before, elo_after, elo_delta, rank_label, anti_cheat_status, play_mode
            FROM training_sessions ORDER BY id DESC LIMIT $limit;
        """;
        cmd.Parameters.AddWithValue("$limit", limit);
        var list = new List<TrainingSessionRecord>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7),
                r.GetDouble(8), r.GetDouble(9), r.GetDouble(10), r.GetDouble(11), r.GetString(12), r.GetInt32(13), r.GetInt32(14), r.GetInt32(15),
                r.GetString(16), r.GetString(17), r.GetString(18)));
        return list;
    }

    public List<TrainingSessionRecord> GetTopRuns(int limit = 50)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, scenario_id, scenario_name, difficulty, score, hits, misses, targets_destroyed,
                   accuracy_percent, avg_reaction_ms, hits_per_minute, duration_seconds, created_at_utc,
                   elo_before, elo_after, elo_delta, rank_label, anti_cheat_status, play_mode
            FROM training_sessions ORDER BY score DESC, accuracy_percent DESC LIMIT $limit;
        """;
        cmd.Parameters.AddWithValue("$limit", limit);
        var list = new List<TrainingSessionRecord>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), r.GetInt32(7),
                r.GetDouble(8), r.GetDouble(9), r.GetDouble(10), r.GetDouble(11), r.GetString(12), r.GetInt32(13), r.GetInt32(14), r.GetInt32(15),
                r.GetString(16), r.GetString(17), r.GetString(18)));
        return list;
    }

    public List<ScenarioBestSummary> GetScenarioBests()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            SELECT scenario_id, scenario_name, MAX(score), MAX(accuracy_percent),
                   MIN(CASE WHEN avg_reaction_ms > 0 THEN avg_reaction_ms END), COUNT(*)
            FROM training_sessions GROUP BY scenario_id, scenario_name ORDER BY MAX(score) DESC;
        """;
        var list = new List<ScenarioBestSummary>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new(r.GetString(0), r.GetString(1), r.GetInt32(2), Math.Round(r.GetDouble(3), 1), r.IsDBNull(4) ? null : r.GetDouble(4), r.GetInt32(5)));
        return list;
    }

    public List<SavedProfileRecord> GetSavedProfiles()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT id, name, game_id, original_text, decoded_json, field_count, created_at_utc, updated_at_utc FROM config_profiles ORDER BY updated_at_utc DESC;";
        var list = new List<SavedProfileRecord>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt32(5), r.GetString(6), r.GetString(7)));
        return list;
    }

    public void SaveConfigProfile(string name, string gameId, string orig, string decodedJson, int fieldCount)
    {
        string now = DateTime.UtcNow.ToString("O");
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO config_profiles (name, game_id, original_text, decoded_json, field_count, created_at_utc, updated_at_utc)
            VALUES ($n, $g, $o, $d, $c, $now, $now)
            ON CONFLICT(name) DO UPDATE SET game_id = excluded.game_id, original_text = excluded.original_text, decoded_json = excluded.decoded_json, field_count = excluded.field_count, updated_at_utc = excluded.updated_at_utc;
        """;
        cmd.Parameters.AddWithValue("$n", name.Trim());
        cmd.Parameters.AddWithValue("$g", gameId);
        cmd.Parameters.AddWithValue("$o", orig);
        cmd.Parameters.AddWithValue("$d", decodedJson);
        cmd.Parameters.AddWithValue("$c", fieldCount);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.ExecuteNonQuery();
    }

    public void DeleteConfigProfile(long id)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "DELETE FROM config_profiles WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public void Dispose() => _connection.Dispose();
}
