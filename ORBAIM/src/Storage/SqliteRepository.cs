using System.Text.Json;
using Microsoft.Data.Sqlite;
using ORBAIM.Core;
using ORBAIM.Overlay;
using ORBAIM.Scenarios;
using ORBAIM.Security;
using ORBAIM.Training;

namespace ORBAIM.Storage;

public sealed class SqliteRepository : IDisposable
{
    private readonly SqliteConnection _connection;

    public SqliteRepository(string dbPath)
    {
        string full = Path.GetFullPath(dbPath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        _connection = new SqliteConnection($"Data Source={full}");
        _connection.Open();
        InitializeSchema();
    }

    private void InitializeSchema()
    {
        using (var cmd = _connection.CreateCommand())
        {
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS training_sessions (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    scenario_id TEXT NOT NULL DEFAULT 'Gridshot',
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
                    created_at_utc TEXT NOT NULL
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

                CREATE TABLE IF NOT EXISTS crosshair_presets (
                    id TEXT PRIMARY KEY,
                    name TEXT NOT NULL,
                    description TEXT NOT NULL DEFAULT '',
                    is_builtin INTEGER NOT NULL DEFAULT 0,
                    crosshair_json TEXT NOT NULL,
                    updated_at_utc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS overlay_game_profiles (
                    id TEXT PRIMARY KEY,
                    display_name TEXT NOT NULL,
                    process_names_json TEXT NOT NULL,
                    title_hints_json TEXT NOT NULL DEFAULT '[]',
                    executable_path TEXT NOT NULL DEFAULT '',
                    compatibility INTEGER NOT NULL DEFAULT 1,
                    compatibility_note TEXT NOT NULL DEFAULT '',
                    assigned_preset_id TEXT,
                    custom_crosshair_json TEXT,
                    overlay_enabled INTEGER NOT NULL DEFAULT 1,
                    is_builtin INTEGER NOT NULL DEFAULT 0,
                    default_preset_id TEXT,
                    updated_at_utc TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS ranked_profile (
                    id INTEGER PRIMARY KEY CHECK (id = 1),
                    elo INTEGER NOT NULL DEFAULT 0,
                    peak_elo INTEGER NOT NULL DEFAULT 0,
                    matches_played INTEGER NOT NULL DEFAULT 0,
                    rank_label TEXT NOT NULL DEFAULT 'No Rank',
                    updated_at_utc TEXT NOT NULL
                );
            """;
            cmd.ExecuteNonQuery();
        }

        // Preserve existing user databases created before desktop migration by safely adding any new columns
        EnsureColumnExists("training_sessions", "scenario_id", "TEXT NOT NULL DEFAULT 'Gridshot'");
        EnsureColumnExists("training_sessions", "elo_before", "INTEGER NOT NULL DEFAULT 0");
        EnsureColumnExists("training_sessions", "elo_after", "INTEGER NOT NULL DEFAULT 0");
        EnsureColumnExists("training_sessions", "elo_delta", "INTEGER NOT NULL DEFAULT 0");
        EnsureColumnExists("training_sessions", "rank_label", "TEXT NOT NULL DEFAULT 'No Rank'");
        EnsureColumnExists("training_sessions", "anti_cheat_status", "TEXT NOT NULL DEFAULT 'Verified'");
        EnsureColumnExists("training_sessions", "play_mode", "TEXT NOT NULL DEFAULT 'Ranked'");
        EnsureColumnExists("training_sessions", "integrity_hash", "TEXT NOT NULL DEFAULT ''");
        EnsureColumnExists("ranked_profile", "integrity_hash", "TEXT NOT NULL DEFAULT ''");
        EnsureColumnExists("config_profiles", "field_count", "INTEGER NOT NULL DEFAULT 0");
        EnsureRankedProfileRow();
        SeedDefaultOverlayCatalog();
    }

    private void EnsureRankedProfileRow()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            INSERT OR IGNORE INTO ranked_profile (id, elo, peak_elo, matches_played, rank_label, updated_at_utc)
            VALUES (1, 0, 0, 0, 'No Rank', $now);
        """;
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    private void SeedDefaultOverlayCatalog()
    {
        string now = DateTime.UtcNow.ToString("O");
        foreach (var preset in DefaultOverlayCatalog.BuiltInPresets)
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = """
                INSERT OR IGNORE INTO crosshair_presets (id, name, description, is_builtin, crosshair_json, updated_at_utc)
                VALUES ($id, $name, $desc, 1, $json, $now);
            """;
            cmd.Parameters.AddWithValue("$id", preset.Id);
            cmd.Parameters.AddWithValue("$name", preset.Name);
            cmd.Parameters.AddWithValue("$desc", preset.Description);
            cmd.Parameters.AddWithValue("$json", JsonSerializer.Serialize(preset.Crosshair));
            cmd.Parameters.AddWithValue("$now", now);
            cmd.ExecuteNonQuery();
        }

        foreach (var game in DefaultOverlayCatalog.BuiltInGames)
        {
            using var cmd = _connection.CreateCommand();
            cmd.CommandText = """
                INSERT OR IGNORE INTO overlay_game_profiles (
                    id, display_name, process_names_json, title_hints_json, executable_path,
                    compatibility, compatibility_note, assigned_preset_id, custom_crosshair_json,
                    overlay_enabled, is_builtin, default_preset_id, updated_at_utc
                ) VALUES (
                    $id, $name, $procs, $hints, $exe,
                    $compat, $note, $presetId, NULL,
                    $enabled, 1, $defaultPreset, $now
                );
            """;
            cmd.Parameters.AddWithValue("$id", game.Id);
            cmd.Parameters.AddWithValue("$name", game.DisplayName);
            cmd.Parameters.AddWithValue("$procs", JsonSerializer.Serialize(game.ProcessNames));
            cmd.Parameters.AddWithValue("$hints", JsonSerializer.Serialize(game.WindowTitleHints));
            cmd.Parameters.AddWithValue("$exe", game.ExecutablePath);
            cmd.Parameters.AddWithValue("$compat", (int)game.Compatibility);
            cmd.Parameters.AddWithValue("$note", game.CompatibilityNote);
            cmd.Parameters.AddWithValue("$presetId", (object?)game.AssignedPresetId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$enabled", game.OverlayEnabledForGame ? 1 : 0);
            cmd.Parameters.AddWithValue("$defaultPreset", (object?)game.DefaultPresetId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$now", now);
            cmd.ExecuteNonQuery();
        }
    }

    private void EnsureColumnExists(string table, string column, string definition)
    {
        using var check = _connection.CreateCommand();
        check.CommandText = $"PRAGMA table_info({table});";
        bool found = false;
        using (var reader = check.ExecuteReader())
        {
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }
        }
        if (!found)
        {
            using var alter = _connection.CreateCommand();
            alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
            alter.ExecuteNonQuery();
        }
    }

    public bool SaveSession(SessionMetrics metrics, string difficulty)
        => SaveSessionWithRank(metrics, new ScenarioConfig
        {
            Kind = Enum.TryParse<ScenarioKind>(metrics.ScenarioId, out var k) ? k : ScenarioKind.Gridshot,
            Name = metrics.ScenarioName,
            Difficulty = difficulty
        }).IsPersonalBest;

    public bool IsRankedIntegrityValid()
    {
        EnsureRankedProfileRow();
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT elo, peak_elo, matches_played, rank_label, integrity_hash FROM ranked_profile WHERE id = 1;";
        using var reader = cmd.ExecuteReader();
        if (!reader.Read())
            return true;

        int elo = reader.GetInt32(0);
        int peakElo = reader.GetInt32(1);
        int matchesPlayed = reader.GetInt32(2);
        string rankLabel = reader.GetString(3);
        string storedHash = reader.IsDBNull(4) ? string.Empty : reader.GetString(4);

        // Migrate legacy unsealed rows from v1.0.1/v1.0.2 cleanly once on upgrade
        if (string.IsNullOrWhiteSpace(storedHash) && matchesPlayed > 0)
            return true;

        return IntegritySeal.VerifyRankedProfileSeal(elo, peakElo, matchesPlayed, rankLabel, storedHash);
    }

    public (bool IsPersonalBest, EloMatchOutcome EloOutcome) SaveSessionWithRank(
        SessionMetrics metrics,
        ScenarioConfig scenario,
        AntiCheatReport? antiCheatReport = null,
        SessionPlayMode playMode = SessionPlayMode.Ranked)
    {
        string scenarioId = string.IsNullOrWhiteSpace(metrics.ScenarioId)
            ? metrics.ScenarioName.Replace(" ", "")
            : metrics.ScenarioId;

        int previousBest = GetBestScore(metrics.ScenarioName);
        bool isPersonalBest = metrics.Score > previousBest && metrics.Score > 0;
        metrics.IsPersonalBest = isPersonalBest;

        var profile = GetRankedProfile();
        string acStatus = antiCheatReport?.BadgeLabel ?? "Verified";
        string playModeLabel = playMode == SessionPlayMode.Normal ? "Normal" : "Ranked";
        EloMatchOutcome eloOutcome;

        if (playMode == SessionPlayMode.Normal)
        {
            var beforeRank = RankCalculator.ResolveRank(profile.Elo, profile.MatchesPlayed);
            eloOutcome = new EloMatchOutcome(
                Applied: false,
                IsCalibrationMatch: false,
                EloBefore: profile.Elo,
                EloAfter: profile.Elo,
                EloDelta: 0,
                RankBefore: beforeRank,
                RankAfter: beforeRank,
                Reason: "Normal (Unranked) match — Competitive ELO unchanged.");
            if (antiCheatReport is not null && !antiCheatReport.IsRankedEligible)
            {
                isPersonalBest = false;
                metrics.IsPersonalBest = false;
            }
        }
        else if (antiCheatReport is not null && !antiCheatReport.IsRankedEligible)
        {
            var beforeRank = RankCalculator.ResolveRank(profile.Elo, profile.MatchesPlayed);
            eloOutcome = new EloMatchOutcome(
                Applied: false,
                IsCalibrationMatch: false,
                EloBefore: profile.Elo,
                EloAfter: profile.Elo,
                EloDelta: 0,
                RankBefore: beforeRank,
                RankAfter: beforeRank,
                Reason: $"Ranked ELO withheld by Anti-Cheat: {antiCheatReport.Summary}");
            isPersonalBest = false;
            metrics.IsPersonalBest = false;
        }
        else
        {
            eloOutcome = RankCalculator.EvaluateMatchElo(profile.Elo, profile.MatchesPlayed, metrics, scenario);
            if (eloOutcome.Applied)
            {
                int nextMatches = profile.MatchesPlayed + 1;
                int nextPeak = Math.Max(profile.PeakElo, eloOutcome.EloAfter);
                SaveRankedProfile(new RankedProfile
                {
                    Elo = eloOutcome.EloAfter,
                    PeakElo = nextPeak,
                    MatchesPlayed = nextMatches,
                    RankLabel = eloOutcome.RankAfter.DisplayName,
                    UpdatedAtUtc = DateTime.UtcNow.ToString("O")
                });
            }
        }

        string sessionSeal = IntegritySeal.ComputeSessionSeal(
            scenarioId,
            metrics.Score,
            metrics.Hits,
            metrics.Misses,
            metrics.AccuracyPercent,
            eloOutcome.EloAfter,
            acStatus);

        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO training_sessions (
                scenario_id, scenario_name, difficulty, score, hits, misses, targets_destroyed,
                accuracy_percent, avg_reaction_ms, hits_per_minute, duration_seconds, created_at_utc,
                elo_before, elo_after, elo_delta, rank_label, anti_cheat_status, play_mode, integrity_hash
            ) VALUES (
                $scenarioId, $scenario, $difficulty, $score, $hits, $misses, $destroyed,
                $accuracy, $reaction, $hpm, $duration, $createdAt,
                $eloBefore, $eloAfter, $eloDelta, $rankLabel, $acStatus, $playMode, $seal
            );
        """;
        cmd.Parameters.AddWithValue("$scenarioId", scenarioId);
        cmd.Parameters.AddWithValue("$scenario", metrics.ScenarioName);
        cmd.Parameters.AddWithValue("$difficulty", scenario.Difficulty);
        cmd.Parameters.AddWithValue("$score", metrics.Score);
        cmd.Parameters.AddWithValue("$hits", metrics.Hits);
        cmd.Parameters.AddWithValue("$misses", metrics.Misses);
        cmd.Parameters.AddWithValue("$destroyed", metrics.TargetsDestroyed);
        cmd.Parameters.AddWithValue("$accuracy", metrics.AccuracyPercent);
        cmd.Parameters.AddWithValue("$reaction", metrics.AverageReactionMs);
        cmd.Parameters.AddWithValue("$hpm", metrics.HitsPerMinute);
        cmd.Parameters.AddWithValue("$duration", metrics.ElapsedSeconds);
        cmd.Parameters.AddWithValue("$createdAt", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$eloBefore", eloOutcome.EloBefore);
        cmd.Parameters.AddWithValue("$eloAfter", eloOutcome.EloAfter);
        cmd.Parameters.AddWithValue("$eloDelta", eloOutcome.EloDelta);
        cmd.Parameters.AddWithValue("$rankLabel", eloOutcome.RankAfter.DisplayName);
        cmd.Parameters.AddWithValue("$acStatus", acStatus);
        cmd.Parameters.AddWithValue("$playMode", playModeLabel);
        cmd.Parameters.AddWithValue("$seal", sessionSeal);
        cmd.ExecuteNonQuery();

        return (isPersonalBest, eloOutcome);
    }

    public RankedProfile GetRankedProfile()
    {
        EnsureRankedProfileRow();
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT elo, peak_elo, matches_played, rank_label, updated_at_utc FROM ranked_profile WHERE id = 1;";
        using var reader = cmd.ExecuteReader();
        if (reader.Read())
        {
            return new RankedProfile
            {
                Elo = reader.GetInt32(0),
                PeakElo = reader.GetInt32(1),
                MatchesPlayed = reader.GetInt32(2),
                RankLabel = reader.GetString(3),
                UpdatedAtUtc = reader.GetString(4)
            };
        }
        return new RankedProfile();
    }

    public void SaveRankedProfile(RankedProfile profile)
    {
        int safeElo = Math.Max(0, profile.Elo);
        int safePeak = Math.Max(0, profile.PeakElo);
        int safeMatches = Math.Max(0, profile.MatchesPlayed);
        string safeRank = string.IsNullOrWhiteSpace(profile.RankLabel) ? "No Rank" : profile.RankLabel;
        string now = string.IsNullOrWhiteSpace(profile.UpdatedAtUtc) ? DateTime.UtcNow.ToString("O") : profile.UpdatedAtUtc;
        string hash = IntegritySeal.ComputeRankedProfileSeal(safeElo, safePeak, safeMatches, safeRank);

        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO ranked_profile (id, elo, peak_elo, matches_played, rank_label, integrity_hash, updated_at_utc)
            VALUES (1, $elo, $peak, $matches, $rank, $hash, $now)
            ON CONFLICT(id) DO UPDATE SET
                elo = excluded.elo,
                peak_elo = excluded.peak_elo,
                matches_played = excluded.matches_played,
                rank_label = excluded.rank_label,
                integrity_hash = excluded.integrity_hash,
                updated_at_utc = excluded.updated_at_utc;
        """;
        cmd.Parameters.AddWithValue("$elo", safeElo);
        cmd.Parameters.AddWithValue("$peak", safePeak);
        cmd.Parameters.AddWithValue("$matches", safeMatches);
        cmd.Parameters.AddWithValue("$rank", safeRank);
        cmd.Parameters.AddWithValue("$hash", hash);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.ExecuteNonQuery();
    }

    public void ResetRankedProfile()
    {
        SaveRankedProfile(new RankedProfile
        {
            Elo = 0,
            PeakElo = 0,
            MatchesPlayed = 0,
            RankLabel = "No Rank",
            UpdatedAtUtc = DateTime.UtcNow.ToString("O")
        });
    }

    public int GetBestScore(string scenarioName)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(MAX(score), 0) FROM training_sessions WHERE scenario_name = $scenario;";
        cmd.Parameters.AddWithValue("$scenario", scenarioName);
        object? result = cmd.ExecuteScalar();
        return Convert.ToInt32(result);
    }

    public List<TrainingSessionRecord> GetSessions(string? scenarioId = null, int limit = 200)
    {
        using var cmd = _connection.CreateCommand();
        if (!string.IsNullOrWhiteSpace(scenarioId) && scenarioId != "ALL")
        {
            cmd.CommandText = """
                SELECT id, scenario_id, scenario_name, difficulty, score, hits, misses, targets_destroyed,
                       accuracy_percent, avg_reaction_ms, hits_per_minute, duration_seconds, created_at_utc,
                       elo_before, elo_after, elo_delta, rank_label, anti_cheat_status, play_mode
                FROM training_sessions
                WHERE scenario_id = $scenarioId
                ORDER BY id DESC LIMIT $limit;
            """;
            cmd.Parameters.AddWithValue("$scenarioId", scenarioId);
        }
        else
        {
            cmd.CommandText = """
                SELECT id, scenario_id, scenario_name, difficulty, score, hits, misses, targets_destroyed,
                       accuracy_percent, avg_reaction_ms, hits_per_minute, duration_seconds, created_at_utc,
                       elo_before, elo_after, elo_delta, rank_label, anti_cheat_status, play_mode
                FROM training_sessions
                ORDER BY id DESC LIMIT $limit;
            """;
        }
        cmd.Parameters.AddWithValue("$limit", limit);

        var list = new List<TrainingSessionRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadSessionRow(reader));
        }
        return list;
    }

    public List<TrainingSessionRecord> GetTopRuns(string? scenarioId = null, int limit = 50)
    {
        using var cmd = _connection.CreateCommand();
        if (!string.IsNullOrWhiteSpace(scenarioId) && scenarioId != "ALL")
        {
            cmd.CommandText = """
                SELECT id, scenario_id, scenario_name, difficulty, score, hits, misses, targets_destroyed,
                       accuracy_percent, avg_reaction_ms, hits_per_minute, duration_seconds, created_at_utc,
                       elo_before, elo_after, elo_delta, rank_label, anti_cheat_status, play_mode
                FROM training_sessions
                WHERE scenario_id = $scenarioId
                ORDER BY score DESC, accuracy_percent DESC LIMIT $limit;
            """;
            cmd.Parameters.AddWithValue("$scenarioId", scenarioId);
        }
        else
        {
            cmd.CommandText = """
                SELECT id, scenario_id, scenario_name, difficulty, score, hits, misses, targets_destroyed,
                       accuracy_percent, avg_reaction_ms, hits_per_minute, duration_seconds, created_at_utc,
                       elo_before, elo_after, elo_delta, rank_label, anti_cheat_status, play_mode
                FROM training_sessions
                ORDER BY score DESC, accuracy_percent DESC LIMIT $limit;
            """;
        }
        cmd.Parameters.AddWithValue("$limit", limit);

        var list = new List<TrainingSessionRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadSessionRow(reader));
        }
        return list;
    }

    public List<ScenarioBestSummary> GetScenarioBests()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            SELECT scenario_id, scenario_name,
                   MAX(score) AS best_score,
                   MAX(accuracy_percent) AS best_accuracy,
                   MIN(CASE WHEN avg_reaction_ms > 0 THEN avg_reaction_ms END) AS fastest_reaction_ms,
                   COUNT(*) AS total_runs
            FROM training_sessions
            GROUP BY scenario_id, scenario_name
            ORDER BY best_score DESC;
        """;

        var list = new List<ScenarioBestSummary>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new ScenarioBestSummary(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetInt32(2),
                Math.Round(reader.GetDouble(3), 1),
                reader.IsDBNull(4) ? null : reader.GetDouble(4),
                reader.GetInt32(5)));
        }
        return list;
    }

    public bool ProfileExists(string name)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM config_profiles WHERE name = $name;";
        cmd.Parameters.AddWithValue("$name", name.Trim());
        return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
    }

    public List<SavedProfileRecord> GetSavedProfiles()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, name, game_id, original_text, decoded_json, field_count, created_at_utc, updated_at_utc
            FROM config_profiles
            ORDER BY updated_at_utc DESC;
        """;
        var list = new List<SavedProfileRecord>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new SavedProfileRecord(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetInt32(5),
                reader.GetString(6),
                reader.GetString(7)));
        }
        return list;
    }

    public void SaveConfigProfile(string name, string gameId, string originalText, string decodedJson, int fieldCount = 0)
    {
        string now = DateTime.UtcNow.ToString("O");
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO config_profiles (name, game_id, original_text, decoded_json, field_count, created_at_utc, updated_at_utc)
            VALUES ($name, $gameId, $orig, $decoded, $count, $now, $now)
            ON CONFLICT(name) DO UPDATE SET
                game_id = excluded.game_id,
                original_text = excluded.original_text,
                decoded_json = excluded.decoded_json,
                field_count = excluded.field_count,
                updated_at_utc = excluded.updated_at_utc;
        """;
        cmd.Parameters.AddWithValue("$name", name.Trim());
        cmd.Parameters.AddWithValue("$gameId", gameId);
        cmd.Parameters.AddWithValue("$orig", originalText);
        cmd.Parameters.AddWithValue("$decoded", decodedJson);
        cmd.Parameters.AddWithValue("$count", fieldCount);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.ExecuteNonQuery();
    }

    public bool RenameConfigProfile(long id, string newName)
    {
        string clean = newName.Trim();
        if (string.IsNullOrEmpty(clean)) return false;

        using var conflict = _connection.CreateCommand();
        conflict.CommandText = "SELECT COUNT(*) FROM config_profiles WHERE name = $name AND id != $id;";
        conflict.Parameters.AddWithValue("$name", clean);
        conflict.Parameters.AddWithValue("$id", id);
        if (Convert.ToInt32(conflict.ExecuteScalar()) > 0) return false;

        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "UPDATE config_profiles SET name = $name, updated_at_utc = $now WHERE id = $id;";
        cmd.Parameters.AddWithValue("$name", clean);
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    public bool DuplicateConfigProfile(long id)
    {
        var existing = GetSavedProfiles().FirstOrDefault(p => p.Id == id);
        if (existing is null) return false;

        string copyName = $"{existing.Name} (Copy)";
        int suffix = 2;
        while (ProfileExists(copyName))
        {
            copyName = $"{existing.Name} (Copy {suffix++})";
        }

        SaveConfigProfile(copyName, existing.GameId, existing.OriginalText, existing.DecodedJson, existing.FieldCount);
        return true;
    }

    public void DeleteConfigProfile(long id)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "DELETE FROM config_profiles WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public UserSettings LoadSettings()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT value_json FROM app_settings WHERE key = 'user_settings';";
        object? raw = cmd.ExecuteScalar();
        if (raw is not string json || string.IsNullOrWhiteSpace(json))
            return new UserSettings();

        try
        {
            return JsonSerializer.Deserialize<UserSettings>(json) ?? new UserSettings();
        }
        catch
        {
            return new UserSettings();
        }
    }

    public void SaveSettings(UserSettings settings)
    {
        string json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO app_settings (key, value_json, updated_at_utc)
            VALUES ('user_settings', $json, $now)
            ON CONFLICT(key) DO UPDATE SET
                value_json = excluded.value_json,
                updated_at_utc = excluded.updated_at_utc;
        """;
        cmd.Parameters.AddWithValue("$json", json);
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public OverlayConfiguration LoadOverlayConfig()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "SELECT value_json FROM app_settings WHERE key = 'overlay_config';";
        object? raw = cmd.ExecuteScalar();
        if (raw is not string json || string.IsNullOrWhiteSpace(json))
            return new OverlayConfiguration();

        try
        {
            return JsonSerializer.Deserialize<OverlayConfiguration>(json) ?? new OverlayConfiguration();
        }
        catch
        {
            return new OverlayConfiguration();
        }
    }

    public void SaveOverlayConfig(OverlayConfiguration config)
    {
        string json = JsonSerializer.Serialize(config, new JsonSerializerOptions { WriteIndented = true });
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO app_settings (key, value_json, updated_at_utc)
            VALUES ('overlay_config', $json, $now)
            ON CONFLICT(key) DO UPDATE SET
                value_json = excluded.value_json,
                updated_at_utc = excluded.updated_at_utc;
        """;
        cmd.Parameters.AddWithValue("$json", json);
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }

    public List<CrosshairPreset> GetCrosshairPresets()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, name, description, is_builtin, crosshair_json, updated_at_utc
            FROM crosshair_presets
            ORDER BY is_builtin DESC, name COLLATE NOCASE ASC;
        """;
        var list = new List<CrosshairPreset>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            CrosshairSettings ch;
            try
            {
                ch = JsonSerializer.Deserialize<CrosshairSettings>(reader.GetString(4)) ?? new CrosshairSettings();
            }
            catch
            {
                ch = new CrosshairSettings();
            }

            list.Add(new CrosshairPreset
            {
                Id = reader.GetString(0),
                Name = reader.GetString(1),
                Description = reader.GetString(2),
                IsBuiltIn = reader.GetInt32(3) != 0,
                Crosshair = ch,
                UpdatedAtUtc = reader.GetString(5)
            });
        }
        return list;
    }

    public void SaveCrosshairPreset(CrosshairPreset preset)
    {
        string id = string.IsNullOrWhiteSpace(preset.Id) ? $"preset_{Guid.NewGuid():N}"[..16] : preset.Id;
        string now = DateTime.UtcNow.ToString("O");
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO crosshair_presets (id, name, description, is_builtin, crosshair_json, updated_at_utc)
            VALUES ($id, $name, $desc, $builtin, $json, $now)
            ON CONFLICT(id) DO UPDATE SET
                name = excluded.name,
                description = excluded.description,
                crosshair_json = excluded.crosshair_json,
                updated_at_utc = excluded.updated_at_utc;
        """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$name", preset.Name.Trim());
        cmd.Parameters.AddWithValue("$desc", preset.Description);
        cmd.Parameters.AddWithValue("$builtin", preset.IsBuiltIn ? 1 : 0);
        cmd.Parameters.AddWithValue("$json", JsonSerializer.Serialize(preset.Crosshair));
        cmd.Parameters.AddWithValue("$now", now);
        cmd.ExecuteNonQuery();
    }

    public bool DeleteCrosshairPreset(string id)
    {
        using var check = _connection.CreateCommand();
        check.CommandText = "SELECT is_builtin FROM crosshair_presets WHERE id = $id;";
        check.Parameters.AddWithValue("$id", id);
        object? val = check.ExecuteScalar();
        if (val is null || Convert.ToInt32(val) != 0)
            return false;

        using var clearRef = _connection.CreateCommand();
        clearRef.CommandText = "UPDATE overlay_game_profiles SET assigned_preset_id = default_preset_id WHERE assigned_preset_id = $id;";
        clearRef.Parameters.AddWithValue("$id", id);
        clearRef.ExecuteNonQuery();

        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "DELETE FROM crosshair_presets WHERE id = $id AND is_builtin = 0;";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    public List<GameOverlayProfile> GetGameOverlayProfiles()
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, display_name, process_names_json, title_hints_json, executable_path,
                   compatibility, compatibility_note, assigned_preset_id, custom_crosshair_json,
                   overlay_enabled, is_builtin, default_preset_id, updated_at_utc
            FROM overlay_game_profiles
            ORDER BY is_builtin DESC, display_name COLLATE NOCASE ASC;
        """;

        var list = new List<GameOverlayProfile>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            string[] procs = SafeDeserializeStringArray(reader.GetString(2));
            string[] hints = SafeDeserializeStringArray(reader.GetString(3));
            CrosshairSettings? custom = null;
            if (!reader.IsDBNull(8))
            {
                try { custom = JsonSerializer.Deserialize<CrosshairSettings>(reader.GetString(8)); } catch { }
            }

            int compatRaw = reader.GetInt32(5);
            var compat = Enum.IsDefined(typeof(OverlayCompatibility), compatRaw)
                ? (OverlayCompatibility)compatRaw
                : OverlayCompatibility.Limited;

            list.Add(new GameOverlayProfile
            {
                Id = reader.GetString(0),
                DisplayName = reader.GetString(1),
                ProcessNames = procs,
                WindowTitleHints = hints,
                ExecutablePath = reader.GetString(4),
                Compatibility = compat,
                CompatibilityNote = reader.GetString(6),
                AssignedPresetId = reader.IsDBNull(7) ? null : reader.GetString(7),
                CustomCrosshair = custom,
                OverlayEnabledForGame = reader.GetInt32(9) != 0 && compat != OverlayCompatibility.Blocked,
                IsBuiltIn = reader.GetInt32(10) != 0,
                DefaultPresetId = reader.IsDBNull(11) ? null : reader.GetString(11),
                UpdatedAtUtc = reader.GetString(12)
            });
        }
        return list;
    }

    public void SaveGameOverlayProfile(GameOverlayProfile profile)
    {
        string id = string.IsNullOrWhiteSpace(profile.Id) ? $"game_{Guid.NewGuid():N}"[..16] : profile.Id;
        string now = DateTime.UtcNow.ToString("O");
        bool effectiveEnabled = profile.OverlayEnabledForGame && profile.Compatibility != OverlayCompatibility.Blocked;

        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO overlay_game_profiles (
                id, display_name, process_names_json, title_hints_json, executable_path,
                compatibility, compatibility_note, assigned_preset_id, custom_crosshair_json,
                overlay_enabled, is_builtin, default_preset_id, updated_at_utc
            ) VALUES (
                $id, $name, $procs, $hints, $exe,
                $compat, $note, $presetId, $customJson,
                $enabled, $builtin, $defaultPreset, $now
            )
            ON CONFLICT(id) DO UPDATE SET
                display_name = excluded.display_name,
                process_names_json = excluded.process_names_json,
                title_hints_json = excluded.title_hints_json,
                executable_path = excluded.executable_path,
                compatibility = excluded.compatibility,
                compatibility_note = excluded.compatibility_note,
                assigned_preset_id = excluded.assigned_preset_id,
                custom_crosshair_json = excluded.custom_crosshair_json,
                overlay_enabled = excluded.overlay_enabled,
                updated_at_utc = excluded.updated_at_utc;
        """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$name", profile.DisplayName.Trim());
        cmd.Parameters.AddWithValue("$procs", JsonSerializer.Serialize(profile.ProcessNames));
        cmd.Parameters.AddWithValue("$hints", JsonSerializer.Serialize(profile.WindowTitleHints));
        cmd.Parameters.AddWithValue("$exe", profile.ExecutablePath ?? string.Empty);
        cmd.Parameters.AddWithValue("$compat", (int)profile.Compatibility);
        cmd.Parameters.AddWithValue("$note", profile.CompatibilityNote ?? string.Empty);
        cmd.Parameters.AddWithValue("$presetId", (object?)profile.AssignedPresetId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$customJson", profile.CustomCrosshair is null ? DBNull.Value : JsonSerializer.Serialize(profile.CustomCrosshair));
        cmd.Parameters.AddWithValue("$enabled", effectiveEnabled ? 1 : 0);
        cmd.Parameters.AddWithValue("$builtin", profile.IsBuiltIn ? 1 : 0);
        cmd.Parameters.AddWithValue("$defaultPreset", (object?)profile.DefaultPresetId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.ExecuteNonQuery();
    }

    public bool ResetGameOverlayProfile(string gameId)
    {
        var builtIn = DefaultOverlayCatalog.BuiltInGames.FirstOrDefault(g => g.Id == gameId);
        if (builtIn is not null)
        {
            SaveGameOverlayProfile(builtIn);
            return true;
        }

        using var cmd = _connection.CreateCommand();
        cmd.CommandText = """
            UPDATE overlay_game_profiles
            SET assigned_preset_id = default_preset_id,
                custom_crosshair_json = NULL,
                overlay_enabled = CASE WHEN compatibility = 2 THEN 0 ELSE 1 END,
                updated_at_utc = $now
            WHERE id = $id;
        """;
        cmd.Parameters.AddWithValue("$id", gameId);
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        return cmd.ExecuteNonQuery() > 0;
    }

    public bool DeleteGameOverlayProfile(string gameId)
    {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = "DELETE FROM overlay_game_profiles WHERE id = $id AND is_builtin = 0;";
        cmd.Parameters.AddWithValue("$id", gameId);
        return cmd.ExecuteNonQuery() > 0;
    }

    private static string[] SafeDeserializeStringArray(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<string[]>(json) ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static TrainingSessionRecord ReadSessionRow(SqliteDataReader r) =>
        new(
            r.GetInt64(0),
            r.GetString(1),
            r.GetString(2),
            r.GetString(3),
            r.GetInt32(4),
            r.GetInt32(5),
            r.GetInt32(6),
            r.GetInt32(7),
            r.GetDouble(8),
            r.GetDouble(9),
            r.GetDouble(10),
            r.GetDouble(11),
            r.GetString(12),
            r.GetInt32(13),
            r.GetInt32(14),
            r.GetInt32(15),
            r.GetString(16),
            r.IsDBNull(17) ? "Verified" : r.GetString(17),
            r.IsDBNull(18) ? "Ranked" : r.GetString(18));

    public void Dispose() => _connection.Dispose();
}
