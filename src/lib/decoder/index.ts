import { detectConfigFormat } from './detector';
import { importConfigFromBytes, importConfigFromText } from './importer';
import { parseDecodedConfig } from './parser';
import { runDecoderPipeline } from './pipeline';
import { analyzeWithRobloxRivalsAdapter } from './robloxRivalsAdapter';
import type {
  AnalyzedConfigField,
  ConfigComparisonReport,
  ConfigFieldDiff,
  FullAnalysisReport,
  ParsedConfigEntry,
} from './types';

export async function analyzeRawConfigText(fileName: string, rawText: string): Promise<FullAnalysisReport> {
  const imported = await importConfigFromText(fileName, rawText);
  const detection = detectConfigFormat(imported.rawText);
  const decode = runDecoderPipeline(imported.rawText, detection);
  const parse = decode.success
    ? parseDecodedConfig(decode.decodedText)
    : {
        success: false,
        structureType: 'NotParsed',
        entries: [],
        errorMessage: decode.errorMessage,
      };
  const fields = parse.success ? analyzeWithRobloxRivalsAdapter(parse.entries) : [];

  return {
    imported,
    detection,
    decode,
    parse,
    adapterId: 'roblox-rivals',
    adapterName: 'Roblox Rivals',
    fields,
  };
}

export async function analyzeRawConfigBytes(fileName: string, bytes: Uint8Array): Promise<FullAnalysisReport> {
  const imported = await importConfigFromBytes(fileName, bytes);
  const detection = detectConfigFormat(imported.rawText);
  const decode = runDecoderPipeline(imported.rawText, detection);
  const parse = decode.success
    ? parseDecodedConfig(decode.decodedText)
    : {
        success: false,
        structureType: 'NotParsed',
        entries: [],
        errorMessage: decode.errorMessage,
      };
  const fields = parse.success ? analyzeWithRobloxRivalsAdapter(parse.entries) : [];

  return {
    imported,
    detection,
    decode,
    parse,
    adapterId: 'roblox-rivals',
    adapterName: 'Roblox Rivals',
    fields,
  };
}

export function compareAnalyzedConfigs(
  left: AnalyzedConfigField[],
  right: AnalyzedConfigField[]
): ConfigComparisonReport {
  const leftMap = new Map<string, AnalyzedConfigField>();
  const rightMap = new Map<string, AnalyzedConfigField>();
  for (const f of left) leftMap.set(f.key, f);
  for (const f of right) rightMap.set(f.key, f);

  const allKeys = Array.from(new Set([...leftMap.keys(), ...rightMap.keys()])).sort((a, b) =>
    a.localeCompare(b)
  );

  const diffs: ConfigFieldDiff[] = [];
  let addedCount = 0;
  let removedCount = 0;
  let modifiedCount = 0;
  let identicalCount = 0;
  let unknownCount = 0;

  for (const key of allKeys) {
    const l = leftMap.get(key);
    const r = rightMap.get(key);

    if (!l && r) {
      addedCount++;
      if (!r.isKnownField) unknownCount++;
      diffs.push({
        key,
        category: r.category,
        status: 'Added',
        leftValue: null,
        rightValue: r.displayValue,
        isUnknownKey: !r.isKnownField,
      });
    } else if (l && !r) {
      removedCount++;
      if (!l.isKnownField) unknownCount++;
      diffs.push({
        key,
        category: l.category,
        status: 'Removed',
        leftValue: l.displayValue,
        rightValue: null,
        isUnknownKey: !l.isKnownField,
      });
    } else if (l && r) {
      const same = l.displayValue === r.displayValue;
      if (same) identicalCount++;
      else modifiedCount++;
      if (!l.isKnownField || !r.isKnownField) unknownCount++;
      diffs.push({
        key,
        category: l.category,
        status: same ? 'Identical' : 'Modified',
        leftValue: l.displayValue,
        rightValue: r.displayValue,
        isUnknownKey: !l.isKnownField || !r.isKnownField,
      });
    }
  }

  return {
    addedCount,
    removedCount,
    modifiedCount,
    identicalCount,
    unknownCount,
    diffs,
  };
}

export function exportDecodedTupleJson(entries: ParsedConfigEntry[]): string {
  return JSON.stringify(
    entries.map((e) => [e.key, e.rawValue]),
    null,
    2
  );
}

export function exportNormalizedConfigJson(profileName: string, fields: AnalyzedConfigField[]): string {
  return JSON.stringify(
    {
      profileName,
      exportedAtUtc: new Date().toISOString(),
      totalFields: fields.length,
      fields: fields.map((f) => ({
        index: f.index,
        key: f.key,
        category: f.category,
        value: f.rawValue,
        valueType: f.valueType,
        isNullLike: f.isNullLike,
        confidence: f.confidence,
        isKnownField: f.isKnownField,
        description: f.description,
      })),
    },
    null,
    2
  );
}

export function exportReadableReportTxt(profileName: string, fields: AnalyzedConfigField[]): string {
  const lines: string[] = [
    `ORBAIM Configuration Report — ${profileName}`,
    `Generated: ${new Date().toISOString()}`,
    `Total Fields: ${fields.length}`,
    '============================================================',
  ];

  const grouped = new Map<string, AnalyzedConfigField[]>();
  for (const field of fields) {
    const arr = grouped.get(field.category) ?? [];
    arr.push(field);
    grouped.set(field.category, arr);
  }

  for (const [category, items] of grouped.entries()) {
    lines.push('', `[${category}]`);
    for (const item of items) {
      lines.push(`  - ${item.key}: ${item.interpretedValue} (${item.valueType}, ${item.confidence})`);
    }
  }

  return lines.join('\n');
}
