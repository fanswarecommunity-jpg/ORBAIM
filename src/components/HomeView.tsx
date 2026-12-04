import { Crosshair, FileCode2, Play, Sliders, Trophy, ArrowRight, Download } from 'lucide-react';
import { SCENARIO_PRESETS, type ScenarioConfig } from '../lib/training/scenarios';
import type { NavSection, SavedProfileRow, TrainingSessionRow } from '../types/app';

interface HomeViewProps {
  sessions: TrainingSessionRow[];
  profiles: SavedProfileRow[];
  onNavigate: (section: NavSection) => void;
  onLaunchScenario: (scenario: ScenarioConfig) => void;
}

export function HomeView({ sessions, profiles, onNavigate, onLaunchScenario }: HomeViewProps) {
  const totalRuns = sessions.length;
  const bestScore = totalRuns > 0 ? Math.max(...sessions.map((s) => s.score)) : 0;
  const avgAccuracy =
    totalRuns > 0
      ? Math.round((sessions.reduce((acc, s) => acc + s.accuracy_percent, 0) / totalRuns) * 10) / 10
      : 0;
  const featured = SCENARIO_PRESETS.slice(0, 4);

  return (
    <div className="space-y-8">
      {/* Primary Hero Split */}
      <section className="rounded-xl border border-slate-800/90 bg-[#0F131B] p-6 lg:p-8">
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-8 items-stretch">
          <div className="lg:col-span-7 flex flex-col justify-between space-y-6">
            <div className="space-y-3">
              <p className="text-xs font-medium text-indigo-400 tracking-wide">
                Precision Aim Training · Configuration Intelligence
              </p>
              <h1 className="text-3xl lg:text-4xl font-semibold tracking-tight text-slate-100 text-balance">
                Train raw mechanical aim and decode game configurations with clarity.
              </h1>
              <p className="text-sm lg:text-base text-slate-400 max-w-2xl leading-relaxed">
                ORBAIM pairs a 3D training arena with a read-only Configuration Lab built to inspect,
                deobfuscate, explain, and compare game settings such as Roblox Rivals exports.
              </p>
            </div>

            <div className="flex flex-wrap items-center gap-3">
              <button
                type="button"
                onClick={() => onLaunchScenario(SCENARIO_PRESETS[0])}
                className="inline-flex items-center gap-2 px-5 py-2.5 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-sm font-medium text-white transition-colors whitespace-nowrap shrink-0 cursor-pointer"
              >
                <Play className="w-4 h-4" />
                Launch Gridshot Arena
              </button>
              <button
                type="button"
                onClick={() => onNavigate('config-lab')}
                className="inline-flex items-center gap-2 px-5 py-2.5 rounded-lg border border-slate-700 bg-[#171C28] hover:border-indigo-500/60 text-sm font-medium text-slate-200 transition-colors whitespace-nowrap shrink-0 cursor-pointer"
              >
                <FileCode2 className="w-4 h-4 text-indigo-400" />
                Open Configuration Lab
              </button>
              <a
                href="/api/csharp-bundle"
                className="inline-flex items-center gap-2 px-4 py-2.5 rounded-lg border border-slate-800 hover:border-slate-600 text-sm font-medium text-slate-300 transition-colors whitespace-nowrap shrink-0"
              >
                <Download className="w-4 h-4 text-blue-400" />
                Download .NET 10 Source
              </a>
            </div>
          </div>

          <div className="lg:col-span-5 grid grid-cols-2 gap-4">
            <div className="rounded-lg border border-slate-800 bg-[#131823] p-4 flex flex-col justify-between">
              <span className="text-xs text-slate-400">Completed Drills</span>
              <span className="text-2xl font-semibold font-mono tabular-nums text-slate-100 mt-2">
                {totalRuns}
              </span>
              <span className="text-xs text-slate-500 mt-1">Persisted in SQLite</span>
            </div>
            <div className="rounded-lg border border-slate-800 bg-[#131823] p-4 flex flex-col justify-between">
              <span className="text-xs text-slate-400">Peak Score</span>
              <span className="text-2xl font-semibold font-mono tabular-nums text-indigo-300 mt-2">
                {bestScore.toLocaleString()}
              </span>
              <span className="text-xs text-slate-500 mt-1">All scenarios</span>
            </div>
            <div className="rounded-lg border border-slate-800 bg-[#131823] p-4 flex flex-col justify-between">
              <span className="text-xs text-slate-400">Mean Accuracy</span>
              <span className="text-2xl font-semibold font-mono tabular-nums text-slate-100 mt-2">
                {totalRuns > 0 ? `${avgAccuracy}%` : '—'}
              </span>
              <span className="text-xs text-slate-500 mt-1">Across logged runs</span>
            </div>
            <div className="rounded-lg border border-slate-800 bg-[#131823] p-4 flex flex-col justify-between">
              <span className="text-xs text-slate-400">Saved Config Profiles</span>
              <span className="text-2xl font-semibold font-mono tabular-nums text-blue-300 mt-2">
                {profiles.length}
              </span>
              <span className="text-xs text-slate-500 mt-1">Read-only vault</span>
            </div>
          </div>
        </div>
      </section>

      {/* Featured Scenarios */}
      <section className="space-y-4">
        <div className="flex items-center justify-between">
          <div>
            <h2 className="text-lg font-semibold text-slate-100">Core Training Scenarios</h2>
            <p className="text-xs text-slate-400 mt-0.5">
              Select a preset drill to enter the 3D arena immediately, or customize parameters in Training.
            </p>
          </div>
          <button
            type="button"
            onClick={() => onNavigate('training')}
            className="inline-flex items-center gap-1.5 text-xs font-medium text-indigo-400 hover:text-indigo-300 whitespace-nowrap shrink-0 cursor-pointer"
          >
            All 10 Scenarios
            <ArrowRight className="w-3.5 h-3.5" />
          </button>
        </div>

        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-4">
          {featured.map((sc) => (
            <div
              key={sc.id}
              className="rounded-xl border border-slate-800 bg-[#0F131B] p-5 flex flex-col justify-between gap-4 hover:border-indigo-500/50 transition-colors"
            >
              <div className="space-y-2">
                <div className="text-xs text-slate-400">
                  {sc.category} · {sc.difficulty} · {sc.durationSeconds}s
                </div>
                <h3 className="text-base font-semibold text-slate-100">{sc.name}</h3>
                <p className="text-xs text-slate-400 leading-relaxed">{sc.description}</p>
              </div>
              <button
                type="button"
                onClick={() => onLaunchScenario(sc)}
                className="w-full py-2 px-3 rounded-lg bg-[#171C28] hover:bg-indigo-600 text-xs font-medium text-slate-200 hover:text-white transition-colors whitespace-nowrap cursor-pointer"
              >
                Start {sc.name}
              </button>
            </div>
          ))}
        </div>
      </section>

      {/* Capabilities & Windows Desktop Build Note */}
      <section className="grid grid-cols-1 lg:grid-cols-3 gap-4">
        <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-2">
          <div className="flex items-center gap-2 text-sm font-semibold text-slate-100">
            <FileCode2 className="w-4 h-4 text-indigo-400" />
            Configuration Lab
          </div>
          <p className="text-xs text-slate-400 leading-relaxed">
            Reversible pipeline for Roblox Rivals exports (reverse + ASCII shift -1), plain JSON,
            Base64, Hex, Learning Mode explanations, side-by-side comparison, and lossless export.
          </p>
          <button
            type="button"
            onClick={() => onNavigate('config-lab')}
            className="text-xs font-medium text-indigo-400 hover:text-indigo-300 pt-1 cursor-pointer"
          >
            Inspect Roblox Rivals Fixture →
          </button>
        </div>

        <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-2">
          <div className="flex items-center gap-2 text-sm font-semibold text-slate-100">
            <Trophy className="w-4 h-4 text-blue-400" />
            Local SQLite Analytics
          </div>
          <p className="text-xs text-slate-400 leading-relaxed">
            Every completed session persists accuracy, reaction latency, hits per minute, and
            personal best records directly to local SQLite without requiring any cloud account.
          </p>
          <button
            type="button"
            onClick={() => onNavigate('statistics')}
            className="text-xs font-medium text-blue-400 hover:text-blue-300 pt-1 cursor-pointer"
          >
            View Statistics & History →
          </button>
        </div>

        <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-2">
          <div className="flex items-center gap-2 text-sm font-semibold text-slate-100">
            <Sliders className="w-4 h-4 text-violet-400" />
            Windows .NET 10 Desktop Project
          </div>
          <p className="text-xs text-slate-400 leading-relaxed">
            Complete C#/.NET 10 source (OpenTK, Raw Input API, SQLite, xUnit tests, and Build.ps1)
            is included in the workspace. Run <code className="text-slate-200">.\Build.ps1</code> on
            Windows with .NET 10 SDK to publish <code className="text-slate-200">ORBAIM.exe</code>.
          </p>
          <button
            type="button"
            onClick={() => onNavigate('settings')}
            className="text-xs font-medium text-violet-400 hover:text-violet-300 pt-1 cursor-pointer"
          >
            Open Settings & Crosshair Lab →
          </button>
        </div>
      </section>
    </div>
  );
}
