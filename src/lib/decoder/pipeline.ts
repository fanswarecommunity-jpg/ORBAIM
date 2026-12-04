import type { DecodePipelineResult, DecodeStepRecord, FormatDetectionResult } from './types';

export interface TextTransformStep {
  name: string;
  description: string;
  apply(input: string): string;
}

export class ReverseStringTransform implements TextTransformStep {
  name = 'Reverse String';
  description = 'Reverses character sequence from end to start.';
  apply(input: string): string {
    return Array.from(input).reverse().join('');
  }
}

export class AsciiShiftTransform implements TextTransformStep {
  name: string;
  description: string;
  private offset: number;

  constructor(offset: number) {
    this.offset = offset;
    const sign = offset >= 0 ? `+${offset}` : `${offset}`;
    this.name = `ASCII Character Shift (${sign})`;
    this.description = `Shifts every character code point by ${sign}.`;
  }

  apply(input: string): string {
    let out = '';
    for (let i = 0; i < input.length; i++) {
      out += String.fromCharCode(input.charCodeAt(i) + this.offset);
    }
    return out;
  }
}

export class Base64DecodeTransform implements TextTransformStep {
  name = 'Base64 Decode';
  description = 'Decodes Base64 characters into UTF-8 text.';
  apply(input: string): string {
    const clean = input.trim();
    const binary = atob(clean);
    const bytes = new Uint8Array(binary.length);
    for (let i = 0; i < binary.length; i++) {
      bytes[i] = binary.charCodeAt(i);
    }
    return new TextDecoder('utf-8', { fatal: true }).decode(bytes);
  }
}

export class HexDecodeTransform implements TextTransformStep {
  name = 'Hexadecimal Decode';
  description = 'Decodes hexadecimal byte pairs into UTF-8 text.';
  apply(input: string): string {
    const clean = input.trim();
    const bytes = new Uint8Array(clean.length / 2);
    for (let i = 0; i < bytes.length; i++) {
      bytes[i] = parseInt(clean.slice(i * 2, i * 2 + 2), 16);
    }
    return new TextDecoder('utf-8', { fatal: true }).decode(bytes);
  }
}

export function runDecoderPipeline(
  rawText: string,
  detection: FormatDetectionResult,
  overrideShift?: number
): DecodePipelineResult {
  if (detection.formatKind === 'InvalidOrEmpty') {
    return {
      success: false,
      decodedText: '',
      appliedSteps: [],
      isEncryptedOrUnsupported: false,
      explanation: 'Input is empty; nothing to decode.',
      errorMessage: 'Empty configuration input.',
    };
  }

  if (detection.isEncryptedOrUnsupported && overrideShift === undefined) {
    return {
      success: false,
      decodedText: '',
      appliedSteps: [],
      isEncryptedOrUnsupported: true,
      explanation:
        'This file does not match a known reversible obfuscation. If encrypted with a secret key, it cannot be decrypted without the key or authorized method.',
      errorMessage: 'Unrecognized or encrypted format.',
    };
  }

  const steps: TextTransformStep[] = [];
  if (overrideShift !== undefined) {
    steps.push(new ReverseStringTransform(), new AsciiShiftTransform(overrideShift));
  } else {
    switch (detection.formatKind) {
      case 'RobloxRivalsReversedShifted':
        steps.push(new ReverseStringTransform(), new AsciiShiftTransform(-1));
        break;
      case 'ReversedText':
        steps.push(new ReverseStringTransform());
        break;
      case 'Base64Encoded':
        steps.push(new Base64DecodeTransform());
        break;
      case 'HexEncoded':
        steps.push(new HexDecodeTransform());
        break;
      case 'PlainJsonObject':
      case 'PlainJsonTupleArray':
      case 'KeyValuePlainText':
        return {
          success: true,
          decodedText: rawText.trim(),
          appliedSteps: [
            {
              name: 'Identity (Plain Text)',
              description: 'Input was already readable without obfuscation.',
            },
          ],
          isEncryptedOrUnsupported: false,
          explanation: 'Parsed directly as readable configuration text without transformation.',
        };
    }
  }

  try {
    let current = rawText;
    const appliedSteps: DecodeStepRecord[] = [];
    for (const step of steps) {
      current = step.apply(current);
      appliedSteps.push({ name: step.name, description: step.description });
    }
    return {
      success: true,
      decodedText: current,
      appliedSteps,
      isEncryptedOrUnsupported: false,
      explanation: `Reversible deobfuscation succeeded using: ${appliedSteps.map((s) => s.name).join(' -> ')}. Note: this reverses character encoding/obfuscation rather than cryptographic encryption.`,
    };
  } catch (err) {
    return {
      success: false,
      decodedText: '',
      appliedSteps: [],
      isEncryptedOrUnsupported: false,
      explanation: 'Transformation failed because the input bytes/characters were malformed.',
      errorMessage: err instanceof Error ? err.message : 'Unknown decode error',
    };
  }
}
