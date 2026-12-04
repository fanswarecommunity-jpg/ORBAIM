import { useMemo, useRef, useState } from 'react';
import {
  AlertTriangle,
  ArrowLeftRight,
  BookOpen,
  CheckCircle2,
  Copy,
  Download,
  FileCode2,
  FolderOpen,
  Pencil,
  Save,
  Search,
  ShieldCheck,
  Trash2,
  Upload,
} from 'lucide-react';
import {
  analyzeRawConfigBytes,
  analyzeRawConfigText,
  compareAnalyzedConfigs,
  exportDecodedTupleJson,
  exportNormalizedConfigJson,
  exportReadableReportTxt,
} from '../lib/decoder';
import { SUPPORTED_GAME_ADAPTERS } from '../lib/decoder/robloxRivalsAdapter';
import type { AnalyzedConfigField, FullAnalysisReport } from '../lib/decoder/types';
import type { SavedProfileRow } from '../types/app';

type LabTab = 'import' | 'explorer' | 'learning' | 'compare' | 'export' | 'adapters';

interface ConfigurationLabViewProps {
  profiles: SavedProfileRow[];
  onProfilesChanged: () => Promise<void>;
}

function triggerDownload(fileName: string, content: string, mime = 'text/plain;charset=utf-8') {
  const blob = new Blob([content], { type: mime });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  a.click();
  URL.revokeObjectURL(url);
}

