import { useState } from 'react';
import { Play, RotateCcw } from 'lucide-react';
import { SCENARIO_PRESETS, type ScenarioConfig } from '../lib/training/scenarios';
import type { ScenarioBestRow } from '../types/app';

interface TrainingViewProps {
  selectedScenario: ScenarioConfig;
  scenarioBests: ScenarioBestRow[];
  onSelectScenario: (scenario: ScenarioConfig) => void;
  onLaunchScenario: (scenario: ScenarioConfig) => void;
}

export function TrainingView({
  selectedScenario,
  scenarioBests,
  onSelectScenario,
  onLaunchScenario,
}: TrainingViewProps) {
  const [categoryFilter, setCategoryFilter] = useState<string>('All');
  const categories = ['All', 'Flicking', 'Tracking', 'Switching', 'Speed', 'Custom'];

  const visibleScenarios =
    categoryFilter === 'All'
      ? SCENARIO_PRESETS
      : SCENARIO_PRESETS.filter((s) => s.category === categoryFilter);

  const bestForSelected = scenarioBests.find((b) => b.scenario_id === selectedScenario.id);

  const updateField = <K extends keyof ScenarioConfig>(key: K, value: ScenarioConfig[K]) => {
    onSelectScenario({ ...selectedScenario, [key]: value });
  };

  const resetToPreset = () => {
    const preset = SCENARIO_PRESETS.find((s) => s.id === selectedScenario.id);
    if (preset) onSelectScenario(preset);
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-semibold text-slate-100">Training Scenarios</h1>
          <p className="text-xs text-slate-400 mt-1">
            Choose from 10 calibrated aim-training modes or fine-tune target size, velocity, distance, and spawn rate.
          </p>
        </div>

        <div className="flex items-center gap-1 p-1 rounded-lg bg-[#0F131B] border border-slate-800">
          {categories.map((cat) => (
            <button
              key={cat}
              type="button"
              onClick={() => setCategoryFilter(cat)}
              className={`px-3 py-1.5 rounded-md text-xs font-medium transition-colors whitespace-nowrap shrink-0 cursor-pointer ${
                categoryFilter === cat
                  ? 'bg-indigo-600 text-white'
                  : 'text-slate-400 hover:text-slate-200'
              }`}
            >
              {cat}
            </button>
          ))}
        </div>
      </div>

      <div className="grid grid-cols-1 xl:grid-cols-12 gap-6 items-start">
        {/* Scenario Cards Grid */}
        <div className="xl:col-span-7 grid grid-cols-1 sm:grid-cols-2 gap-3.5">
          {visibleScenarios.map((preset) => {
            const active = selectedScenario.id === preset.id;
            const pb = scenarioBests.find((b) => b.scenario_id === preset.id);
            return (
              <button
                key={preset.id}
                type="button"
                onClick={() => onSelectScenario(preset)}
                className={`text-left rounded-xl border p-4 transition-colors cursor-pointer ${
                  active
                    ? 'border-indigo-500 bg-[#151B29]'
                    : 'border-slate-800 bg-[#0F131B] hover:border-slate-700'
                }`}
              >
                <div className="flex items-center justify-between gap-2 text-xs text-slate-400">
                  <span>
                    {preset.category} · {preset.difficulty}
                  </span>
                  <span className="font-mono tabular-nums text-slate-300">
                    {pb ? `PB ${pb.best_score.toLocaleString()}` : `${preset.durationSeconds}s`}
                  </span>
                </div>
                <div className="text-base font-semibold text-slate-100 mt-1.5">{preset.name}</div>
                <p className="text-xs text-slate-400 mt-1 leading-relaxed">{preset.description}</p>
              </button>
            );
          })}
        </div>

        {/* Scenario Parameter Customizer */}
        <div className="xl:col-span-5 rounded-xl border border-slate-800 bg-[#0F131B] p-6 space-y-5">
          <div className="flex items-start justify-between gap-4">
            <div>
              <div className="text-xs text-indigo-400 font-medium">Scenario Configuration</div>
              <h2 className="text-xl font-semibold text-slate-100 mt-0.5">{selectedScenario.name}</h2>
              {bestForSelected && (
                <p className="text-xs text-slate-400 font-mono tabular-nums mt-1">
                  Personal Best: {bestForSelected.best_score.toLocaleString()} · Best Acc:{' '}
                  {bestForSelected.best_accuracy}%
                </p>
              )}
            </div>
            <button
              type="button"
              onClick={resetToPreset}
              className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg border border-slate-700 hover:border-slate-500 text-xs font-medium text-slate-300 whitespace-nowrap shrink-0 cursor-pointer"
            >
              <RotateCcw className="w-3.5 h-3.5" />
              Reset
            </button>
          </div>

          <div className="space-y-4">
            <div>
              <div className="flex justify-between text-xs mb-1.5">
                <label htmlFor="sc-duration" className="text-slate-300">Duration (seconds)</label>
                <span className="font-mono tabular-nums text-indigo-300">{selectedScenario.durationSeconds}s</span>
              </div>
              <input
                id="sc-duration"
                type="range"
                min={10}
                max={180}
                step={5}
                value={selectedScenario.durationSeconds}
                onChange={(e) => updateField('durationSeconds', Number(e.target.value))}
                className="w-full accent-indigo-500"
              />
            </div>

            <div>
              <div className="flex justify-between text-xs mb-1.5">
                <label htmlFor="sc-size" className="text-slate-300">Target Size (radius)</label>
                <span className="font-mono tabular-nums text-indigo-300">{selectedScenario.targetSize.toFixed(2)} m</span>
              </div>
              <input
                id="sc-size"
                type="range"
                min={0.15}
                max={1.0}
                step={0.02}
                value={selectedScenario.targetSize}
                onChange={(e) => updateField('targetSize', Number(e.target.value))}
                className="w-full accent-indigo-500"
              />
            </div>

            <div>
              <div className="flex justify-between text-xs mb-1.5">
                <label htmlFor="sc-speed" className="text-slate-300">Target Speed</label>
                <span className="font-mono tabular-nums text-indigo-300">{selectedScenario.targetSpeed.toFixed(1)} m/s</span>
              </div>
              <input
                id="sc-speed"
                type="range"
                min={0}
                max={12}
                step={0.2}
                value={selectedScenario.targetSpeed}
                onChange={(e) => updateField('targetSpeed', Number(e.target.value))}
                className="w-full accent-indigo-500"
              />
            </div>

            <div className="grid grid-cols-2 gap-4">
              <div>
                <div className="flex justify-between text-xs mb-1.5">
                  <label htmlFor="sc-count" className="text-slate-300">Target Count</label>
                  <span className="font-mono tabular-nums text-indigo-300">{selectedScenario.targetCount}</span>
                </div>
                <input
                  id="sc-count"
                  type="range"
                  min={1}
                  max={8}
                  step={1}
                  value={selectedScenario.targetCount}
                  onChange={(e) => updateField('targetCount', Number(e.target.value))}
                  className="w-full accent-indigo-500"
                />
              </div>
              <div>
                <div className="flex justify-between text-xs mb-1.5">
                  <label htmlFor="sc-dist" className="text-slate-300">Distance</label>
                  <span className="font-mono tabular-nums text-indigo-300">{selectedScenario.targetDistance} m</span>
                </div>
                <input
                  id="sc-dist"
                  type="range"
                  min={8}
                  max={24}
                  step={1}
                  value={selectedScenario.targetDistance}
                  onChange={(e) => updateField('targetDistance', Number(e.target.value))}
                  className="w-full accent-indigo-500"
                />
              </div>
            </div>

            <div className="grid grid-cols-2 gap-4">
              <div>
                <div className="flex justify-between text-xs mb-1.5">
                  <label htmlFor="sc-spawn" className="text-slate-300">Spawn Rate (/s)</label>
                  <span className="font-mono tabular-nums text-indigo-300">{selectedScenario.spawnRate}</span>
                </div>
                <input
                  id="sc-spawn"
                  type="range"
                  min={1}
                  max={16}
                  step={1}
                  value={selectedScenario.spawnRate}
                  onChange={(e) => updateField('spawnRate', Number(e.target.value))}
                  className="w-full accent-indigo-500"
                />
              </div>
              <div>
                <label htmlFor="sc-diff" className="block text-xs text-slate-300 mb-1.5">Difficulty Tag</label>
                <select
                  id="sc-diff"
                  value={selectedScenario.difficulty}
                  onChange={(e) =>
                    updateField('difficulty', e.target.value as ScenarioConfig['difficulty'])
                  }
                  className="w-full rounded-lg border border-slate-700 bg-[#171C28] px-3 py-1.5 text-xs text-slate-100"
                >
                  <option value="Beginner">Beginner</option>
                  <option value="Standard">Standard</option>
                  <option value="Hard">Hard</option>
                  <option value="Master">Master</option>
                  <option value="Custom">Custom</option>
                </select>
              </div>
            </div>
          </div>

          <button
            type="button"
            onClick={() => onLaunchScenario(selectedScenario)}
            className="w-full inline-flex items-center justify-center gap-2 py-3 px-4 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-sm font-medium text-white transition-colors cursor-pointer"
          >
            <Play className="w-4 h-4" />
            Launch {selectedScenario.name}
          </button>
        </div>
      </div>
    </div>
  );
}
