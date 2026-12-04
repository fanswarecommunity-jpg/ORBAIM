import type { ConfigValueType, ParsedConfigEntry, ParseResult } from './types';

function classifyValue(value: unknown): {
  valueType: ConfigValueType;
  displayValue: string;
  isNullLike: boolean;
} {
  if (typeof value === 'boolean') {
    return { valueType: 'Boolean', displayValue: value ? 'true' : 'false', isNullLike: false };
  }
  if (typeof value === 'number' && Number.isFinite(value)) {
    return { valueType: 'Number', displayValue: String(value), isNullLike: false };
  }
  if (value === null || value === undefined) {
    return { valueType: 'NullLike', displayValue: 'null', isNullLike: true };
  }
  if (typeof value === 'string') {
    const lower = value.toLowerCase();
    if (lower === 'nil' || lower === 'null' || lower === 'none') {
      return { valueType: 'NullLike', displayValue: value, isNullLike: true };
    }
    if (/^#([0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$/.test(value)) {
      return { valueType: 'ColorHex', displayValue: value, isNullLike: false };
    }
    return { valueType: 'String', displayValue: value, isNullLike: false };
  }
  return { valueType: 'Unknown', displayValue: JSON.stringify(value), isNullLike: false };
}

function classifyPlainScalar(raw: string): {
  rawValue: unknown;
  valueType: ConfigValueType;
  displayValue: string;
  isNullLike: boolean;
} {
  const unquoted = raw.trim().replace(/^"(.*)"$/, '$1');
  if (unquoted.toLowerCase() === 'true') {
    return { rawValue: true, valueType: 'Boolean', displayValue: 'true', isNullLike: false };
  }
  if (unquoted.toLowerCase() === 'false') {
    return { rawValue: false, valueType: 'Boolean', displayValue: 'false', isNullLike: false };
  }
  if (/^-?\d+(\.\d+)?$/.test(unquoted)) {
    const num = Number(unquoted);
    return { rawValue: num, valueType: 'Number', displayValue: String(num), isNullLike: false };
  }
  const classified = classifyValue(unquoted);
  return { rawValue: unquoted, ...classified };
}

export function parseDecodedConfig(decodedText: string): ParseResult {
  if (!decodedText || !decodedText.trim()) {
    return {
      success: false,
      structureType: 'Empty',
      entries: [],
      errorMessage: 'Decoded content is empty.',
    };
  }

  const trimmed = decodedText.trim();

  if (trimmed.startsWith('[') || trimmed.startsWith('{')) {
    try {
      const parsed: unknown = JSON.parse(trimmed);

      if (Array.isArray(parsed)) {
        const entries: ParsedConfigEntry[] = [];
        for (let i = 0; i < parsed.length; i++) {
          const item = parsed[i];
          if (!Array.isArray(item) || item.length < 2 || typeof item[0] !== 'string') {
            return {
              success: false,
              structureType: 'InvalidJsonTupleArray',
              entries: [],
              errorMessage: `Expected [key, value] tuple at index ${i}.`,
            };
          }
          const c = classifyValue(item[1]);
          entries.push({
            index: i,
            key: item[0],
            rawValue: item[1],
            displayValue: c.displayValue,
            valueType: c.valueType,
            isNullLike: c.isNullLike,
          });
        }
        return { success: true, structureType: 'JsonTupleArray', entries };
      }

      if (parsed && typeof parsed === 'object') {
        const entries: ParsedConfigEntry[] = Object.entries(parsed as Record<string, unknown>).map(
          ([key, val], idx) => {
            const c = classifyValue(val);
            return {
              index: idx,
              key,
              rawValue: val,
              displayValue: c.displayValue,
              valueType: c.valueType,
              isNullLike: c.isNullLike,
            };
          }
        );
        return { success: true, structureType: 'JsonObject', entries };
      }
    } catch (err) {
      return {
        success: false,
        structureType: 'MalformedJson',
        entries: [],
        errorMessage: err instanceof Error ? `JSON parse error: ${err.message}` : 'Malformed JSON.',
      };
    }
  }

  // Plain key=value or key:value lines
  const lines = trimmed.split(/\r?\n/);
  const entries: ParsedConfigEntry[] = [];
  for (const rawLine of lines) {
    const line = rawLine.trim();
    if (!line || line.startsWith('#') || line.startsWith('//')) continue;
    const eqIdx = line.indexOf('=');
    const colIdx = line.indexOf(':');
    const sep = eqIdx > 0 ? eqIdx : colIdx;
    if (sep <= 0) {
      return {
        success: false,
        structureType: 'UnrecognizedText',
        entries: [],
        errorMessage: `Unable to parse key/value pair on line: "${line.slice(0, 60)}"`,
      };
    }
    const key = line.slice(0, sep).trim().replace(/^"(.*)"$/, '$1');
    const valStr = line.slice(sep + 1).trim();
    const classified = classifyPlainScalar(valStr);
    entries.push({
      index: entries.length,
      key,
      rawValue: classified.rawValue,
      displayValue: classified.displayValue,
      valueType: classified.valueType,
      isNullLike: classified.isNullLike,
    });
  }

  if (entries.length === 0) {
    return {
      success: false,
      structureType: 'Empty',
      entries: [],
      errorMessage: 'No configuration entries were extracted.',
    };
  }

  return { success: true, structureType: 'PlainKeyValue', entries };
}
