export type DetectedFormatKind =
  | 'PlainJsonObject'
  | 'PlainJsonTupleArray'
  | 'RobloxRivalsReversedShifted'
  | 'Base64Encoded'
  | 'HexEncoded'
  | 'ReversedText'
  | 'KeyValuePlainText'
  | 'EncryptedOrOpaque'
  | 'InvalidOrEmpty';

export type ConfigValueType =
  | 'Boolean'
  | 'Number'
  | 'String'
  | 'ColorHex'
  | 'NullLike'
  | 'Unknown';

export type MeaningConfidence = 'Confirmed' | 'Inferred' | 'Unknown';

export interface ImportedConfigFile {
  fileName: string;
  byteLength: number;
  detectedEncoding: string;
  rawText: string;
  sha256Hex: string;
}

export interface FormatDetectionResult {
  formatKind: DetectedFormatKind;
  confidence: number;
  summary: string;
  isEncryptedOrUnsupported: boolean;
}

export interface DecodeStepRecord {
  name: string;
  description: string;
}

export interface DecodePipelineResult {
  success: boolean;
  decodedText: string;
  appliedSteps: DecodeStepRecord[];
  isEncryptedOrUnsupported: boolean;
  explanation: string;
  errorMessage?: string;
}

export interface ParsedConfigEntry {
  index: number;
  key: string;
  rawValue: unknown;
  displayValue: string;
  valueType: ConfigValueType;
  isNullLike: boolean;
}

export interface ParseResult {
  success: boolean;
  structureType: string;
  entries: ParsedConfigEntry[];
  errorMessage?: string;
}

export interface AnalyzedConfigField {
  index: number;
  key: string;
  category: string;
  rawValue: unknown;
  displayValue: string;
  interpretedValue: string;
  valueType: ConfigValueType;
  isNullLike: boolean;
  isEnabledState: boolean | null;
  description: string;
  knownRange: string | null;
  confidence: MeaningConfidence;
  isKnownField: boolean;
}

export interface FullAnalysisReport {
  imported: ImportedConfigFile;
  detection: FormatDetectionResult;
  decode: DecodePipelineResult;
  parse: ParseResult;
  adapterId: string;
  adapterName: string;
  fields: AnalyzedConfigField[];
}

export type DiffStatus = 'Added' | 'Removed' | 'Modified' | 'Identical';

export interface ConfigFieldDiff {
  key: string;
  category: string;
  status: DiffStatus;
  leftValue: string | null;
  rightValue: string | null;
  isUnknownKey: boolean;
}

export interface ConfigComparisonReport {
  addedCount: number;
  removedCount: number;
  modifiedCount: number;
  identicalCount: number;
  unknownCount: number;
  diffs: ConfigFieldDiff[];
}

export interface GameAdapterDescriptor {
  id: string;
  name: string;
  supported: boolean;
  statusLabel: string;
  formatSummary: string;
}
