import express from 'express';
import fs from 'node:fs';
import path from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import JSZip from 'jszip';
import { createServer as createViteServer } from 'vite';

const PORT = 3000;
const DATA_DIR = path.resolve(process.cwd(), 'data');
const DB_PATH = path.join(DATA_DIR, 'orbaim.db');
const FIXTURE_PATH = path.resolve(
  process.cwd(),
  'public/assets/aistudio/configuraci_n__se_tiene_que_desifrar__d887d652.txt'
);
const CSHARP_ROOT = path.resolve(process.cwd(), 'ORBAIM');

fs.mkdirSync(DATA_DIR, { recursive: true });
const db = new DatabaseSync(DB_PATH);

db.exec(`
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
    created_at TEXT NOT NULL
  );

  CREATE TABLE IF NOT EXISTS config_profiles (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    name TEXT NOT NULL UNIQUE,
    game_id TEXT NOT NULL,
    original_text TEXT NOT NULL,
    decoded_json TEXT NOT NULL,
    field_count INTEGER NOT NULL,
    created_at TEXT NOT NULL,
    updated_at TEXT NOT NULL
  );

  CREATE TABLE IF NOT EXISTS app_settings (
    key TEXT PRIMARY KEY,
    value_json TEXT NOT NULL,
    updated_at TEXT NOT NULL
  );
`);

const DEFAULT_SETTINGS = {
  sensitivity: 0.95,
  dpi: 800,
  fov: 103,
  fpsLimit: 240,
  vsync: false,
  displayMode: 'Borderless Windowed',
  resolution: '1920x1080',
  graphicsQuality: 'High',
  masterVolume: 0.65,
  accentPreset: 'Indigo',
  crosshair: {
    enabled: true,
    dotEnabled: true,
    dotSize: 3,
    dotColor: '#FFFFFF',
    barsEnabled: true,
    barLength: 7,
    barThickness: 2,
    barGap: 4,
    barColor: '#818CF8',
    circleEnabled: false,
    circleSize: 16,
    outlineEnabled: true,
    hitmarkerEnabled: true,
  },
};

function addFolderToZip(zip: JSZip, folderPath: string, zipBase: string) {
  const entries = fs.readdirSync(folderPath, { withFileTypes: true });
  for (const entry of entries) {
    if (entry.name === 'bin' || entry.name === 'obj' || entry.name === 'Build') continue;
    const full = path.join(folderPath, entry.name);
    const rel = zipBase ? `${zipBase}/${entry.name}` : entry.name;
    if (entry.isDirectory()) {
      addFolderToZip(zip, full, rel);
    } else {
      zip.file(rel, fs.readFileSync(full));
    }
  }
}

