import test from 'node:test';
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';
import {
  analyzeRawConfigBytes,
  analyzeRawConfigText,
  compareAnalyzedConfigs,
  exportDecodedTupleJson,
  exportNormalizedConfigJson,
  exportReadableReportTxt,
} from './index';
import { parseDecodedConfig } from './parser';

const FIXTURE_PATH = path.resolve(
  process.cwd(),
  'public/assets/aistudio/configuraci_n__se_tiene_que_desifrar__d887d652.txt'
);

test('decodes supplied Roblox Rivals fixture accurately and preserves original input', async () => {
  const bytes = fs.readFileSync(FIXTURE_PATH);
  const report = await analyzeRawConfigBytes('configuraci_n__se_tiene_que_desifrar__d887d652.txt', bytes);

  assert.equal(report.imported.byteLength, bytes.byteLength);
  assert.ok(report.imported.rawText.startsWith('^^fvsu-#hojlojT'));
  assert.equal(report.detection.formatKind, 'RobloxRivalsReversedShifted');
  assert.equal(report.detection.isEncryptedOrUnsupported, false);
  assert.equal(report.decode.success, true);
  assert.equal(report.parse.success, true);
  assert.equal(report.parse.entries.length, 350);
  assert.equal(report.fields.length, 350);

  const sens = report.fields.find((f) => f.key === 'Camera Sensitivity');
  assert.ok(sens);
  assert.equal(sens.rawValue, 0.95);
  assert.equal(sens.valueType, 'Number');
  assert.equal(sens.confidence, 'Confirmed');

  const fov = report.fields.find((f) => f.key === 'Camera FOV');
  assert.ok(fov);
  assert.equal(fov.rawValue, 92);

  const dotColor = report.fields.find((f) => f.key === 'Crosshair Dot Color');
  assert.ok(dotColor);
  assert.equal(dotColor.rawValue, '#ffffff');
  assert.equal(dotColor.valueType, 'ColorHex');

  const autoSprint = report.fields.find((f) => f.key === 'Auto Sprint');
  assert.ok(autoSprint);
  assert.equal(autoSprint.rawValue, true);
  assert.equal(autoSprint.valueType, 'Boolean');
  assert.equal(autoSprint.isEnabledState, true);

  const nilBinding = report.fields.find((f) => f.key === 'Hotkey GamepadShoot2');
  assert.ok(nilBinding);
  assert.equal(nilBinding.displayValue, 'nil');
  assert.equal(nilBinding.valueType, 'NullLike');
  assert.equal(nilBinding.isNullLike, true);
});

test('preserves unknown keys without inventing explanations', async () => {
  const sample = JSON.stringify([
    ['Camera FOV', 100],
    ['Experimental Unknown Key 99', 'custom_val'],
  ]);
  const report = await analyzeRawConfigText('unknown_test.json', sample);

  assert.equal(report.parse.success, true);
  assert.equal(report.fields.length, 2);

  const unknown = report.fields.find((f) => f.key === 'Experimental Unknown Key 99');
  assert.ok(unknown);
  assert.equal(unknown.isKnownField, false);
  assert.equal(unknown.confidence, 'Unknown');
  assert.equal(unknown.category, 'Unknown');
  assert.match(unknown.description, /Unrecognized configuration key/);

  const exported = exportDecodedTupleJson(report.parse.entries);
  const reimported = await analyzeRawConfigText('reimport.json', exported);
  assert.equal(reimported.fields.length, 2);
  assert.equal(reimported.fields[1].key, 'Experimental Unknown Key 99');
});

test('rejects invalid, empty, corrupted, and encrypted-like inputs cleanly', async () => {
  const emptyReport = await analyzeRawConfigText('empty.txt', '   ');
  assert.equal(emptyReport.detection.formatKind, 'InvalidOrEmpty');
  assert.equal(emptyReport.decode.success, false);

  const encryptedReport = await analyzeRawConfigText('secret.bin', 'x9!kP2#mQ8$vL1@zR7*wN4');
  assert.equal(encryptedReport.detection.isEncryptedOrUnsupported, true);
  assert.equal(encryptedReport.decode.success, false);
  assert.match(encryptedReport.decode.explanation, /cannot be decrypted without the key/i);

  const corruptedJson = parseDecodedConfig('[["Camera FOV",');
  assert.equal(corruptedJson.success, false);
  assert.equal(corruptedJson.structureType, 'MalformedJson');
});

test('supports Base64, Hex, Reversed JSON, and Comparison diffing', async () => {
  const plain = JSON.stringify([
    ['Camera Sensitivity', 1.1],
    ['Auto Sprint', false],
  ]);
  const b64 = Buffer.from(plain, 'utf8').toString('base64');
  const b64Report = await analyzeRawConfigText('b64.txt', b64);
  assert.equal(b64Report.detection.formatKind, 'Base64Encoded');
  assert.equal(b64Report.fields.length, 2);

  const hex = Buffer.from(plain, 'utf8').toString('hex');
  const hexReport = await analyzeRawConfigText('hex.txt', hex);
  assert.equal(hexReport.detection.formatKind, 'HexEncoded');
  assert.equal(hexReport.fields.length, 2);

  const modReport = await analyzeRawConfigText(
    'mod.json',
    JSON.stringify([
      ['Camera Sensitivity', 0.95],
      ['Auto Sprint', false],
      ['Added Field', 123],
    ])
  );

  const diff = compareAnalyzedConfigs(b64Report.fields, modReport.fields);
  assert.equal(diff.modifiedCount, 1);
  assert.equal(diff.identicalCount, 1);
  assert.equal(diff.addedCount, 1);
  assert.equal(diff.removedCount, 0);
  assert.equal(diff.unknownCount, 1);

  const normalized = exportNormalizedConfigJson('Test Profile', modReport.fields);
  assert.match(normalized, /Test Profile/);
  const txt = exportReadableReportTxt('Test Profile', modReport.fields);
  assert.match(txt, /Camera Sensitivity/);
});
