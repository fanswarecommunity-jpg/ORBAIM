import { useCallback, useEffect, useState } from 'react';
import {
  BarChart3,
  Crosshair,
  FileCode2,
  Home,
  Play,
  Settings,
  Trophy,
} from 'lucide-react';
import { ConfigurationLabView } from './components/ConfigurationLabView';
import { HomeView } from './components/HomeView';
import { LeaderboardsView } from './components/LeaderboardsView';
import { PlayView } from './components/PlayView';
import { SettingsView } from './components/SettingsView';
import { StatisticsView } from './components/StatisticsView';
import { TrainingView } from './components/TrainingView';
import type { ArenaCompleteSnapshot } from './components/AimArena3D';
import { soundEngine } from './lib/audio/soundEngine';
import { SCENARIO_PRESETS, type ScenarioConfig } from './lib/training/scenarios';
import type {
  NavSection,
  SavedProfileRow,
  ScenarioBestRow,
  TrainingSessionRow,
  UserSettings,
} from './types/app';

const DEFAULT_SETTINGS: UserSettings = {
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

export default function App() {
  const autostartParam =
    typeof window !== 'undefined' && new URLSearchParams(window.location.search).get('autostart') === '1';

  const [activeNav, setActiveNav] = useState<NavSection>(autostartParam ? 'play' : 'home');
  const [selectedScenario, setSelectedScenario] = useState<ScenarioConfig>(SCENARIO_PRESETS[0]);
  const [settings, setSettings] = useState<UserSettings>(DEFAULT_SETTINGS);
  const [sessions, setSessions] = useState<TrainingSessionRow[]>([]);
  const [topRuns, setTopRuns] = useState<TrainingSessionRow[]>([]);
  const [scenarioBests, setScenarioBests] = useState<ScenarioBestRow[]>([]);
  const [profiles, setProfiles] = useState<SavedProfileRow[]>([]);

  const refreshData = useCallback(async () => {
    try {
      const [sessRes, lbRes, profRes, setRes] = await Promise.all([
        fetch('/api/sessions'),
        fetch('/api/leaderboards'),
        fetch('/api/profiles'),
        fetch('/api/settings'),
      ]);

      if (sessRes.ok) {
        const d = await sessRes.json();
        setSessions(d.sessions ?? []);
      }
      if (lbRes.ok) {
        const d = await lbRes.json();
        setTopRuns(d.topRuns ?? []);
        setScenarioBests(d.scenarioBests ?? []);
      }
      if (profRes.ok) {
        const d = await profRes.json();
        setProfiles(d.profiles ?? []);
      }
      if (setRes.ok) {
        const d = await setRes.json();
        if (d.settings) {
          setSettings(d.settings);
          soundEngine.setVolume(d.settings.masterVolume ?? 0.65);
        }
      }
    } catch {
      // Backend reachable check silent fallback
    }
  }, []);

  useEffect(() => {
    void refreshData();
  }, [refreshData]);

  const handleLaunchScenario = useCallback((scenario: ScenarioConfig) => {
    setSelectedScenario(scenario);
    setActiveNav('play');
  }, []);

  const handleSaveSession = useCallback(
    async (snapshot: ArenaCompleteSnapshot) => {
      const res = await fetch('/api/sessions', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(snapshot),
      });
      const data = res.ok ? await res.json() : { isPersonalBest: false };
      await refreshData();
      return { isPersonalBest: Boolean(data.isPersonalBest) };
    },
    [refreshData]
  );

  const handleSaveSettings = useCallback(async (next: UserSettings) => {
    setSettings(next);
    soundEngine.setVolume(next.masterVolume);
    await fetch('/api/settings', {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(next),
    });
  }, []);

  const navItems: { id: NavSection; label: string; icon: typeof Home }[] = [
    { id: 'home', label: 'Home', icon: Home },
    { id: 'play', label: 'Play', icon: Play },
    { id: 'training', label: 'Training', icon: Crosshair },
    { id: 'config-lab', label: 'Configuration Lab', icon: FileCode2 },
    { id: 'statistics', label: 'Statistics', icon: BarChart3 },
    { id: 'leaderboards', label: 'Leaderboards', icon: Trophy },
    { id: 'settings', label: 'Settings', icon: Settings },
  ];

  const activeLabel = navItems.find((n) => n.id === activeNav)?.label ?? 'Home';

  return (
    <div className="min-h-screen flex bg-[#080A0F] text-[#F1F5F9]">
      {/* Left Sidebar Navigation */}
      <aside className="w-60 shrink-0 border-r border-slate-800/80 bg-[#0B0E15] flex flex-col justify-between p-4">
        <div className="space-y-6">
          <div className="px-2 pt-1">
            <span className="font-display text-xl font-bold tracking-tight text-white whitespace-nowrap">
              ORBAIM
            </span>
          </div>

          <nav aria-label="Primary Navigation" className="space-y-1">
            {navItems.map((item) => {
              const Icon = item.icon;
              const isActive = activeNav === item.id;
              return (
                <button
                  key={item.id}
                  type="button"
                  onClick={() => setActiveNav(item.id)}
                  className={`w-full flex items-center gap-3 px-3 py-2.5 rounded-lg text-sm font-medium transition-colors whitespace-nowrap shrink-0 cursor-pointer ${
                    isActive
                      ? 'bg-indigo-600/20 text-indigo-300'
                      : 'text-slate-400 hover:text-slate-100 hover:bg-[#121722]'
                  }`}
                >
                  <Icon className="w-4 h-4 shrink-0" />
                  <span>{item.label}</span>
                </button>
              );
            })}
          </nav>
        </div>

        <div className="border-t border-slate-800/80 pt-4 px-2 space-y-1 text-xs text-slate-400">
          <div className="text-slate-300 font-medium truncate">{selectedScenario.name}</div>
          <div className="font-mono tabular-nums text-[11px] text-slate-500">
            FOV {settings.fov}° · Sens {settings.sensitivity}
          </div>
        </div>
      </aside>

      {/* Main Content Area */}
      <div className="flex-1 min-w-0 flex flex-col">
        <header className="h-14 border-b border-slate-800/80 px-6 flex items-center justify-between gap-6 bg-[#080A0F]">
          <div className="text-sm text-slate-400">
            ORBAIM <span className="mx-1.5 text-slate-600">/</span>{' '}
            <span className="text-slate-100 font-medium">{activeLabel}</span>
          </div>

          <button
            type="button"
            onClick={() => handleLaunchScenario(selectedScenario)}
            className="inline-flex items-center gap-2 px-4 py-1.5 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-xs font-medium text-white transition-colors whitespace-nowrap shrink-0 cursor-pointer"
          >
            <Play className="w-3.5 h-3.5" />
            Play {selectedScenario.name}
          </button>
        </header>

        <main className="flex-1 p-6 max-w-[1440px] w-full mx-auto">
          {activeNav === 'home' && (
            <HomeView
              sessions={sessions}
              profiles={profiles}
              onNavigate={setActiveNav}
              onLaunchScenario={handleLaunchScenario}
            />
          )}
          {activeNav === 'play' && (
            <PlayView
              scenario={selectedScenario}
              settings={settings}
              autostart={autostartParam}
              onSaveSession={handleSaveSession}
              onExitToTraining={() => setActiveNav('training')}
            />
          )}
          {activeNav === 'training' && (
            <TrainingView
              selectedScenario={selectedScenario}
              scenarioBests={scenarioBests}
              onSelectScenario={setSelectedScenario}
              onLaunchScenario={handleLaunchScenario}
            />
          )}
          {activeNav === 'config-lab' && (
            <ConfigurationLabView
              profiles={profiles}
              onProfilesChanged={refreshData}
            />
          )}
          {activeNav === 'statistics' && (
            <StatisticsView
              sessions={sessions}
              onLaunchDefault={handleLaunchScenario}
            />
          )}
          {activeNav === 'leaderboards' && (
            <LeaderboardsView topRuns={topRuns} scenarioBests={scenarioBests} />
          )}
          {activeNav === 'settings' && (
            <SettingsView settings={settings} onSaveSettings={handleSaveSettings} />
          )}
        </main>
      </div>
    </div>
  );
}
