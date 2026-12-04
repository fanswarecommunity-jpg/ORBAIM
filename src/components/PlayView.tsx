import { useCallback, useEffect, useState } from 'react';
import { Pause, Play, RotateCcw, CheckCircle2, Trophy, ArrowLeft } from 'lucide-react';
import { AimArena3D, type ArenaCompleteSnapshot, type LiveArenaTelemetry } from './AimArena3D';
import { CrosshairSvg } from './CrosshairSvg';
import type { ScenarioConfig } from '../lib/training/scenarios';
import type { UserSettings } from '../types/app';

interface PlayViewProps {
  scenario: ScenarioConfig;
  settings: UserSettings;
  autostart?: boolean;
  onSaveSession: (snapshot: ArenaCompleteSnapshot) => Promise<{ isPersonalBest: boolean }>;
  onExitToTraining: () => void;
}

export function PlayView({
  scenario,
  settings,
  autostart = false,
  onSaveSession,
  onExitToTraining,
}: PlayViewProps) {
  const [phase, setPhase] = useState<'ready' | 'playing' | 'paused' | 'results'>(
    autostart ? 'playing' : 'ready'
  );
  const [runToken, setRunToken] = useState(1);
  const [pointerLocked, setPointerLocked] = useState(false);
  const [isPersonalBest, setIsPersonalBest] = useState(false);
  const [savedSnapshot, setSavedSnapshot] = useState<ArenaCompleteSnapshot | null>(null);
  const [telemetry, setTelemetry] = useState<LiveArenaTelemetry>({
    score: 0,
    hits: 0,
    misses: 0,
    targetsDestroyed: 0,
    accuracyPercent: 100,
    avgReactionMs: 0,
    hitsPerMinute: 0,
    timeRemaining: scenario.durationSeconds,
    elapsedSeconds: 0,
    fps: 0,
    frameTimeMs: 0,
    pointerLocked: false,
    hitmarkerActive: false,
  });

  useEffect(() => {
    const mapped =
      phase === 'ready'
        ? 'title'
        : phase === 'playing'
          ? 'playing'
          : phase === 'paused'
            ? 'paused'
            : 'gameover';
    document.body.dataset.state = mapped;
    return () => {
      delete document.body.dataset.state;
    };
  }, [phase]);

  const handleStart = useCallback(() => {
    if (document.activeElement instanceof HTMLElement) {
      document.activeElement.blur();
    }
    setSavedSnapshot(null);
    setIsPersonalBest(false);
    setRunToken((n) => n + 1);
    setPhase('playing');
  }, []);

  const handleRestart = useCallback(() => {
    if (document.activeElement instanceof HTMLElement) {
      document.activeElement.blur();
    }
    setSavedSnapshot(null);
    setIsPersonalBest(false);
    setRunToken((n) => n + 1);
    setPhase('playing');
  }, []);

  const handleTogglePause = useCallback(() => {
    setPhase((prev) => {
      if (prev === 'playing') {
        if (document.pointerLockElement) document.exitPointerLock?.();
        return 'paused';
      }
      if (prev === 'paused') return 'playing';
      return prev;
    });
  }, []);

  const finalizeAndSave = useCallback(
    async (snapshot: ArenaCompleteSnapshot) => {
      if (document.pointerLockElement) document.exitPointerLock?.();
      setSavedSnapshot(snapshot);
      setPhase('results');
      const res = await onSaveSession(snapshot);
      setIsPersonalBest(res.isPersonalBest);
    },
    [onSaveSession]
  );

  const handleFinishEarly = useCallback(() => {
    const snap: ArenaCompleteSnapshot = {
      scenarioId: scenario.id,
      scenarioName: scenario.name,
      difficulty: scenario.difficulty,
      score: telemetry.score,
      hits: telemetry.hits,
      misses: telemetry.misses,
      targetsDestroyed: telemetry.targetsDestroyed,
      accuracyPercent: telemetry.accuracyPercent,
      avgReactionMs: telemetry.avgReactionMs,
      hitsPerMinute: telemetry.hitsPerMinute,
      durationSeconds: Math.max(1, telemetry.elapsedSeconds),
    };
    void finalizeAndSave(snap);
  }, [finalizeAndSave, scenario, telemetry]);

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape' || e.key === 'p' || e.key === 'P') {
        if (phase === 'playing' || phase === 'paused') {
          e.preventDefault();
          handleTogglePause();
        }
      } else if (e.key === 'r' || e.key === 'R') {
        if (phase === 'playing' || phase === 'paused') {
          e.preventDefault();
          handleRestart();
        }
      } else if ((e.key === 'Enter' || e.key === ' ') && phase === 'ready') {
        e.preventDefault();
        handleStart();
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [phase, handleTogglePause, handleRestart, handleStart]);

  return (
    <div className="relative w-full h-[calc(100vh-5.5rem)] min-h-[540px] rounded-xl overflow-hidden border border-slate-800 bg-[#080A0F]">
      {/* Isolated 3D Canvas Container */}
      <AimArena3D
        scenario={scenario}
        isPlaying={phase === 'playing'}
        isPaused={phase === 'paused'}
        runToken={runToken}
        fov={settings.fov}
        sensitivity={settings.sensitivity}
        graphicsQuality={settings.graphicsQuality}
        onTelemetry={setTelemetry}
        onComplete={(snap) => void finalizeAndSave(snap)}
        onPointerLockChange={setPointerLocked}
      />

      {/* Pointer-Pass-Through Perimeter HUD */}
      <div className="pointer-events-none absolute inset-0 flex flex-col justify-between p-4">
        {/* Top Perimeter Bar */}
        <div className="flex items-start justify-between gap-4">
          {/* Top-Left Score & Accuracy Cluster */}
          <div className="flex items-center gap-5 rounded-lg border border-slate-800/90 bg-[#0F131B]/90 px-4 py-2.5">
            <div>
              <div className="text-[11px] uppercase tracking-wider text-slate-400">Scenario</div>
              <div className="text-sm font-semibold text-slate-100">{scenario.name}</div>
            </div>
            <div className="h-7 w-px bg-slate-800" />
            <div>
              <div className="text-[11px] uppercase tracking-wider text-slate-400">Score</div>
              <div className="text-lg font-semibold font-mono tabular-nums text-indigo-300">
                {telemetry.score.toLocaleString()}
              </div>
            </div>
            <div>
              <div className="text-[11px] uppercase tracking-wider text-slate-400">Accuracy</div>
              <div className="text-lg font-semibold font-mono tabular-nums text-slate-100">
                {telemetry.accuracyPercent.toFixed(1)}%
              </div>
            </div>
            <div>
              <div className="text-[11px] uppercase tracking-wider text-slate-400">Reaction</div>
              <div className="text-lg font-semibold font-mono tabular-nums text-slate-100">
                {telemetry.avgReactionMs > 0 ? `${Math.round(telemetry.avgReactionMs)}ms` : '—'}
              </div>
            </div>
          </div>

          {/* Top-Center Countdown Timer */}
          <div className="rounded-lg border border-slate-800/90 bg-[#0F131B]/90 px-5 py-2 text-center">
            <div className="text-[11px] uppercase tracking-wider text-slate-400">Time</div>
            <div className="text-2xl font-semibold font-mono tabular-nums text-slate-100">
              {Math.ceil(telemetry.timeRemaining)}s
            </div>
          </div>

          {/* Top-Right FPS & Utility Actions */}
          <div className="pointer-events-auto flex items-center gap-2 rounded-lg border border-slate-800/90 bg-[#0F131B]/90 px-3 py-2">
            <div className="px-2 text-right">
              <div className="text-[11px] font-mono tabular-nums text-slate-200">
                {telemetry.fps} FPS
              </div>
              <div className="text-[11px] font-mono tabular-nums text-slate-400">
                {telemetry.frameTimeMs.toFixed(1)} ms
              </div>
            </div>
            <div className="h-7 w-px bg-slate-800" />
            <button
              type="button"
              tabIndex={-1}
              onClick={handleTogglePause}
              title="Pause (P / Esc)"
              aria-label="Pause session"
              className="p-2 rounded-md hover:bg-slate-800 text-slate-200 transition-colors cursor-pointer"
            >
              <Pause className="w-4 h-4" />
            </button>
            <button
              type="button"
              tabIndex={-1}
              onClick={handleRestart}
              title="Restart (R)"
              aria-label="Restart scenario"
              className="p-2 rounded-md hover:bg-slate-800 text-slate-200 transition-colors cursor-pointer"
            >
              <RotateCcw className="w-4 h-4" />
            </button>
            {phase === 'playing' && (
              <button
                type="button"
                tabIndex={-1}
                onClick={handleFinishEarly}
                className="px-3 py-1.5 rounded-md bg-indigo-600 hover:bg-indigo-500 text-xs font-medium text-white whitespace-nowrap shrink-0 cursor-pointer"
              >
                Finish & Save
              </button>
            )}
          </div>
        </div>

        {/* Bottom Subtle Status Line */}
        <div className="flex items-center justify-between text-xs text-slate-400 px-1">
          <div className="rounded-md bg-[#0F131B]/85 border border-slate-800/80 px-3 py-1.5 font-mono tabular-nums">
            Hits {telemetry.hits} · Misses {telemetry.misses} · Destroyed {telemetry.targetsDestroyed} ·{' '}
            {telemetry.hitsPerMinute} HPM
          </div>
          <div className="rounded-md bg-[#0F131B]/85 border border-slate-800/80 px-3 py-1.5">
            {pointerLocked
              ? 'Raw Pointer Lock Active · Press L or Esc to Unlock · R to Restart'
              : 'Click targets directly · Press L for FPS Pointer Lock · P to Pause'}
          </div>
        </div>
      </div>

      {/* Exact Center Crosshair */}
      {phase === 'playing' && (
        <div className="pointer-events-none absolute left-1/2 top-1/2 -translate-x-1/2 -translate-y-1/2">
          <CrosshairSvg
            config={settings.crosshair}
            hitmarkerActive={telemetry.hitmarkerActive}
            sizePx={64}
          />
        </div>
      )}

      {/* Pre-Start Overlay */}
      {phase === 'ready' && (
        <div className="absolute inset-0 flex items-center justify-center bg-[#080A0F]/80 p-6">
          <div className="w-full max-w-md rounded-xl border border-slate-800 bg-[#0F131B] p-6 space-y-5">
            <div className="space-y-1.5">
              <div className="text-xs text-indigo-400 font-medium">
                {scenario.category} · {scenario.difficulty}
              </div>
              <h2 className="text-2xl font-semibold text-slate-100">{scenario.name}</h2>
              <p className="text-xs text-slate-400 leading-relaxed">{scenario.description}</p>
            </div>

            <div className="grid grid-cols-3 gap-3 text-center">
              <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                <div className="text-[11px] text-slate-400">Duration</div>
                <div className="text-sm font-semibold font-mono tabular-nums text-slate-100 mt-0.5">
                  {scenario.durationSeconds}s
                </div>
              </div>
              <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                <div className="text-[11px] text-slate-400">Targets</div>
                <div className="text-sm font-semibold font-mono tabular-nums text-slate-100 mt-0.5">
                  {scenario.targetCount}
                </div>
              </div>
              <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                <div className="text-[11px] text-slate-400">FOV</div>
                <div className="text-sm font-semibold font-mono tabular-nums text-slate-100 mt-0.5">
                  {settings.fov}°
                </div>
              </div>
            </div>

            <div className="flex items-center gap-3">
              <button
                type="button"
                data-start="true"
                onClick={handleStart}
                className="flex-1 inline-flex items-center justify-center gap-2 py-2.5 px-4 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-sm font-medium text-white transition-colors cursor-pointer"
              >
                <Play className="w-4 h-4" />
                Start Drill
              </button>
              <button
                type="button"
                onClick={onExitToTraining}
                className="py-2.5 px-4 rounded-lg border border-slate-700 hover:border-slate-500 text-sm font-medium text-slate-300 transition-colors cursor-pointer"
              >
                Change
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Pause Modal */}
      {phase === 'paused' && (
        <div className="absolute inset-0 flex items-center justify-center bg-[#080A0F]/80 p-6">
          <div className="w-full max-w-sm rounded-xl border border-slate-800 bg-[#0F131B] p-6 space-y-5">
            <div>
              <h2 className="text-xl font-semibold text-slate-100">Session Paused</h2>
              <p className="text-xs text-slate-400 mt-1">{scenario.name}</p>
            </div>
            <div className="grid grid-cols-2 gap-3">
              <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                <div className="text-[11px] text-slate-400">Current Score</div>
                <div className="text-lg font-semibold font-mono tabular-nums text-indigo-300">
                  {telemetry.score.toLocaleString()}
                </div>
              </div>
              <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                <div className="text-[11px] text-slate-400">Accuracy</div>
                <div className="text-lg font-semibold font-mono tabular-nums text-slate-100">
                  {telemetry.accuracyPercent.toFixed(1)}%
                </div>
              </div>
            </div>
            <div className="flex flex-col gap-2">
              <button
                type="button"
                onClick={handleTogglePause}
                className="w-full py-2.5 px-4 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-sm font-medium text-white cursor-pointer"
              >
                Resume
              </button>
              <button
                type="button"
                onClick={handleFinishEarly}
                className="w-full py-2.5 px-4 rounded-lg border border-slate-700 bg-[#171C28] hover:border-indigo-500/60 text-sm font-medium text-slate-200 cursor-pointer"
              >
                Finish & Save Run
              </button>
              <button
                type="button"
                onClick={handleRestart}
                className="w-full py-2 px-4 rounded-lg border border-slate-800 hover:border-slate-600 text-sm font-medium text-slate-300 cursor-pointer"
              >
                Restart
              </button>
              <button
                type="button"
                onClick={onExitToTraining}
                className="w-full py-2 px-4 rounded-lg text-xs font-medium text-slate-400 hover:text-slate-200 cursor-pointer"
              >
                Exit to Training
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Results Modal */}
      {phase === 'results' && savedSnapshot && (
        <div className="absolute inset-0 flex items-center justify-center bg-[#080A0F]/85 p-6">
          <div className="w-full max-w-lg rounded-xl border border-slate-800 bg-[#0F131B] p-6 space-y-5">
            <div className="flex items-start justify-between gap-4">
              <div>
                <div className="inline-flex items-center gap-1.5 text-xs text-emerald-400 font-medium">
                  <CheckCircle2 className="w-3.5 h-3.5" />
                  Saved to SQLite Statistics
                </div>
                <h2 className="text-2xl font-semibold text-slate-100 mt-1">
                  {savedSnapshot.scenarioName} Complete
                </h2>
              </div>
              {isPersonalBest && (
                <div className="inline-flex items-center gap-1.5 rounded-md border border-amber-500/40 bg-amber-500/10 px-3 py-1 text-xs font-medium text-amber-300">
                  <Trophy className="w-3.5 h-3.5" />
                  Personal Record
                </div>
              )}
            </div>

            <div className="grid grid-cols-2 sm:grid-cols-3 gap-3">
              <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                <div className="text-[11px] text-slate-400">Final Score</div>
                <div className="text-xl font-semibold font-mono tabular-nums text-indigo-300">
                  {savedSnapshot.score.toLocaleString()}
                </div>
              </div>
              <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                <div className="text-[11px] text-slate-400">Accuracy</div>
                <div className="text-xl font-semibold font-mono tabular-nums text-slate-100">
                  {savedSnapshot.accuracyPercent.toFixed(1)}%
                </div>
              </div>
              <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                <div className="text-[11px] text-slate-400">Avg Reaction</div>
                <div className="text-xl font-semibold font-mono tabular-nums text-slate-100">
                  {savedSnapshot.avgReactionMs > 0 ? `${savedSnapshot.avgReactionMs}ms` : '—'}
                </div>
              </div>
              <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                <div className="text-[11px] text-slate-400">Hits / Misses</div>
                <div className="text-base font-semibold font-mono tabular-nums text-slate-100">
                  {savedSnapshot.hits} / {savedSnapshot.misses}
                </div>
              </div>
              <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                <div className="text-[11px] text-slate-400">Hits / Min</div>
                <div className="text-base font-semibold font-mono tabular-nums text-slate-100">
                  {savedSnapshot.hitsPerMinute}
                </div>
              </div>
              <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                <div className="text-[11px] text-slate-400">Duration</div>
                <div className="text-base font-semibold font-mono tabular-nums text-slate-100">
                  {savedSnapshot.durationSeconds.toFixed(1)}s
                </div>
              </div>
            </div>

            <div className="flex items-center gap-3">
              <button
                type="button"
                data-start="true"
                onClick={handleRestart}
                className="flex-1 inline-flex items-center justify-center gap-2 py-2.5 px-4 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-sm font-medium text-white cursor-pointer"
              >
                <RotateCcw className="w-4 h-4" />
                Play Again
              </button>
              <button
                type="button"
                onClick={onExitToTraining}
                className="inline-flex items-center gap-2 py-2.5 px-4 rounded-lg border border-slate-700 hover:border-slate-500 text-sm font-medium text-slate-200 cursor-pointer"
              >
                <ArrowLeft className="w-4 h-4" />
                Scenarios
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
