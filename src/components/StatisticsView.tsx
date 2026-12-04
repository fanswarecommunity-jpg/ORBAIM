import { useMemo, useState } from 'react';
import { Play } from 'lucide-react';
import { SCENARIO_PRESETS, type ScenarioConfig } from '../lib/training/scenarios';
import type { TrainingSessionRow } from '../types/app';

interface StatisticsViewProps {
  sessions: TrainingSessionRow[];
  onLaunchDefault: (scenario: ScenarioConfig) => void;
}

export function StatisticsView({ sessions, onLaunchDefault }: StatisticsViewProps) {
  const [scenarioFilter, setScenarioFilter] = useState<string>('ALL');

  const filtered = useMemo(
    () =>
      scenarioFilter === 'ALL'
        ? sessions
        : sessions.filter((s) => s.scenario_id === scenarioFilter),
    [sessions, scenarioFilter]
  );

  const summary = useMemo(() => {
    if (filtered.length === 0) {
      return {
        avgAccuracy: 0,
        avgReaction: 0,
        avgHpm: 0,
        totalDestroyed: 0,
        totalMisses: 0,
        bestScore: 0,
        totalMinutes: 0,
      };
    }
    const avgAccuracy =
      filtered.reduce((sum, r) => sum + r.accuracy_percent, 0) / filtered.length;
    const reactionRuns = filtered.filter((r) => r.avg_reaction_ms > 0);
    const avgReaction =
      reactionRuns.length > 0
        ? reactionRuns.reduce((sum, r) => sum + r.avg_reaction_ms, 0) / reactionRuns.length
        : 0;
    const avgHpm = filtered.reduce((sum, r) => sum + r.hits_per_minute, 0) / filtered.length;
    const totalDestroyed = filtered.reduce((sum, r) => sum + r.targets_destroyed, 0);
    const totalMisses = filtered.reduce((sum, r) => sum + r.misses, 0);
    const bestScore = Math.max(...filtered.map((r) => r.score));
    const totalMinutes = filtered.reduce((sum, r) => sum + r.duration_seconds, 0) / 60;

    return {
      avgAccuracy: Math.round(avgAccuracy * 10) / 10,
      avgReaction: Math.round(avgReaction),
      avgHpm: Math.round(avgHpm * 10) / 10,
      totalDestroyed,
      totalMisses,
      bestScore,
      totalMinutes: Math.round(totalMinutes * 10) / 10,
    };
  }, [filtered]);

  const chartRuns = useMemo(() => filtered.slice(0, 20).reverse(), [filtered]);
  const maxScore = Math.max(100, ...chartRuns.map((r) => r.score));

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-semibold text-slate-100">Statistics & Performance</h1>
          <p className="text-xs text-slate-400 mt-1">
            Persistent SQLite analytics across accuracy, reaction time, hits per minute, and score progression.
          </p>
        </div>

        <div className="flex items-center gap-2">
          <label htmlFor="stats-filter" className="text-xs text-slate-400">Scenario</label>
          <select
            id="stats-filter"
            value={scenarioFilter}
            onChange={(e) => setScenarioFilter(e.target.value)}
            className="rounded-lg border border-slate-700 bg-[#0F131B] px-3 py-1.5 text-xs text-slate-100"
          >
            <option value="ALL">All Scenarios</option>
            {SCENARIO_PRESETS.map((sc) => (
              <option key={sc.id} value={sc.id}>{sc.name}</option>
            ))}
          </select>
        </div>
      </div>

      {filtered.length === 0 ? (
        <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-10 text-center space-y-4">
          <h2 className="text-lg font-semibold text-slate-100">No training sessions recorded yet</h2>
          <p className="text-xs text-slate-400 max-w-md mx-auto">
            Complete or finish a 3D training drill in Play to record real accuracy, reaction latency,
            and score history into SQLite.
          </p>
          <button
            type="button"
            onClick={() => onLaunchDefault(SCENARIO_PRESETS[0])}
            className="inline-flex items-center gap-2 px-5 py-2.5 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-sm font-medium text-white cursor-pointer"
          >
            <Play className="w-4 h-4" />
            Run First Gridshot Session
          </button>
        </div>
      ) : (
        <>
          <div className="grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-6 gap-3.5">
            <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-4">
              <div className="text-xs text-slate-400">Mean Accuracy</div>
              <div className="text-xl font-semibold font-mono tabular-nums text-slate-100 mt-1">
                {summary.avgAccuracy}%
              </div>
            </div>
            <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-4">
              <div className="text-xs text-slate-400">Avg Reaction</div>
              <div className="text-xl font-semibold font-mono tabular-nums text-indigo-300 mt-1">
                {summary.avgReaction > 0 ? `${summary.avgReaction}ms` : '—'}
              </div>
            </div>
            <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-4">
              <div className="text-xs text-slate-400">Hits / Min</div>
              <div className="text-xl font-semibold font-mono tabular-nums text-slate-100 mt-1">
                {summary.avgHpm}
              </div>
            </div>
            <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-4">
              <div className="text-xs text-slate-400">Targets Destroyed</div>
              <div className="text-xl font-semibold font-mono tabular-nums text-slate-100 mt-1">
                {summary.totalDestroyed.toLocaleString()}
              </div>
            </div>
            <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-4">
              <div className="text-xs text-slate-400">Best Score</div>
              <div className="text-xl font-semibold font-mono tabular-nums text-blue-300 mt-1">
                {summary.bestScore.toLocaleString()}
              </div>
            </div>
            <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-4">
              <div className="text-xs text-slate-400">Training Time</div>
              <div className="text-xl font-semibold font-mono tabular-nums text-slate-100 mt-1">
                {summary.totalMinutes} min
              </div>
            </div>
          </div>

          {/* Score & Accuracy Over Time Charts */}
          <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
            <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-3">
              <div className="flex items-center justify-between">
                <h2 className="text-sm font-semibold text-slate-100">Score Progression (Last {chartRuns.length} Runs)</h2>
                <span className="text-xs font-mono tabular-nums text-slate-400">Peak {maxScore.toLocaleString()}</span>
              </div>
              <div className="h-44 flex items-end gap-2 pt-4 border-b border-slate-800 pb-1">
                {chartRuns.map((run) => {
                  const pct = Math.max(8, Math.round((run.score / maxScore) * 100));
                  return (
                    <div
                      key={run.id}
                      className="flex-1 max-w-14 h-full flex flex-col items-center justify-end gap-1 group"
                    >
                      <div
                        className="w-full rounded-t bg-indigo-500/85 hover:bg-indigo-400 transition-colors"
                        style={{ height: `${pct}%` }}
                        title={`${run.scenario_name}: ${run.score} pts (${run.accuracy_percent}%)`}
                      />
                    </div>
                  );
                })}
              </div>
            </div>

            <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-3">
              <div className="flex items-center justify-between">
                <h2 className="text-sm font-semibold text-slate-100">Accuracy Trend (%)</h2>
                <span className="text-xs font-mono tabular-nums text-slate-400">Target 100%</span>
              </div>
              <svg viewBox="0 0 400 140" className="w-full h-44 overflow-visible">
                <line x1="0" y1="20" x2="400" y2="20" stroke="#1E293B" strokeDasharray="3 3" />
                <line x1="0" y1="70" x2="400" y2="70" stroke="#1E293B" strokeDasharray="3 3" />
                <line x1="0" y1="120" x2="400" y2="120" stroke="#1E293B" />
                {chartRuns.length > 1 && (
                  <polyline
                    fill="none"
                    stroke="#3B82F6"
                    strokeWidth="2.5"
                    points={chartRuns
                      .map((r, i) => {
                        const x = (i / (chartRuns.length - 1)) * 390 + 5;
                        const y = 120 - (Math.min(100, Math.max(0, r.accuracy_percent)) / 100) * 100;
                        return `${x},${y}`;
                      })
                      .join(' ')}
                  />
                )}
                {chartRuns.map((r, i) => {
                  const x = chartRuns.length === 1 ? 200 : (i / (chartRuns.length - 1)) * 390 + 5;
                  const y = 120 - (Math.min(100, Math.max(0, r.accuracy_percent)) / 100) * 100;
                  return <circle key={r.id} cx={x} cy={y} r="3.5" fill="#93C5FD" />;
                })}
              </svg>
            </div>
          </div>

          {/* Session History Table */}
          <div className="rounded-xl border border-slate-800 bg-[#0F131B] overflow-hidden">
            <div className="px-5 py-3.5 border-b border-slate-800 flex items-center justify-between">
              <h2 className="text-sm font-semibold text-slate-100">Session History</h2>
              <span className="text-xs text-slate-400 font-mono tabular-nums">
                {filtered.length} sessions · Total Misses: {summary.totalMisses}
              </span>
            </div>
            <div className="overflow-x-auto">
              <table className="w-full text-left text-xs">
                <thead className="bg-[#131823] text-slate-400 border-b border-slate-800">
                  <tr>
                    <th className="py-2.5 px-4 font-medium">Scenario</th>
                    <th className="py-2.5 px-4 font-medium">Difficulty</th>
                    <th className="py-2.5 px-4 font-medium text-right">Score</th>
                    <th className="py-2.5 px-4 font-medium text-right">Accuracy</th>
                    <th className="py-2.5 px-4 font-medium text-right">Reaction</th>
                    <th className="py-2.5 px-4 font-medium text-right">HPM</th>
                    <th className="py-2.5 px-4 font-medium text-right">Hits / Misses</th>
                    <th className="py-2.5 px-4 font-medium text-right">Date</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-slate-800/70">
                  {filtered.map((row) => (
                    <tr key={row.id} className="hover:bg-[#141A26] transition-colors">
                      <td className="py-2.5 px-4 font-medium text-slate-100">{row.scenario_name}</td>
                      <td className="py-2.5 px-4 text-slate-400">{row.difficulty}</td>
                      <td className="py-2.5 px-4 text-right font-mono tabular-nums text-indigo-300">
                        {row.score.toLocaleString()}
                      </td>
                      <td className="py-2.5 px-4 text-right font-mono tabular-nums text-slate-200">
                        {row.accuracy_percent.toFixed(1)}%
                      </td>
                      <td className="py-2.5 px-4 text-right font-mono tabular-nums text-slate-300">
                        {row.avg_reaction_ms > 0 ? `${Math.round(row.avg_reaction_ms)}ms` : '—'}
                      </td>
                      <td className="py-2.5 px-4 text-right font-mono tabular-nums text-slate-300">
                        {row.hits_per_minute}
                      </td>
                      <td className="py-2.5 px-4 text-right font-mono tabular-nums text-slate-400">
                        {row.hits} / {row.misses}
                      </td>
                      <td className="py-2.5 px-4 text-right font-mono tabular-nums text-slate-500">
                        {new Date(row.created_at).toLocaleDateString()}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </>
      )}
    </div>
  );
}
