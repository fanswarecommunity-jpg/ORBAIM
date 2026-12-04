import type { FormatDetectionResult } from './types';

function isHexString(s: string): boolean {
  return s.length >= 8 && s.length % 2 === 0 && /^[0-9a-fA-F]+$/.test(s);
}

function isLikelyBase64(s: string): boolean {
  return s.length >= 8 && s.length % 4 === 0 && /^[A-Za-z0-9+/]+={0,2}$/.test(s);
}

export function detectConfigFormat(rawText: string): FormatDetectionResult {
  if (!rawText || !rawText.trim()) {
    return {
      formatKind: 'InvalidOrEmpty',
      confidence: 1.0,
      summary: 'Input is empty or contains only whitespace.',
      isEncryptedOrUnsupported: false,
    };
  }

  const trimmed = rawText.trim();

  if (trimmed.startsWith('[') && trimmed.endsWith(']')) {
    return {
      formatKind: 'PlainJsonTupleArray',
      confidence: 0.96,
      summary: 'Detected un-obfuscated JSON [key, value] tuple array.',
      isEncryptedOrUnsupported: false,
    };
  }

  if (trimmed.startsWith('{') && trimmed.endsWith('}')) {
    return {
      formatKind: 'PlainJsonObject',
      confidence: 0.96,
      summary: 'Detected standard JSON object configuration.',
      isEncryptedOrUnsupported: false,
    };
  }

  // Roblox Rivals reversible obfuscation: reversed string of +1 ASCII-shifted JSON tuple array
  // Produces leading '^^' and trailing '\\\\' with '#-^' delimiters.
  if (trimmed.startsWith('^^') || trimmed.endsWith('\\\\') || trimmed.includes('#-^')) {
    return {
      formatKind: 'RobloxRivalsReversedShifted',
      confidence: 0.98,
      summary: 'Detected reversed + ASCII character-shifted (+1 encoded / -1 decode) tuple array signature.',
      isEncryptedOrUnsupported: false,
    };
  }

  if ((trimmed.startsWith('}') && trimmed.endsWith('{')) || (trimmed.startsWith(']]') && trimmed.endsWith('[['))) {
    return {
      formatKind: 'ReversedText',
      confidence: 0.9,
      summary: 'Detected reversed JSON text.',
      isEncryptedOrUnsupported: false,
    };
  }

  if (isHexString(trimmed)) {
    return {
      formatKind: 'HexEncoded',
      confidence: 0.85,
      summary: 'Detected hexadecimal-encoded payload.',
      isEncryptedOrUnsupported: false,
    };
  }

  if (isLikelyBase64(trimmed)) {
    return {
      formatKind: 'Base64Encoded',
      confidence: 0.8,
      summary: 'Detected Base64-encoded payload.',
      isEncryptedOrUnsupported: false,
    };
  }

  if (trimmed.includes('\n') && (trimmed.includes('=') || trimmed.includes(':'))) {
    return {
      formatKind: 'KeyValuePlainText',
      confidence: 0.75,
      summary: 'Detected line-delimited plain text key/value configuration.',
      isEncryptedOrUnsupported: false,
    };
  }

  return {
    formatKind: 'EncryptedOrOpaque',
    confidence: 0,
    summary:
      'Format does not match any supported reversible encoding. If the file uses true encryption, ORBAIM cannot decrypt it without the required key or authorized method.',
    isEncryptedOrUnsupported: true,
  };
}
