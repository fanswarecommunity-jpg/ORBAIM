export type NavSection =
  | 'home'
  | 'play'
  | 'training'
  | 'config-lab'
  | 'statistics'
  | 'leaderboards'
  | 'settings';

export interface CrosshairSettings {
  enabled: boolean;
  dotEnabled: boolean;
  dotSize: number;
  dotColor: string;
  barsEnabled: boolean;
  barLength: number;
  barThickness: number;
  barGap: number;
  barColor: string;
  circleEnabled: boolean;
  circleSize: number;
  outlineEnabled: boolean;
  hitmarkerEnabled: boolean;
}

export interface UserSettings {
  sensitivity: number;
  dpi: number;
  fov: number;
  fpsLimit: number;
  vsync: boolean;
  displayMode: 'Fullscreen' | 'Borderless Windowed' | 'Windowed';
  resolution: string;
  graphicsQuality: 'Low' | 'Medium' | 'High';
  masterVolume: number;
  accentPreset: 'Indigo' | 'Blue' | 'Violet';
  crosshair: CrosshairSettings;
}

export interface TrainingSessionRow {
  id: number;
  scenario_id: string;
  scenario_name: string;
  difficulty: string;
  score: number;
  hits: number;
  misses: number;
  targets_destroyed: number;
  accuracy_percent: number;
  avg_reaction_ms: number;
  hits_per_minute: number;
  duration_seconds: number;
  created_at: string;
}

export interface ScenarioBestRow {
  scenario_id: string;
  scenario_name: string;
  best_score: number;
  best_accuracy: number;
  fastest_reaction_ms: number | null;
  total_runs: number;
}

export interface SavedProfileRow {
  id: number;
  name: string;
  game_id: string;
  original_text: string;
  decoded_json: string;
  field_count: number;
  created_at: string;
  updated_at: string;
}
