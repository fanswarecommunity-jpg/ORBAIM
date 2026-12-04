import { useState } from 'react';
import { Check, Download, Terminal } from 'lucide-react';
import { computeCmPer360 } from '../lib/training/scenarios';
import { CrosshairSvg } from './CrosshairSvg';
import type { CrosshairSettings, UserSettings } from '../types/app';

interface SettingsViewProps {
  settings: UserSettings;
  onSaveSettings: (next: UserSettings) => Promise<void>;
}

export function SettingsView({ settings, onSaveSettings }: SettingsViewProps) {
  const [draft, setDraft] = useState<UserSettings>(settings);
  const [savedNotice, setSavedNotice] = useState(false);

  const cm360 = computeCmPer360(draft.sensitivity, draft.dpi);

  const updateCrosshair = <K extends keyof CrosshairSettings>(key: K, val: CrosshairSettings[K]) => {
    setDraft((prev) => ({
      ...prev,
      crosshair: { ...prev.crosshair, [key]: val },
    }));
  };

  const handleSave = async () => {
    await onSaveSettings(draft);
    setSavedNotice(true);
    setTimeout(() => setSavedNotice(false), 2000);
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-semibold text-slate-100">Settings & Crosshair Studio</h1>
          <p className="text-xs text-slate-400 mt-1">
            Configure mouse sensitivity, FOV, crosshair geometry, graphics quality, and audio output.
          </p>
        </div>
        <button
          type="button"
          onClick={() => void handleSave()}
          className="inline-flex items-center gap-2 px-5 py-2 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-xs font-medium text-white cursor-pointer whitespace-nowrap shrink-0"
        >
          {savedNotice ? <Check className="w-4 h-4" /> : null}
          {savedNotice ? 'Settings Saved' : 'Save Settings'}
        </button>
      </div>

      <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
        {/* Sensitivity, DPI & Video */}
        <div className="lg:col-span-7 space-y-5">
          <section className="rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-4">
            <h2 className="text-sm font-semibold text-slate-100">Mouse & Camera</h2>
            <div className="grid grid-cols-1 sm:grid-cols-3 gap-4">
              <div>
                <label htmlFor="set-sens" className="block text-xs text-slate-400 mb-1">
                  ORBAIM Sensitivity
                </label>
                <input
                  id="set-sens"
                  type="number"
                  step={0.01}
                  min={0.05}
                  max={10}
                  value={draft.sensitivity}
                  onChange={(e) => setDraft({ ...draft, sensitivity: Number(e.target.value) || 0.1 })}
                  className="w-full rounded-lg border border-slate-700 bg-[#171C28] px-3 py-2 text-sm font-mono tabular-nums text-slate-100"
                />
              </div>
              <div>
                <label htmlFor="set-dpi" className="block text-xs text-slate-400 mb-1">
                  Mouse DPI (Hardware Info)
                </label>
                <input
                  id="set-dpi"
                  type="number"
                  step={50}
                  min={100}
                  max={16000}
                  value={draft.dpi}
                  onChange={(e) => setDraft({ ...draft, dpi: Number(e.target.value) || 800 })}
                  className="w-full rounded-lg border border-slate-700 bg-[#171C28] px-3 py-2 text-sm font-mono tabular-nums text-slate-100"
                />
              </div>
              <div className="rounded-lg border border-slate-800 bg-[#131823] px-3 py-2">
                <div className="text-[11px] text-slate-400">Standard Yaw cm/360°</div>
                <div className="text-lg font-semibold font-mono tabular-nums text-indigo-300 mt-0.5">
                  {cm360} cm
                </div>
              </div>
            </div>
            <p className="text-xs text-slate-400 leading-relaxed">
              Uses Source/Quake standard yaw scaling (0.022° per count). External games with proprietary
              sensitivity curves are never guessed automatically unless an explicit conversion formula is verified.
            </p>

            <div>
              <div className="flex justify-between text-xs mb-1.5">
                <label htmlFor="set-fov" className="text-slate-300">Camera Field of View (FOV)</label>
                <span className="font-mono tabular-nums text-indigo-300">{draft.fov}°</span>
              </div>
              <input
                id="set-fov"
                type="range"
                min={70}
                max={120}
                step={1}
                value={draft.fov}
                onChange={(e) => setDraft({ ...draft, fov: Number(e.target.value) })}
                className="w-full accent-indigo-500"
              />
            </div>
          </section>

          <section className="rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-4">
            <h2 className="text-sm font-semibold text-slate-100">Display, Performance & Audio</h2>
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
              <div>
                <label htmlFor="set-mode" className="block text-xs text-slate-400 mb-1">Display Mode</label>
                <select
                  id="set-mode"
                  value={draft.displayMode}
                  onChange={(e) =>
                    setDraft({ ...draft, displayMode: e.target.value as UserSettings['displayMode'] })
                  }
                  className="w-full rounded-lg border border-slate-700 bg-[#171C28] px-3 py-2 text-xs text-slate-100"
                >
                  <option value="Fullscreen">Fullscreen</option>
                  <option value="Borderless Windowed">Borderless Windowed</option>
                  <option value="Windowed">Windowed</option>
                </select>
              </div>
              <div>
                <label htmlFor="set-res" className="block text-xs text-slate-400 mb-1">Target Resolution</label>
                <select
                  id="set-res"
                  value={draft.resolution}
                  onChange={(e) => setDraft({ ...draft, resolution: e.target.value })}
                  className="w-full rounded-lg border border-slate-700 bg-[#171C28] px-3 py-2 text-xs text-slate-100"
                >
                  <option value="1920x1080">1920 x 1080 (1080p)</option>
                  <option value="2560x1440">2560 x 1440 (1440p)</option>
                  <option value="3840x2160">3840 x 2160 (4K)</option>
                </select>
              </div>
              <div>
                <label htmlFor="set-fps" className="block text-xs text-slate-400 mb-1">FPS Limit Target</label>
                <select
                  id="set-fps"
                  value={draft.fpsLimit}
                  onChange={(e) => setDraft({ ...draft, fpsLimit: Number(e.target.value) })}
                  className="w-full rounded-lg border border-slate-700 bg-[#171C28] px-3 py-2 text-xs text-slate-100"
                >
                  <option value={144}>144 FPS</option>
                  <option value={240}>240 FPS</option>
                  <option value={360}>360 FPS</option>
                  <option value={0}>Uncapped</option>
                </select>
              </div>
              <div>
                <label htmlFor="set-quality" className="block text-xs text-slate-400 mb-1">Graphics Quality</label>
                <select
                  id="set-quality"
                  value={draft.graphicsQuality}
                  onChange={(e) =>
                    setDraft({
                      ...draft,
                      graphicsQuality: e.target.value as UserSettings['graphicsQuality'],
                    })
                  }
                  className="w-full rounded-lg border border-slate-700 bg-[#171C28] px-3 py-2 text-xs text-slate-100"
                >
                  <option value="Low">Low (Max Frame Rate)</option>
                  <option value="Medium">Medium</option>
                  <option value="High">High (Studio Shadows)</option>
                </select>
              </div>
            </div>

            <div className="grid grid-cols-1 sm:grid-cols-2 gap-4 pt-1">
              <label className="flex items-center justify-between rounded-lg border border-slate-800 bg-[#131823] px-3 py-2.5 text-xs text-slate-200 cursor-pointer">
                <span>VSync</span>
                <input
                  type="checkbox"
                  checked={draft.vsync}
                  onChange={(e) => setDraft({ ...draft, vsync: e.target.checked })}
                  className="accent-indigo-500"
                />
              </label>
              <div className="rounded-lg border border-slate-800 bg-[#131823] px-3 py-2">
                <div className="flex justify-between text-xs mb-1">
                  <span className="text-slate-300">Master Volume</span>
                  <span className="font-mono tabular-nums text-indigo-300">
                    {Math.round(draft.masterVolume * 100)}%
                  </span>
                </div>
                <input
                  type="range"
                  min={0}
                  max={1}
                  step={0.05}
                  value={draft.masterVolume}
                  onChange={(e) => setDraft({ ...draft, masterVolume: Number(e.target.value) })}
                  className="w-full accent-indigo-500"
                />
              </div>
            </div>
          </section>

          {/* .NET 10 Desktop Executable Build Card */}
          <section className="rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-3">
            <div className="flex items-center justify-between gap-4">
              <div className="flex items-center gap-2 text-sm font-semibold text-slate-100">
                <Terminal className="w-4 h-4 text-blue-400" />
                Windows Desktop Build (.NET 10 Single-File EXE)
              </div>
              <a
                href="/api/csharp-bundle"
                className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-[#171C28] border border-slate-700 hover:border-indigo-500/60 text-xs font-medium text-slate-200 whitespace-nowrap shrink-0"
              >
                <Download className="w-3.5 h-3.5 text-blue-400" />
                Download C# Project (.zip)
              </a>
            </div>
            <p className="text-xs text-slate-400 leading-relaxed">
              Because this browser host runs in a Linux container without the .NET 10 Windows SDK,
              download the complete C# project (<code className="text-slate-200">ORBAIM/</code>) and
              run <code className="text-slate-200">.\Build.ps1</code> in Windows PowerShell to compile
              the standalone <code className="text-slate-200">Build\ORBAIM.exe</code>.
            </p>
          </section>
        </div>

        {/* Crosshair Editor */}
        <div className="lg:col-span-5 rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-5">
          <h2 className="text-sm font-semibold text-slate-100">Crosshair Editor</h2>

          <div className="h-44 rounded-lg border border-slate-800 bg-[#080A0F] flex items-center justify-center relative">
            <div className="w-16 h-16 rounded-full bg-indigo-500/20 border border-indigo-400/40 absolute" />
            <CrosshairSvg config={draft.crosshair} hitmarkerActive={false} sizePx={84} />
          </div>

          <div className="space-y-3 text-xs">
            <div className="grid grid-cols-2 gap-2.5">
              <label className="flex items-center justify-between rounded-lg border border-slate-800 bg-[#131823] px-3 py-2 cursor-pointer">
                <span>Center Dot</span>
                <input
                  type="checkbox"
                  checked={draft.crosshair.dotEnabled}
                  onChange={(e) => updateCrosshair('dotEnabled', e.target.checked)}
                  className="accent-indigo-500"
                />
              </label>
              <label className="flex items-center justify-between rounded-lg border border-slate-800 bg-[#131823] px-3 py-2 cursor-pointer">
                <span>Crosshair Bars</span>
                <input
                  type="checkbox"
                  checked={draft.crosshair.barsEnabled}
                  onChange={(e) => updateCrosshair('barsEnabled', e.target.checked)}
                  className="accent-indigo-500"
                />
              </label>
              <label className="flex items-center justify-between rounded-lg border border-slate-800 bg-[#131823] px-3 py-2 cursor-pointer">
                <span>Outer Circle</span>
                <input
                  type="checkbox"
                  checked={draft.crosshair.circleEnabled}
                  onChange={(e) => updateCrosshair('circleEnabled', e.target.checked)}
                  className="accent-indigo-500"
                />
              </label>
              <label className="flex items-center justify-between rounded-lg border border-slate-800 bg-[#131823] px-3 py-2 cursor-pointer">
                <span>Dark Outline</span>
                <input
                  type="checkbox"
                  checked={draft.crosshair.outlineEnabled}
                  onChange={(e) => updateCrosshair('outlineEnabled', e.target.checked)}
                  className="accent-indigo-500"
                />
              </label>
            </div>

            <div className="grid grid-cols-2 gap-3 pt-1">
              <div>
                <label htmlFor="ch-dot-color" className="block text-slate-400 mb-1">Dot Color</label>
                <input
                  id="ch-dot-color"
                  type="color"
                  value={draft.crosshair.dotColor}
                  onChange={(e) => updateCrosshair('dotColor', e.target.value)}
                  className="w-full h-8 rounded bg-[#171C28] border border-slate-700 cursor-pointer"
                />
              </div>
              <div>
                <label htmlFor="ch-bar-color" className="block text-slate-400 mb-1">Bars Color</label>
                <input
                  id="ch-bar-color"
                  type="color"
                  value={draft.crosshair.barColor}
                  onChange={(e) => updateCrosshair('barColor', e.target.value)}
                  className="w-full h-8 rounded bg-[#171C28] border border-slate-700 cursor-pointer"
                />
              </div>
            </div>

            <div>
              <div className="flex justify-between mb-1">
                <span className="text-slate-300">Dot Size</span>
                <span className="font-mono tabular-nums text-indigo-300">{draft.crosshair.dotSize}px</span>
              </div>
              <input
                type="range"
                min={1}
                max={10}
                value={draft.crosshair.dotSize}
                onChange={(e) => updateCrosshair('dotSize', Number(e.target.value))}
                className="w-full accent-indigo-500"
              />
            </div>

            <div>
              <div className="flex justify-between mb-1">
                <span className="text-slate-300">Bar Length</span>
                <span className="font-mono tabular-nums text-indigo-300">{draft.crosshair.barLength}px</span>
              </div>
              <input
                type="range"
                min={2}
                max={18}
                value={draft.crosshair.barLength}
                onChange={(e) => updateCrosshair('barLength', Number(e.target.value))}
                className="w-full accent-indigo-500"
              />
            </div>

            <div>
              <div className="flex justify-between mb-1">
                <span className="text-slate-300">Center Gap</span>
                <span className="font-mono tabular-nums text-indigo-300">{draft.crosshair.barGap}px</span>
              </div>
              <input
                type="range"
                min={0}
                max={14}
                value={draft.crosshair.barGap}
                onChange={(e) => updateCrosshair('barGap', Number(e.target.value))}
                className="w-full accent-indigo-500"
              />
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}
