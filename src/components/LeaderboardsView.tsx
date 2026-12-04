import { useState } from 'react';
import { Trophy } from 'lucide-react';
import { SCENARIO_PRESETS } from '../lib/training/scenarios';
import type { ScenarioBestRow, TrainingSessionRow } from '../types/app';

interface LeaderboardsViewProps {
  topRuns: TrainingSessionRow[];
  scenarioBests: ScenarioBestRow[];
}

export function LeaderboardsView({ topRuns, scenarioBests }: LeaderboardsViewProps) {
  const [scenarioFilter, setScenarioFilter] = useState<string>('ALL');

  const filteredRuns =
    scenarioFilter === 'ALL'
      ? topRuns
      : topRuns.filter((r) => r.scenario_id === scenarioFilter);

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-semibold text-slate-100">Local Leaderboards & Personal Records</h1>
          <p className="text-xs text-slate-400 mt-1">
            Offline SQLite personal best rankings by scenario, score, and reaction latency.
          </p>
        </div>

        <div className="flex items-center gap-2">
          <label htmlFor="lb-filter" className="text-xs text-slate-400">Filter</label>
          <select
            id="lb-filter"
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

      {scenarioBests.length > 0 && (
        <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3.5">
          {scenarioBests.map((pb) => (
            <div key={pb.scenario_id} className="rounded-xl border border-slate-800 bg-[#0F131B] p-4 space-y-2">
              <div className="flex items-center justify-between text-xs text-slate-400">
                <span>{pb.scenario_name}</span>
                <Trophy className="w-3.5 h-3.5 text-amber-400" />
              </div>
              <div className="text-2xl font-semibold font-mono tabular-nums text-indigo-300">
                {pb.best_score.toLocaleString()}
              </div>
              <div className="text-xs text-slate-400 font-mono tabular-nums">
                Best Acc {pb.best_accuracy}% · {pb.total_runs} runs
              </div>
            </div>
          ))}
        </div>
      )}

      <div className="rounded-xl border border-slate-800 bg-[#0F131B] overflow-hidden">
        <div className="px-5 py-3.5 border-b border-slate-800 flex items-center justify-between">
          <h2 className="text-sm font-semibold text-slate-100">Top Recorded Runs</h2>
          <span className="text-xs text-slate-400 font-mono tabular-nums">{filteredRuns.length} entries</span>
        </div>
        {filteredRuns.length === 0 ? (
          <div className="p-8 text-center text-xs text-slate-400">
            No runs logged for this filter yet. Finish a training drill to claim the #1 rank.
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-[#131823] text-slate-400 border-b border-slate-800">
                <tr>
                  <th className="py-2.5 px-4 font-medium w-14">Rank</th>
                  <th className="py-2.5 px-4 font-medium">Scenario</th>
                  <th className="py-2.5 px-4 font-medium">Difficulty</th>
                  <th className="py-2.5 px-4 font-medium text-right">Score</th>
                  <th className="py-2.5 px-4 font-medium text-right">Accuracy</th>
                  <th className="py-2.5 px-4 font-medium text-right">Reaction</th>
                  <th className="py-2.5 px-4 font-medium text-right">HPM</th>
                  <th className="py-2.5 px-4 font-medium text-right">Recorded</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-800/70">
                {filteredRuns.map((run, idx) => (
                  <tr key={run.id} className="hover:bg-[#141A26] transition-colors">
                    <td className="py-2.5 px-4 font-mono tabular-nums text-slate-300">#{idx + 1}</td>
                    <td className="py-2.5 px-4 font-medium text-slate-100">{run.scenario_name}</td>
                    <td className="py-2.5 px-4 text-slate-400">{run.difficulty}</td>
                    <td className="py-2.5 px-4 text-right font-mono tabular-nums text-indigo-300">
                      {run.score.toLocaleString()}
                    </td>
                    <td className="py-2.5 px-4 text-right font-mono tabular-nums text-slate-200">
                      {run.accuracy_percent.toFixed(1)}%
                    </td>
                    <td className="py-2.5 px-4 text-right font-mono tabular-nums text-slate-300">
                      {run.avg_reaction_ms > 0 ? `${Math.round(run.avg_reaction_ms)}ms` : '—'}
                    </td>
                    <td className="py-2.5 px-4 text-right font-mono tabular-nums text-slate-300">
                      {run.hits_per_minute}
                    </td>
                    <td className="py-2.5 px-4 text-right font-mono tabular-nums text-slate-500">
                      {new Date(run.created_at).toLocaleDateString()}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
}