export function ConfigurationLabView({ profiles, onProfilesChanged }: ConfigurationLabViewProps) {
  const [activeTab, setActiveTab] = useState<LabTab>('import');
  const [stagedFileName, setStagedFileName] = useState<string>('');
  const [stagedRawText, setStagedRawText] = useState<string>('');
  const [stagedBytes, setStagedBytes] = useState<Uint8Array | null>(null);
  const [report, setReport] = useState<FullAnalysisReport | null>(null);
  const [isDragging, setIsDragging] = useState(false);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);

  // Explorer & Learning state
  const [searchQuery, setSearchQuery] = useState('');
  const [categoryFilter, setCategoryFilter] = useState('All');
  const [confidenceFilter, setConfidenceFilter] = useState('All');
  const [selectedFieldKey, setSelectedFieldKey] = useState<string>('');

  // Comparison state
  const [compareRightName, setCompareRightName] = useState('Comparison B');
  const [compareRightText, setCompareRightText] = useState('');
  const [compareRightReport, setCompareRightReport] = useState<FullAnalysisReport | null>(null);
  const [showDiffsOnly, setShowDiffsOnly] = useState(true);

  // Profile & Overwrite modal state
  const [profileNameInput, setProfileNameInput] = useState('Roblox Rivals Profile');
  const [overwritePromptName, setOverwritePromptName] = useState<string | null>(null);
  const [renamingId, setRenamingId] = useState<number | null>(null);
  const [renameDraft, setRenameDraft] = useState('');

  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const compareFileInputRef = useRef<HTMLInputElement | null>(null);

  const stageFile = async (file: File) => {
    const buffer = await file.arrayBuffer();
    const bytes = new Uint8Array(buffer);
    const preview = new TextDecoder('utf-8', { fatal: false }).decode(bytes);
    setStagedFileName(file.name);
    setStagedBytes(bytes);
    setStagedRawText(preview);
    setStatusMessage(`Loaded "${file.name}" (${bytes.byteLength.toLocaleString()} bytes) into read-only preview.`);
  };

  const handleLoadSampleFixture = async () => {
    const res = await fetch('/api/fixtures/roblox-rivals');
    if (!res.ok) {
      setStatusMessage('Failed to load Roblox Rivals sample fixture.');
      return;
    }
    const data = (await res.json()) as { fileName: string; byteLength: number; rawText: string };
    setStagedFileName(data.fileName);
    setStagedBytes(new TextEncoder().encode(data.rawText));
    setStagedRawText(data.rawText);
    setStatusMessage(
      `Staged "${data.fileName}" (${data.byteLength.toLocaleString()} bytes). Inspect raw preview below, then click Decode & Analyze.`
    );
  };

  const handleProcessStaged = async () => {
    const name = stagedFileName.trim() || 'pasted_config.txt';
    const nextReport = stagedBytes
      ? await analyzeRawConfigBytes(name, stagedBytes)
      : await analyzeRawConfigText(name, stagedRawText);
    setReport(nextReport);
    if (nextReport.fields.length > 0) {
      setSelectedFieldKey(nextReport.fields[0].key);
      setStatusMessage(
        `Decoded ${nextReport.fields.length} fields via ${nextReport.decode.appliedSteps.map((s) => s.name).join(' -> ')}.`
      );
    } else {
      setStatusMessage(nextReport.decode.errorMessage || nextReport.parse.errorMessage || 'Decoding did not produce fields.');
    }
  };

  const categories = useMemo(() => {
    if (!report) return ['All'];
    const set = new Set<string>(['All']);
    for (const f of report.fields) set.add(f.category);
    return Array.from(set);
  }, [report]);

  const filteredFields = useMemo(() => {
    if (!report) return [];
    const q = searchQuery.trim().toLowerCase();
    return report.fields.filter((f) => {
      if (categoryFilter !== 'All' && f.category !== categoryFilter) return false;
      if (confidenceFilter !== 'All' && f.confidence !== confidenceFilter) return false;
      if (!q) return true;
      return (
        f.key.toLowerCase().includes(q) ||
        f.displayValue.toLowerCase().includes(q) ||
        f.category.toLowerCase().includes(q)
      );
    });
  }, [report, searchQuery, categoryFilter, confidenceFilter]);

  const activeLearningField: AnalyzedConfigField | null = useMemo(() => {
    if (!report || report.fields.length === 0) return null;
    return report.fields.find((f) => f.key === selectedFieldKey) ?? report.fields[0];
  }, [report, selectedFieldKey]);

  const comparisonReport = useMemo(() => {
    if (!report || !compareRightReport) return null;
    return compareAnalyzedConfigs(report.fields, compareRightReport.fields);
  }, [report, compareRightReport]);

  const handleCloneModifiedForCompare = async () => {
    if (!report) return;
    const entries = report.parse.entries.map((e) => {
      if (e.key === 'Camera FOV') return [e.key, 103];
      if (e.key === 'Camera Sensitivity') return [e.key, 0.8];
      return [e.key, e.rawValue];
    });
    const text = JSON.stringify(entries, null, 2);
    setCompareRightName(`${report.imported.fileName} (Tuned B)`);
    setCompareRightText(text);
    const analyzed = await analyzeRawConfigText('tuned_compare.json', text);
    setCompareRightReport(analyzed);
  };

  const handleAnalyzeCompareRight = async () => {
    const analyzed = await analyzeRawConfigText(compareRightName || 'config_b.txt', compareRightText);
    setCompareRightReport(analyzed);
  };

  const handleSaveProfile = async (confirmOverwrite = false) => {
    if (!report || !report.parse.success) return;
    const cleanName = profileNameInput.trim();
    if (!cleanName) return;

    const decodedJson = exportDecodedTupleJson(report.parse.entries);
    const res = await fetch('/api/profiles', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        name: cleanName,
        gameId: report.adapterId,
        originalText: report.imported.rawText,
        decodedJson,
        fieldCount: report.fields.length,
        confirmOverwrite,
      }),
    });

    if (res.status === 409) {
      setOverwritePromptName(cleanName);
      return;
    }

    if (res.ok) {
      setOverwritePromptName(null);
      setStatusMessage(`Saved profile "${cleanName}" to SQLite.`);
      await onProfilesChanged();
    }
  };

  const handleLoadSavedProfile = async (profile: SavedProfileRow) => {
    setStagedFileName(`${profile.name}.json`);
    setStagedBytes(null);
    setStagedRawText(profile.decoded_json);
    const analyzed = await analyzeRawConfigText(`${profile.name}.json`, profile.decoded_json);
    setReport(analyzed);
    setProfileNameInput(profile.name);
    if (analyzed.fields.length > 0) setSelectedFieldKey(analyzed.fields[0].key);
    setActiveTab('explorer');
    setStatusMessage(`Loaded saved profile "${profile.name}".`);
  };

  const handleRenameProfile = async (id: number) => {
    if (!renameDraft.trim()) return;
    const res = await fetch(`/api/profiles/${id}`, {
      method: 'PATCH',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ name: renameDraft.trim() }),
    });
    if (res.ok) {
      setRenamingId(null);
      setRenameDraft('');
      await onProfilesChanged();
    }
  };

  const handleDuplicateProfile = async (id: number) => {
    const res = await fetch(`/api/profiles/${id}/duplicate`, { method: 'POST' });
    if (res.ok) await onProfilesChanged();
  };

  const handleDeleteProfile = async (id: number) => {
    const res = await fetch(`/api/profiles/${id}`, { method: 'DELETE' });
    if (res.ok) await onProfilesChanged();
  };

  const tabs: { id: LabTab; label: string }[] = [
    { id: 'import', label: 'Import & Decode' },
    { id: 'explorer', label: 'Explorer' },
    { id: 'learning', label: 'Learning Mode' },
    { id: 'compare', label: 'Comparison' },
    { id: 'export', label: 'Profiles & Export' },
    { id: 'adapters', label: 'Game Adapters' },
  ];

  return (
    <div className="space-y-6">
      {/* Header & Security Notice */}
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <h1 className="text-2xl font-semibold text-slate-100">Configuration Lab</h1>
          <p className="text-xs text-slate-400 mt-1">
            Import, inspect, deobfuscate, explain, compare, and export game configurations safely.
          </p>
        </div>
        <div className="inline-flex items-center gap-2 rounded-lg border border-slate-800 bg-[#0F131B] px-3.5 py-2 text-xs text-slate-300">
          <ShieldCheck className="w-4 h-4 text-emerald-400 shrink-0" />
          <span>Read-only analyzer · Never executes scripts or modifies game files</span>
        </div>
      </div>

      {/* Sub-navigation Tabs */}
      <div className="flex flex-wrap items-center gap-1 p-1 rounded-lg bg-[#0F131B] border border-slate-800 w-fit">
        {tabs.map((tab) => (
          <button
            key={tab.id}
            type="button"
            onClick={() => setActiveTab(tab.id)}
            className={`px-3.5 py-1.5 rounded-md text-xs font-medium transition-colors whitespace-nowrap shrink-0 cursor-pointer ${
              activeTab === tab.id
                ? 'bg-indigo-600 text-white'
                : 'text-slate-400 hover:text-slate-200'
            }`}
          >
            {tab.label}
          </button>
        ))}
      </div>

      {statusMessage && (
        <div className="rounded-lg border border-indigo-500/30 bg-indigo-500/10 px-4 py-2.5 text-xs text-indigo-200 flex items-center justify-between gap-4">
          <span>{statusMessage}</span>
          {report && report.fields.length > 0 && activeTab === 'import' && (
            <button
              type="button"
              onClick={() => setActiveTab('explorer')}
              className="text-xs font-medium text-white bg-indigo-600 hover:bg-indigo-500 px-3 py-1 rounded-md whitespace-nowrap shrink-0 cursor-pointer"
            >
              Open Explorer ({report.fields.length})
            </button>
          )}
        </div>
      )}

      {/* TAB 1: IMPORT & DECODE */}
      {activeTab === 'import' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
          <div className="lg:col-span-6 space-y-4">
            <div
              onDragOver={(e) => {
                e.preventDefault();
                setIsDragging(true);
              }}
              onDragLeave={() => setIsDragging(false)}
              onDrop={(e) => {
                e.preventDefault();
                setIsDragging(false);
                const file = e.dataTransfer.files?.[0];
                if (file) void stageFile(file);
              }}
              className={`rounded-xl border-2 border-dashed p-6 text-center transition-colors ${
                isDragging
                  ? 'border-indigo-400 bg-indigo-500/10'
                  : 'border-slate-700 bg-[#0F131B]'
              }`}
            >
              <Upload className="w-7 h-7 text-indigo-400 mx-auto mb-2" />
              <div className="text-sm font-medium text-slate-100">
                Drop any TXT, JSON, or unknown configuration export here
              </div>
              <p className="text-xs text-slate-400 mt-1">
                Original bytes are preserved untouched before running format detection.
              </p>
              <div className="flex flex-wrap items-center justify-center gap-2.5 mt-4">
                <input
                  ref={fileInputRef}
                  type="file"
                  accept=".txt,.json,.cfg,.ini,.conf,*/*"
                  className="hidden"
                  onChange={(e) => {
                    const f = e.target.files?.[0];
                    if (f) void stageFile(f);
                  }}
                />
                <button
                  type="button"
                  onClick={() => fileInputRef.current?.click()}
                  className="inline-flex items-center gap-1.5 px-4 py-2 rounded-lg border border-slate-700 bg-[#171C28] hover:border-indigo-500 text-xs font-medium text-slate-200 cursor-pointer"
                >
                  <FolderOpen className="w-3.5 h-3.5" />
                  Browse File
                </button>
                <button
                  type="button"
                  onClick={() => void handleLoadSampleFixture()}
                  className="inline-flex items-center gap-1.5 px-4 py-2 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-xs font-medium text-white cursor-pointer"
                >
                  <FileCode2 className="w-3.5 h-3.5" />
                  Load Roblox Rivals Sample
                </button>
              </div>
            </div>

            <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-4 space-y-3">
              <div className="flex items-center justify-between">
                <label htmlFor="raw-preview-input" className="text-xs font-semibold text-slate-200">
                  Original Raw Content Preview {stagedFileName ? `(${stagedFileName})` : ''}
                </label>
                <span className="text-xs font-mono tabular-nums text-slate-400 whitespace-nowrap shrink-0">
                  {stagedRawText.length.toLocaleString()} chars
                </span>
              </div>
              <textarea
                id="raw-preview-input"
                value={stagedRawText}
                onChange={(e) => {
                  setStagedRawText(e.target.value);
                  setStagedBytes(null);
                  if (!stagedFileName) setStagedFileName('pasted_config.txt');
                }}
                placeholder="Paste raw or obfuscated configuration content here, or load the Roblox Rivals sample above..."
                rows={7}
                className="w-full rounded-lg border border-slate-800 bg-[#080A0F] p-3 text-xs font-mono text-slate-300 focus:outline-none focus:border-indigo-500"
              />
              <button
                type="button"
                disabled={!stagedRawText.trim()}
                onClick={() => void handleProcessStaged()}
                className="w-full py-2.5 px-4 rounded-lg bg-indigo-600 hover:bg-indigo-500 disabled:opacity-40 disabled:cursor-not-allowed text-sm font-medium text-white transition-colors cursor-pointer"
              >
                Decode & Analyze Configuration
              </button>
            </div>
          </div>

          {/* Pipeline Diagnostic Output */}
          <div className="lg:col-span-6 rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-4">
            <h2 className="text-sm font-semibold text-slate-100">Decoder Pipeline Diagnostics</h2>

            {!report ? (
              <div className="py-12 text-center space-y-2">
                <p className="text-sm text-slate-300">No configuration analyzed yet</p>
                <p className="text-xs text-slate-400 max-w-sm mx-auto">
                  Stage a local file or click Load Roblox Rivals Sample, inspect the raw preview,
                  then run Decode & Analyze.
                </p>
              </div>
            ) : (
              <div className="space-y-4">
                <div className="grid grid-cols-2 gap-3 text-xs">
                  <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                    <div className="text-slate-400">Detected Encoding</div>
                    <div className="font-mono text-slate-100 mt-1">{report.imported.detectedEncoding}</div>
                  </div>
                  <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                    <div className="text-slate-400">Detected Format</div>
                    <div className="font-mono text-indigo-300 mt-1">{report.detection.formatKind}</div>
                  </div>
                  <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                    <div className="text-slate-400">SHA-256 Digest</div>
                    <div className="font-mono text-slate-300 truncate mt-1" title={report.imported.sha256Hex}>
                      {report.imported.sha256Hex}
                    </div>
                  </div>
                  <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                    <div className="text-slate-400">Extracted Fields</div>
                    <div className="font-mono tabular-nums text-slate-100 mt-1">
                      {report.fields.length} ({report.parse.structureType})
                    </div>
                  </div>
                </div>

                {report.decode.isEncryptedOrUnsupported || !report.decode.success || !report.parse.success ? (
                  <div className="rounded-lg border border-amber-500/40 bg-amber-500/10 p-4 flex items-start gap-3">
                    <AlertTriangle className="w-4 h-4 text-amber-400 shrink-0 mt-0.5" />
                    <div className="space-y-1 text-xs">
                      <div className="font-semibold text-amber-200">
                        Decoding Incomplete or Unsupported Format
                      </div>
                      <p className="text-amber-100/80 leading-relaxed">{report.decode.explanation}</p>
                      {(report.decode.errorMessage || report.parse.errorMessage) && (
                        <p className="font-mono text-amber-300">
                          Detail: {report.decode.errorMessage || report.parse.errorMessage}
                        </p>
                      )}
                    </div>
                  </div>
                ) : (
                  <>
                    <div className="rounded-lg border border-emerald-500/30 bg-emerald-500/10 p-4 flex items-start gap-3">
                      <CheckCircle2 className="w-4 h-4 text-emerald-400 shrink-0 mt-0.5" />
                      <div className="space-y-1.5 text-xs">
                        <div className="font-semibold text-emerald-200">
                          Deobfuscation & Structural Parse Verified
                        </div>
                        <p className="text-slate-300 leading-relaxed">{report.decode.explanation}</p>
                        <div className="text-slate-400 pt-1">
                          Steps:{' '}
                          <span className="font-mono text-slate-200">
                            {report.decode.appliedSteps.map((s) => s.name).join(' → ')}
                          </span>
                        </div>
                      </div>
                    </div>

                    <div className="grid grid-cols-3 gap-3 text-center text-xs">
                      <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                        <div className="text-slate-400">Confirmed</div>
                        <div className="text-lg font-semibold font-mono tabular-nums text-emerald-400 mt-0.5">
                          {report.fields.filter((f) => f.confidence === 'Confirmed').length}
                        </div>
                      </div>
                      <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                        <div className="text-slate-400">Inferred</div>
                        <div className="text-lg font-semibold font-mono tabular-nums text-blue-300 mt-0.5">
                          {report.fields.filter((f) => f.confidence === 'Inferred').length}
                        </div>
                      </div>
                      <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                        <div className="text-slate-400">Unknown Preserved</div>
                        <div className="text-lg font-semibold font-mono tabular-nums text-amber-300 mt-0.5">
                          {report.fields.filter((f) => f.confidence === 'Unknown').length}
                        </div>
                      </div>
                    </div>

                    <div>
                      <div className="text-xs text-slate-400 mb-1.5">Decoded Preview (First 600 chars)</div>
                      <pre className="rounded-lg border border-slate-800 bg-[#080A0F] p-3 text-[11px] font-mono text-slate-300 overflow-x-auto max-h-40">
                        {report.decode.decodedText.slice(0, 600)}
                        {report.decode.decodedText.length > 600 ? '\n…' : ''}
                      </pre>
                    </div>
                  </>
                )}
              </div>
            )}
          </div>
        </div>
      )}

      {/* TAB 2: CONFIGURATION EXPLORER */}
      {activeTab === 'explorer' && (
        <div className="space-y-4">
          {!report || report.fields.length === 0 ? (
            <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-10 text-center space-y-3">
              <p className="text-sm font-medium text-slate-200">No decoded configuration loaded</p>
              <p className="text-xs text-slate-400">Import and decode a file in Import & Decode first.</p>
              <button
                type="button"
                onClick={() => setActiveTab('import')}
                className="px-4 py-2 rounded-lg bg-indigo-600 text-xs font-medium text-white cursor-pointer"
              >
                Go to Import & Decode
              </button>
            </div>
          ) : (
            <>
              <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-slate-800 bg-[#0F131B] p-4">
                <div className="relative flex-1 min-w-[220px]">
                  <Search className="w-4 h-4 text-slate-400 absolute left-3 top-1/2 -translate-y-1/2" />
                  <input
                    type="text"
                    value={searchQuery}
                    onChange={(e) => setSearchQuery(e.target.value)}
                    placeholder="Search configuration keys, values, or categories..."
                    aria-label="Search configuration fields"
                    className="w-full rounded-lg border border-slate-700 bg-[#171C28] pl-9 pr-3 py-2 text-xs text-slate-100 focus:outline-none focus:border-indigo-500"
                  />
                </div>
                <div className="flex flex-wrap items-center gap-2">
                  <select
                    aria-label="Filter by category"
                    value={categoryFilter}
                    onChange={(e) => setCategoryFilter(e.target.value)}
                    className="rounded-lg border border-slate-700 bg-[#171C28] px-3 py-2 text-xs text-slate-100"
                  >
                    {categories.map((c) => (
                      <option key={c} value={c}>{c}</option>
                    ))}
                  </select>
                  <select
                    aria-label="Filter by confidence"
                    value={confidenceFilter}
                    onChange={(e) => setConfidenceFilter(e.target.value)}
                    className="rounded-lg border border-slate-700 bg-[#171C28] px-3 py-2 text-xs text-slate-100"
                  >
                    <option value="All">All Confidence</option>
                    <option value="Confirmed">Confirmed</option>
                    <option value="Inferred">Inferred</option>
                    <option value="Unknown">Unknown</option>
                  </select>
                </div>
              </div>

              <div className="rounded-xl border border-slate-800 bg-[#0F131B] overflow-hidden">
                <div className="px-4 py-3 border-b border-slate-800 flex items-center justify-between text-xs text-slate-400">
                  <span>Showing {filteredFields.length} of {report.fields.length} fields</span>
                  <span>Adapter: {report.adapterName}</span>
                </div>
                <div className="overflow-x-auto max-h-[560px]">
                  <table className="w-full text-left text-xs">
                    <thead className="sticky top-0 bg-[#131823] text-slate-400 border-b border-slate-800">
                      <tr>
                        <th className="py-2.5 px-4 font-medium">Key</th>
                        <th className="py-2.5 px-4 font-medium">Category</th>
                        <th className="py-2.5 px-4 font-medium">Original Value</th>
                        <th className="py-2.5 px-4 font-medium">Interpreted</th>
                        <th className="py-2.5 px-4 font-medium">Type</th>
                        <th className="py-2.5 px-4 font-medium">Confidence</th>
                        <th className="py-2.5 px-4 font-medium text-right">Explain</th>
                      </tr>
                    </thead>
                    <tbody className="divide-y divide-slate-800/70">
                      {filteredFields.map((field) => (
                        <tr key={`${field.index}-${field.key}`} className="hover:bg-[#141A26] transition-colors">
                          <td className="py-2.5 px-4 font-medium text-slate-100">{field.key}</td>
                          <td className="py-2.5 px-4 text-slate-400">{field.category}</td>
                          <td className="py-2.5 px-4 font-mono text-slate-300">
                            {field.valueType === 'ColorHex' && (
                              <span
                                className="inline-block w-2.5 h-2.5 rounded-sm mr-1.5 align-middle border border-slate-600"
                                style={{ backgroundColor: field.displayValue }}
                              />
                            )}
                            {field.displayValue}
                          </td>
                          <td className="py-2.5 px-4 text-slate-300">{field.interpretedValue}</td>
                          <td className="py-2.5 px-4 font-mono text-slate-400">{field.valueType}</td>
                          <td className="py-2.5 px-4">
                            <span
                              className={
                                field.confidence === 'Confirmed'
                                  ? 'text-emerald-400'
                                  : field.confidence === 'Inferred'
                                    ? 'text-blue-300'
                                    : 'text-amber-300'
                              }
                            >
                              {field.confidence}
                            </span>
                          </td>
                          <td className="py-2.5 px-4 text-right">
                            <button
                              type="button"
                              onClick={() => {
                                setSelectedFieldKey(field.key);
                                setActiveTab('learning');
                              }}
                              className="text-indigo-400 hover:text-indigo-300 font-medium cursor-pointer"
                            >
                              Learn
                            </button>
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
      )}

      {/* TAB 3: LEARNING MODE */}
      {activeTab === 'learning' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
          {!report || !activeLearningField ? (
            <div className="lg:col-span-12 rounded-xl border border-slate-800 bg-[#0F131B] p-10 text-center space-y-3">
              <p className="text-sm font-medium text-slate-200">Load a configuration to start Learning Mode</p>
              <button
                type="button"
                onClick={() => setActiveTab('import')}
                className="px-4 py-2 rounded-lg bg-indigo-600 text-xs font-medium text-white cursor-pointer"
              >
                Import Configuration
              </button>
            </div>
          ) : (
            <>
              <div className="lg:col-span-5 rounded-xl border border-slate-800 bg-[#0F131B] overflow-hidden">
                <div className="p-3 border-b border-slate-800">
                  <input
                    type="text"
                    value={searchQuery}
                    onChange={(e) => setSearchQuery(e.target.value)}
                    placeholder="Filter fields..."
                    className="w-full rounded-lg border border-slate-700 bg-[#171C28] px-3 py-1.5 text-xs text-slate-100"
                  />
                </div>
                <div className="max-h-[500px] overflow-y-auto divide-y divide-slate-800/60">
                  {filteredFields.map((f) => (
                    <button
                      key={`${f.index}-${f.key}`}
                      type="button"
                      onClick={() => setSelectedFieldKey(f.key)}
                      className={`w-full text-left px-4 py-2.5 flex items-center justify-between gap-2 text-xs transition-colors cursor-pointer ${
                        activeLearningField.key === f.key
                          ? 'bg-indigo-600/20 text-white'
                          : 'hover:bg-[#141A26] text-slate-300'
                      }`}
                    >
                      <span className="truncate font-medium">{f.key}</span>
                      <span className="font-mono text-slate-400 shrink-0">{f.displayValue}</span>
                    </button>
                  ))}
                </div>
              </div>

              <div className="lg:col-span-7 rounded-xl border border-slate-800 bg-[#0F131B] p-6 space-y-5">
                <div className="flex items-start justify-between gap-4">
                  <div>
                    <div className="inline-flex items-center gap-1.5 text-xs text-indigo-400 font-medium">
                      <BookOpen className="w-3.5 h-3.5" />
                      Learning Mode · {activeLearningField.category}
                    </div>
                    <h2 className="text-xl font-semibold text-slate-100 mt-1">
                      {activeLearningField.key}
                    </h2>
                  </div>
                  <span
                    className={`text-xs font-medium px-2.5 py-1 rounded-md border ${
                      activeLearningField.confidence === 'Confirmed'
                        ? 'border-emerald-500/40 bg-emerald-500/10 text-emerald-300'
                        : activeLearningField.confidence === 'Inferred'
                          ? 'border-blue-500/40 bg-blue-500/10 text-blue-300'
                          : 'border-amber-500/40 bg-amber-500/10 text-amber-300'
                    }`}
                  >
                    {activeLearningField.confidence} Meaning
                  </span>
                </div>

                <div className="rounded-lg border border-slate-800 bg-[#131823] p-4 space-y-1.5">
                  <div className="text-xs text-slate-400">What This Setting Controls</div>
                  <p className="text-sm text-slate-100 leading-relaxed">
                    {activeLearningField.description}
                  </p>
                </div>

                <div className="grid grid-cols-2 sm:grid-cols-4 gap-3 text-xs">
                  <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                    <div className="text-slate-400">Current Value</div>
                    <div className="font-mono text-sm text-indigo-300 mt-1">
                      {activeLearningField.displayValue}
                    </div>
                  </div>
                  <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                    <div className="text-slate-400">Data Type</div>
                    <div className="font-mono text-sm text-slate-100 mt-1">
                      {activeLearningField.valueType}
                    </div>
                  </div>
                  <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                    <div className="text-slate-400">State</div>
                    <div className="font-mono text-sm text-slate-100 mt-1">
                      {activeLearningField.isEnabledState === null
                        ? activeLearningField.isNullLike
                          ? 'Unbound'
                          : 'Value'
                        : activeLearningField.isEnabledState
                          ? 'Enabled'
                          : 'Disabled'}
                    </div>
                  </div>
                  <div className="rounded-lg border border-slate-800 bg-[#131823] p-3">
                    <div className="text-slate-400">Known Range</div>
                    <div className="font-mono text-sm text-slate-100 mt-1">
                      {activeLearningField.knownRange ?? 'Undocumented'}
                    </div>
                  </div>
                </div>

                <div className="text-xs text-slate-400 leading-relaxed border-t border-slate-800 pt-4">
                  ORBAIM clearly separates <strong className="text-slate-200">Confirmed</strong> documented fields,{' '}
                  <strong className="text-slate-200">Inferred</strong> structured bindings, and{' '}
                  <strong className="text-slate-200">Unknown</strong> keys without inventing unverified claims.
                </div>
              </div>
            </>
          )}
        </div>
      )}

      {/* TAB 4: COMPARISON */}
      {activeTab === 'compare' && (
        <div className="space-y-4">
          <div className="grid grid-cols-1 lg:grid-cols-2 gap-4">
            <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-4 space-y-2">
              <div className="text-xs font-semibold text-slate-200">Configuration A (Baseline)</div>
              {report ? (
                <div className="text-xs text-slate-400 font-mono">
                  {report.imported.fileName} · {report.fields.length} fields
                </div>
              ) : (
                <div className="text-xs text-amber-300">Decode a file in Import & Decode first for Baseline A.</div>
              )}
            </div>

            <div className="rounded-xl border border-slate-800 bg-[#0F131B] p-4 space-y-3">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="text-xs font-semibold text-slate-200">Configuration B (Comparison Target)</div>
                <div className="flex items-center gap-2">
                  <input
                    ref={compareFileInputRef}
                    type="file"
                    className="hidden"
                    onChange={async (e) => {
                      const f = e.target.files?.[0];
                      if (!f) return;
                      const bytes = new Uint8Array(await f.arrayBuffer());
                      const analyzed = await analyzeRawConfigBytes(f.name, bytes);
                      setCompareRightName(f.name);
                      setCompareRightText(analyzed.imported.rawText);
                      setCompareRightReport(analyzed);
                    }}
                  />
                  <button
                    type="button"
                    onClick={() => compareFileInputRef.current?.click()}
                    className="px-2.5 py-1 rounded border border-slate-700 bg-[#171C28] text-xs text-slate-200 cursor-pointer"
                  >
                    Browse B
                  </button>
                  {report && (
                    <button
                      type="button"
                      onClick={() => void handleCloneModifiedForCompare()}
                      className="px-2.5 py-1 rounded bg-indigo-600 text-xs text-white cursor-pointer"
                    >
                      Clone A (FOV/Sens Diff)
                    </button>
                  )}
                </div>
              </div>
              {profiles.length > 0 && (
                <select
                  aria-label="Load saved profile as Configuration B"
                  onChange={async (e) => {
                    const id = Number(e.target.value);
                    const p = profiles.find((item) => item.id === id);
                    if (!p) return;
                    setCompareRightName(p.name);
                    setCompareRightText(p.decoded_json);
                    setCompareRightReport(await analyzeRawConfigText(p.name, p.decoded_json));
                  }}
                  defaultValue=""
                  className="w-full rounded-lg border border-slate-700 bg-[#171C28] px-3 py-1.5 text-xs text-slate-200"
                >
                  <option value="" disabled>Select saved SQLite profile as B…</option>
                  {profiles.map((p) => (
                    <option key={p.id} value={p.id}>{p.name} ({p.field_count} fields)</option>
                  ))}
                </select>
              )}
              <textarea
                value={compareRightText}
                onChange={(e) => setCompareRightText(e.target.value)}
                rows={3}
                placeholder="Paste raw or decoded JSON for Config B..."
                className="w-full rounded-lg border border-slate-800 bg-[#080A0F] p-2.5 text-xs font-mono text-slate-300"
              />
              <button
                type="button"
                disabled={!compareRightText.trim()}
                onClick={() => void handleAnalyzeCompareRight()}
                className="inline-flex items-center gap-1.5 px-3 py-1.5 rounded-lg bg-[#171C28] border border-slate-700 hover:border-indigo-500 disabled:opacity-40 text-xs font-medium text-slate-200 cursor-pointer"
              >
                <ArrowLeftRight className="w-3.5 h-3.5" />
                Run Comparison
              </button>
            </div>
          </div>

          {comparisonReport && (
            <div className="rounded-xl border border-slate-800 bg-[#0F131B] overflow-hidden space-y-0">
              <div className="p-4 border-b border-slate-800 flex flex-wrap items-center justify-between gap-4 text-xs">
                <div className="flex flex-wrap items-center gap-4 font-mono tabular-nums">
                  <span className="text-amber-300">Modified: {comparisonReport.modifiedCount}</span>
                  <span className="text-emerald-400">Added: {comparisonReport.addedCount}</span>
                  <span className="text-rose-400">Removed: {comparisonReport.removedCount}</span>
                  <span className="text-slate-400">Identical: {comparisonReport.identicalCount}</span>
                  <span className="text-slate-400">Unknown: {comparisonReport.unknownCount}</span>
                </div>
                <label className="inline-flex items-center gap-2 text-slate-300 cursor-pointer">
                  <input
                    type="checkbox"
                    checked={showDiffsOnly}
                    onChange={(e) => setShowDiffsOnly(e.target.checked)}
                    className="accent-indigo-500"
                  />
                  Show Changes Only
                </label>
              </div>
              <div className="overflow-x-auto max-h-[460px]">
                <table className="w-full text-left text-xs">
                  <thead className="sticky top-0 bg-[#131823] text-slate-400 border-b border-slate-800">
                    <tr>
                      <th className="py-2.5 px-4 font-medium">Key</th>
                      <th className="py-2.5 px-4 font-medium">Status</th>
                      <th className="py-2.5 px-4 font-medium">Config A</th>
                      <th className="py-2.5 px-4 font-medium">Config B</th>
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-slate-800/70">
                    {comparisonReport.diffs
                      .filter((d) => !showDiffsOnly || d.status !== 'Identical')
                      .map((d) => (
                        <tr key={d.key} className="hover:bg-[#141A26]">
                          <td className="py-2.5 px-4 font-medium text-slate-100">{d.key}</td>
                          <td className="py-2.5 px-4">
                            <span
                              className={
                                d.status === 'Modified'
                                  ? 'text-amber-300'
                                  : d.status === 'Added'
                                    ? 'text-emerald-400'
                                    : d.status === 'Removed'
                                      ? 'text-rose-400'
                                      : 'text-slate-500'
                              }
                            >
                              {d.status}
                            </span>
                          </td>
                          <td className="py-2.5 px-4 font-mono text-slate-300">{d.leftValue ?? '—'}</td>
                          <td className="py-2.5 px-4 font-mono text-indigo-300">{d.rightValue ?? '—'}</td>
                        </tr>
                      ))}
                  </tbody>
                </table>
              </div>
            </div>
          )}
        </div>
      )}

      {/* TAB 5: PROFILES & EXPORT */}
      {activeTab === 'export' && (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-6 items-start">
          <div className="lg:col-span-5 rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-4">
            <h2 className="text-sm font-semibold text-slate-100">Export & Save Active Configuration</h2>
            {!report || !report.parse.success ? (
              <p className="text-xs text-slate-400">
                Decode a valid configuration first to export lossless formats or save a profile.
              </p>
            ) : (
              <>
                <div className="space-y-2">
                  <label htmlFor="profile-name-input" className="block text-xs text-slate-400">
                    Local Profile Name
                  </label>
                  <div className="flex gap-2">
                    <input
                      id="profile-name-input"
                      type="text"
                      value={profileNameInput}
                      onChange={(e) => setProfileNameInput(e.target.value)}
                      className="flex-1 rounded-lg border border-slate-700 bg-[#171C28] px-3 py-2 text-xs text-slate-100"
                    />
                    <button
                      type="button"
                      onClick={() => void handleSaveProfile(false)}
                      className="inline-flex items-center gap-1.5 px-4 py-2 rounded-lg bg-indigo-600 hover:bg-indigo-500 text-xs font-medium text-white cursor-pointer whitespace-nowrap shrink-0"
                    >
                      <Save className="w-3.5 h-3.5" />
                      Save Profile
                    </button>
                  </div>
                </div>

                {overwritePromptName && (
                  <div className="rounded-lg border border-amber-500/40 bg-amber-500/10 p-3 space-y-2 text-xs">
                    <p className="text-amber-200">
                      Profile <strong>{overwritePromptName}</strong> already exists. Confirm overwrite?
                    </p>
                    <div className="flex gap-2">
                      <button
                        type="button"
                        onClick={() => void handleSaveProfile(true)}
                        className="px-3 py-1.5 rounded bg-amber-600 hover:bg-amber-500 text-white font-medium cursor-pointer"
                      >
                        Confirm Overwrite
                      </button>
                      <button
                        type="button"
                        onClick={() => setOverwritePromptName(null)}
                        className="px-3 py-1.5 rounded border border-slate-700 text-slate-300 cursor-pointer"
                      >
                        Cancel
                      </button>
                    </div>
                  </div>
                )}

                <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5 pt-2">
                  <button
                    type="button"
                    onClick={() =>
                      triggerDownload(`${report.imported.fileName || 'original'}.txt`, report.imported.rawText)
                    }
                    className="inline-flex items-center justify-center gap-2 py-2 px-3 rounded-lg border border-slate-700 bg-[#171C28] hover:border-indigo-500 text-xs font-medium text-slate-200 cursor-pointer"
                  >
                    <Download className="w-3.5 h-3.5" />
                    Original Unchanged
                  </button>
                  <button
                    type="button"
                    onClick={() =>
                      triggerDownload(
                        'decoded_tuples.json',
                        exportDecodedTupleJson(report.parse.entries),
                        'application/json'
                      )
                    }
                    className="inline-flex items-center justify-center gap-2 py-2 px-3 rounded-lg border border-slate-700 bg-[#171C28] hover:border-indigo-500 text-xs font-medium text-slate-200 cursor-pointer"
                  >
                    <Download className="w-3.5 h-3.5" />
                    Decoded JSON
                  </button>
                  <button
                    type="button"
                    onClick={() =>
                      triggerDownload(
                        'normalized_config.json',
                        exportNormalizedConfigJson(profileNameInput || report.imported.fileName, report.fields),
                        'application/json'
                      )
                    }
                    className="inline-flex items-center justify-center gap-2 py-2 px-3 rounded-lg border border-slate-700 bg-[#171C28] hover:border-indigo-500 text-xs font-medium text-slate-200 cursor-pointer"
                  >
                    <Download className="w-3.5 h-3.5" />
                    Normalized JSON
                  </button>
                  <button
                    type="button"
                    onClick={() =>
                      triggerDownload(
                        'orbaim_config_report.txt',
                        exportReadableReportTxt(profileNameInput || report.imported.fileName, report.fields)
                      )
                    }
                    className="inline-flex items-center justify-center gap-2 py-2 px-3 rounded-lg border border-slate-700 bg-[#171C28] hover:border-indigo-500 text-xs font-medium text-slate-200 cursor-pointer"
                  >
                    <Download className="w-3.5 h-3.5" />
                    Readable TXT Report
                  </button>
                </div>
              </>
            )}
          </div>

          <div className="lg:col-span-7 rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-4">
            <h2 className="text-sm font-semibold text-slate-100">Saved Local Profiles (SQLite)</h2>
            {profiles.length === 0 ? (
              <p className="text-xs text-slate-400">No profiles saved yet.</p>
            ) : (
              <div className="divide-y divide-slate-800">
                {profiles.map((p) => (
                  <div key={p.id} className="py-3 flex flex-wrap items-center justify-between gap-3">
                    <div className="space-y-0.5">
                      {renamingId === p.id ? (
                        <div className="flex items-center gap-2">
                          <input
                            type="text"
                            value={renameDraft}
                            onChange={(e) => setRenameDraft(e.target.value)}
                            className="rounded border border-slate-700 bg-[#171C28] px-2 py-1 text-xs text-slate-100"
                          />
                          <button
                            type="button"
                            onClick={() => void handleRenameProfile(p.id)}
                            className="text-xs text-indigo-400 font-medium cursor-pointer"
                          >
                            Save
                          </button>
                        </div>
                      ) : (
                        <div className="text-sm font-medium text-slate-100">{p.name}</div>
                      )}
                      <div className="text-xs text-slate-400 font-mono tabular-nums">
                        {p.game_id} · {p.field_count} fields · {new Date(p.updated_at).toLocaleDateString()}
                      </div>
                    </div>

                    <div className="flex items-center gap-2">
                      <button
                        type="button"
                        onClick={() => void handleLoadSavedProfile(p)}
                        className="px-3 py-1.5 rounded-md bg-[#171C28] hover:bg-indigo-600 text-xs text-slate-200 hover:text-white cursor-pointer"
                      >
                        Load
                      </button>
                      <button
                        type="button"
                        aria-label={`Rename ${p.name}`}
                        onClick={() => {
                          setRenamingId(p.id);
                          setRenameDraft(p.name);
                        }}
                        className="p-1.5 rounded-md border border-slate-800 hover:border-slate-600 text-slate-300 cursor-pointer"
                      >
                        <Pencil className="w-3.5 h-3.5" />
                      </button>
                      <button
                        type="button"
                        aria-label={`Duplicate ${p.name}`}
                        onClick={() => void handleDuplicateProfile(p.id)}
                        className="p-1.5 rounded-md border border-slate-800 hover:border-slate-600 text-slate-300 cursor-pointer"
                      >
                        <Copy className="w-3.5 h-3.5" />
                      </button>
                      <button
                        type="button"
                        aria-label={`Delete ${p.name}`}
                        onClick={() => void handleDeleteProfile(p.id)}
                        className="p-1.5 rounded-md border border-slate-800 hover:border-rose-500/60 text-rose-400 cursor-pointer"
                      >
                        <Trash2 className="w-3.5 h-3.5" />
                      </button>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      )}

      {/* TAB 6: GAME ADAPTERS */}
      {activeTab === 'adapters' && (
        <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">
          {SUPPORTED_GAME_ADAPTERS.map((adapter) => (
            <div key={adapter.id} className="rounded-xl border border-slate-800 bg-[#0F131B] p-5 space-y-2.5">
              <div className="flex items-center justify-between gap-2">
                <h3 className="text-sm font-semibold text-slate-100">{adapter.name}</h3>
                <span
                  className={`text-xs font-medium ${
                    adapter.supported ? 'text-emerald-400' : 'text-slate-400'
                  }`}
                >
                  {adapter.statusLabel}
                </span>
              </div>
              <p className="text-xs text-slate-400 leading-relaxed">{adapter.formatSummary}</p>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
