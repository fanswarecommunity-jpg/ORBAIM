import test from 'node:test';
import assert from 'node:assert/strict';
import {
  computeAccuracyPercent,
  computeCmPer360,
  computeHitPoints,
  computeHitsPerMinute,
  SCENARIO_PRESETS,
} from './scenarios';

test('includes all 10 required aim training scenarios', () => {
  const names = SCENARIO_PRESETS.map((s) => s.id);
  for (const required of [
    'Gridshot',
    'Microshot',
    'Sixshot',
    'Flicking',
    'Tracking',
    'ReactiveTracking',
    'TargetSwitching',
    'Precision',
    'SpeedTraining',
    'Custom',
  ]) {
    assert.ok(names.includes(required as (typeof names)[number]), `Missing scenario: ${required}`);
  }
});

test('computes accuracy, hits per minute, score, and cm/360 accurately', () => {
  assert.equal(computeAccuracyPercent(0, 0), 100);
  assert.equal(computeAccuracyPercent(45, 5), 90);
  assert.equal(computeHitsPerMinute(120, 60), 120);
  assert.equal(computeHitPoints(false, 100), 150);
  assert.equal(computeCmPer360(1.0, 800), 51.95);
});