async function startServer() {
  const app = express();
  app.use(express.json({ limit: '5mb' }));

  app.get('/api/health', (_req, res) => {
    res.json({ ok: true, db: 'sqlite', timestamp: new Date().toISOString() });
  });

  app.get('/api/fixtures/roblox-rivals', (_req, res) => {
    if (!fs.existsSync(FIXTURE_PATH)) {
      res.status(404).json({ error: 'Fixture file not found.' });
      return;
    }
    const rawText = fs.readFileSync(FIXTURE_PATH, 'utf8');
    res.json({
      fileName: 'configuraci_n__se_tiene_que_desifrar__d887d652.txt',
      byteLength: Buffer.byteLength(rawText, 'utf8'),
      rawText,
    });
  });

  app.get('/api/csharp-bundle', async (_req, res) => {
    if (!fs.existsSync(CSHARP_ROOT)) {
      res.status(404).json({ error: 'C# project directory not found.' });
      return;
    }
    const zip = new JSZip();
    addFolderToZip(zip, CSHARP_ROOT, 'ORBAIM');
    const buffer = await zip.generateAsync({ type: 'nodebuffer', compression: 'DEFLATE' });
    res.setHeader('Content-Type', 'application/zip');
    res.setHeader('Content-Disposition', 'attachment; filename="ORBAIM-DotNet10-Source.zip"');
    res.send(buffer);
  });

  app.get('/api/sessions', (req, res) => {
    const scenarioId = typeof req.query.scenarioId === 'string' ? req.query.scenarioId : null;
    const rows = scenarioId
      ? db
          .prepare('SELECT * FROM training_sessions WHERE scenario_id = ? ORDER BY id DESC LIMIT 200')
          .all(scenarioId)
      : db.prepare('SELECT * FROM training_sessions ORDER BY id DESC LIMIT 200').all();
    res.json({ sessions: rows });
  });

  app.post('/api/sessions', (req, res) => {
    const body = req.body ?? {};
    const scenarioId = String(body.scenarioId ?? '').trim();
    const scenarioName = String(body.scenarioName ?? '').trim();
    const difficulty = String(body.difficulty ?? 'Standard').trim();
    const score = Number(body.score ?? 0);
    const hits = Number(body.hits ?? 0);
    const misses = Number(body.misses ?? 0);
    const targetsDestroyed = Number(body.targetsDestroyed ?? 0);
    const accuracyPercent = Number(body.accuracyPercent ?? 0);
    const avgReactionMs = Number(body.avgReactionMs ?? 0);
    const hitsPerMinute = Number(body.hitsPerMinute ?? 0);
    const durationSeconds = Number(body.durationSeconds ?? 0);

    if (!scenarioId || !scenarioName) {
      res.status(400).json({ error: 'scenarioId and scenarioName are required.' });
      return;
    }

    const bestRow = db
      .prepare('SELECT COALESCE(MAX(score), 0) AS best FROM training_sessions WHERE scenario_id = ?')
      .get(scenarioId) as { best: number };
    const isPersonalBest = score > Number(bestRow?.best ?? 0) && score > 0;
    const createdAt = new Date().toISOString();

    const result = db
      .prepare(
        `INSERT INTO training_sessions (
          scenario_id, scenario_name, difficulty, score, hits, misses,
          targets_destroyed, accuracy_percent, avg_reaction_ms, hits_per_minute,
          duration_seconds, created_at
        ) VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`
      )
      .run(
        scenarioId,
        scenarioName,
        difficulty,
        Math.round(score),
        Math.round(hits),
        Math.round(misses),
        Math.round(targetsDestroyed),
        Math.round(accuracyPercent * 100) / 100,
        Math.round(avgReactionMs * 10) / 10,
        Math.round(hitsPerMinute * 10) / 10,
        Math.round(durationSeconds * 10) / 10,
        createdAt
      );

    res.status(201).json({
      id: Number(result.lastInsertRowid),
      isPersonalBest,
      createdAt,
    });
  });

  app.get('/api/leaderboards', (req, res) => {
    const scenarioId = typeof req.query.scenarioId === 'string' ? req.query.scenarioId : null;
    const topRuns = scenarioId && scenarioId !== 'ALL'
      ? db
          .prepare(
            'SELECT * FROM training_sessions WHERE scenario_id = ? ORDER BY score DESC, accuracy_percent DESC LIMIT 50'
          )
          .all(scenarioId)
      : db
          .prepare('SELECT * FROM training_sessions ORDER BY score DESC, accuracy_percent DESC LIMIT 50')
          .all();

    const scenarioBests = db
      .prepare(
        `SELECT scenario_id, scenario_name, MAX(score) AS best_score,
                MAX(accuracy_percent) AS best_accuracy,
                MIN(CASE WHEN avg_reaction_ms > 0 THEN avg_reaction_ms END) AS fastest_reaction_ms,
                COUNT(*) AS total_runs
         FROM training_sessions
         GROUP BY scenario_id, scenario_name
         ORDER BY best_score DESC`
      )
      .all();

    res.json({ topRuns, scenarioBests });
  });

  app.get('/api/profiles', (_req, res) => {
    const profiles = db
      .prepare('SELECT id, name, game_id, original_text, decoded_json, field_count, created_at, updated_at FROM config_profiles ORDER BY updated_at DESC')
      .all();
    res.json({ profiles });
  });

  app.post('/api/profiles', (req, res) => {
    const { name, gameId, originalText, decodedJson, fieldCount, confirmOverwrite } = req.body ?? {};
    const cleanName = String(name ?? '').trim();
    if (!cleanName || typeof originalText !== 'string' || typeof decodedJson !== 'string') {
      res.status(400).json({ error: 'name, originalText, and decodedJson are required.' });
      return;
    }

    const existing = db.prepare('SELECT id FROM config_profiles WHERE name = ?').get(cleanName) as
      | { id: number }
      | undefined;

    if (existing && !confirmOverwrite) {
      res.status(409).json({
        error: 'Profile name already exists. Explicit overwrite confirmation is required.',
        requiresOverwriteConfirmation: true,
      });
      return;
    }

    const now = new Date().toISOString();
    if (existing) {
      db.prepare(
        `UPDATE config_profiles SET game_id = ?, original_text = ?, decoded_json = ?, field_count = ?, updated_at = ? WHERE id = ?`
      ).run(String(gameId ?? 'roblox-rivals'), originalText, decodedJson, Number(fieldCount ?? 0), now, existing.id);
      res.json({ id: existing.id, name: cleanName, overwritten: true, updatedAt: now });
    } else {
      const info = db
        .prepare(
          `INSERT INTO config_profiles (name, game_id, original_text, decoded_json, field_count, created_at, updated_at)
           VALUES (?, ?, ?, ?, ?, ?, ?)`
        )
        .run(
          cleanName,
          String(gameId ?? 'roblox-rivals'),
          originalText,
          decodedJson,
          Number(fieldCount ?? 0),
          now,
          now
        );
      res.status(201).json({ id: Number(info.lastInsertRowid), name: cleanName, overwritten: false, updatedAt: now });
    }
  });

  app.patch('/api/profiles/:id', (req, res) => {
    const id = Number(req.params.id);
    const cleanName = String(req.body?.name ?? '').trim();
    if (!cleanName) {
      res.status(400).json({ error: 'New profile name is required.' });
      return;
    }
    const conflict = db.prepare('SELECT id FROM config_profiles WHERE name = ? AND id != ?').get(cleanName, id);
    if (conflict) {
      res.status(409).json({ error: 'Another profile already uses that name.' });
      return;
    }
    const now = new Date().toISOString();
    db.prepare('UPDATE config_profiles SET name = ?, updated_at = ? WHERE id = ?').run(cleanName, now, id);
    res.json({ id, name: cleanName, updatedAt: now });
  });

  app.post('/api/profiles/:id/duplicate', (req, res) => {
    const id = Number(req.params.id);
    const source = db.prepare('SELECT * FROM config_profiles WHERE id = ?').get(id) as
      | { name: string; game_id: string; original_text: string; decoded_json: string; field_count: number }
      | undefined;
    if (!source) {
      res.status(404).json({ error: 'Profile not found.' });
      return;
    }
    let copyName = `${source.name} (Copy)`;
    let suffix = 2;
    while (db.prepare('SELECT id FROM config_profiles WHERE name = ?').get(copyName)) {
      copyName = `${source.name} (Copy ${suffix++})`;
    }
    const now = new Date().toISOString();
    const info = db
      .prepare(
        `INSERT INTO config_profiles (name, game_id, original_text, decoded_json, field_count, created_at, updated_at)
         VALUES (?, ?, ?, ?, ?, ?, ?)`
      )
      .run(copyName, source.game_id, source.original_text, source.decoded_json, source.field_count, now, now);
    res.status(201).json({ id: Number(info.lastInsertRowid), name: copyName });
  });

  app.delete('/api/profiles/:id', (req, res) => {
    const id = Number(req.params.id);
    db.prepare('DELETE FROM config_profiles WHERE id = ?').run(id);
    res.json({ deleted: true });
  });

  app.get('/api/settings', (_req, res) => {
    const row = db.prepare("SELECT value_json FROM app_settings WHERE key = 'user_settings'").get() as
      | { value_json: string }
      | undefined;
    if (!row) {
      res.json({ settings: DEFAULT_SETTINGS });
      return;
    }
    try {
      res.json({ settings: { ...DEFAULT_SETTINGS, ...JSON.parse(row.value_json) } });
    } catch {
      res.json({ settings: DEFAULT_SETTINGS });
    }
  });

  app.put('/api/settings', (req, res) => {
    const merged = { ...DEFAULT_SETTINGS, ...(req.body ?? {}) };
    const now = new Date().toISOString();
    db.prepare(
      `INSERT INTO app_settings (key, value_json, updated_at) VALUES ('user_settings', ?, ?)
       ON CONFLICT(key) DO UPDATE SET value_json = excluded.value_json, updated_at = excluded.updated_at`
    ).run(JSON.stringify(merged), now);
    res.json({ settings: merged, updatedAt: now });
  });

  if (process.env.NODE_ENV !== 'production') {
    const vite = await createViteServer({
      server: { middlewareMode: true },
      appType: 'spa',
    });
    app.use(vite.middlewares);
  } else {
    const distDir = path.resolve(process.cwd(), 'dist');
    app.use(express.static(distDir));
    app.get('*', (_req, res) => {
      res.sendFile(path.join(distDir, 'index.html'));
    });
  }

  app.listen(PORT, '0.0.0.0', () => {
    console.log(`ORBAIM server listening on http://localhost:${PORT}`);
  });
}

startServer();
