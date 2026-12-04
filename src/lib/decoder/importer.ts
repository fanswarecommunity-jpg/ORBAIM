import type { ImportedConfigFile } from './types';

function toHex(buffer: ArrayBuffer): string {
  const bytes = new Uint8Array(buffer);
  let out = '';
  for (let i = 0; i < bytes.length; i++) {
    out += bytes[i].toString(16).padStart(2, '0');
  }
  return out;
}

function fnv1aFallbackHex(bytes: Uint8Array): string {
  let hash = 0x811c9dc5;
  for (let i = 0; i < bytes.length; i++) {
    hash ^= bytes[i];
    hash = Math.imul(hash, 0x01000193);
  }
  return (hash >>> 0).toString(16).padStart(8, '0');
}

export function detectEncodingAndDecodeBytes(bytes: Uint8Array): { encoding: string; text: string } {
  if (bytes.length >= 3 && bytes[0] === 0xef && bytes[1] === 0xbb && bytes[2] === 0xbf) {
    return { encoding: 'UTF-8 (BOM)', text: new TextDecoder('utf-8').decode(bytes.subarray(3)) };
  }
  if (bytes.length >= 2 && bytes[0] === 0xff && bytes[1] === 0xfe) {
    return { encoding: 'UTF-16 LE', text: new TextDecoder('utf-16le').decode(bytes.subarray(2)) };
  }
  if (bytes.length >= 2 && bytes[0] === 0xfe && bytes[1] === 0xff) {
    return { encoding: 'UTF-16 BE', text: new TextDecoder('utf-16be').decode(bytes.subarray(2)) };
  }

  try {
    const strict = new TextDecoder('utf-8', { fatal: true });
    const text = strict.decode(bytes);
    let asciiOnly = true;
    for (let i = 0; i < bytes.length; i++) {
      if (bytes[i] >= 0x80) {
        asciiOnly = false;
        break;
      }
    }
    return { encoding: asciiOnly ? 'ASCII / UTF-8' : 'UTF-8', text };
  } catch {
    return { encoding: 'Latin-1 / Binary-Safe', text: new TextDecoder('latin1').decode(bytes) };
  }
}

export async function importConfigFromBytes(fileName: string, bytes: Uint8Array): Promise<ImportedConfigFile> {
  const { encoding, text } = detectEncodingAndDecodeBytes(bytes);
  let sha256Hex: string;
  if (typeof globalThis.crypto !== 'undefined' && globalThis.crypto.subtle) {
    const copy = new Uint8Array(bytes.byteLength);
    copy.set(bytes);
    const digest = await globalThis.crypto.subtle.digest('SHA-256', copy.buffer);
    sha256Hex = toHex(digest);
  } else {
    sha256Hex = fnv1aFallbackHex(bytes);
  }

  return {
    fileName,
    byteLength: bytes.byteLength,
    detectedEncoding: encoding,
    rawText: text,
    sha256Hex,
  };
}

export async function importConfigFromText(fileName: string, rawText: string): Promise<ImportedConfigFile> {
  const bytes = new TextEncoder().encode(rawText);
  return importConfigFromBytes(fileName, bytes);
}
