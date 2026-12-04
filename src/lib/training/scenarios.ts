export type ScenarioKind =
  | 'Gridshot'
  | 'Microshot'
  | 'Sixshot'
  | 'Flicking'
  | 'Tracking'
  | 'ReactiveTracking'
  | 'TargetSwitching'
  | 'Precision'
  | 'SpeedTraining'
  | 'Custom';

export interface ScenarioConfig {
  id: ScenarioKind;
  name: string;
  category: 'Flicking' | 'Tracking' | 'Switching' | 'Speed' | 'Custom';
  description: string;
  durationSeconds: number;
  targetSize: number; // sphere radius in world units (meters)
  targetSpeed: number; // world units/sec
  spawnRate: number; // targets per second
  targetDistance: number; // meters from player
  targetCount: number;
  difficulty: 'Beginner' | 'Standard' | 'Hard' | 'Master' | 'Custom';
  isTrackingMode: boolean;
  useLatticePositions: boolean;
}

export const SCENARIO_PRESETS: ScenarioConfig[] = [
  {
    id: 'Gridshot',
    name: 'Gridshot',
    category: 'Speed',
    description: 'High-tempo 3-target acquisition across a structured 5x3 spatial lattice.',
    durationSeconds: 60,
    targetSize: 0.62,
    targetSpeed: 0,
    spawnRate: 8,
    targetDistance: 14,
    targetCount: 3,
    difficulty: 'Standard',
    isTrackingMode: false,
    useLatticePositions: true,
  },
  {
    id: 'Microshot',
    name: 'Microshot',
    category: 'Flicking',
    description: 'Tight micro-corrections on compact targets to sharpen fingertip precision.',
    durationSeconds: 60,
    targetSize: 0.25,
    targetSpeed: 0,
    spawnRate: 6,
    targetDistance: 15,
    targetCount: 1,
    difficulty: 'Hard',
    isTrackingMode: false,
    useLatticePositions: false,
  },
  {
    id: 'Sixshot',
    name: 'Sixshot',
    category: 'Flicking',
    description: 'Six simultaneous distant precision targets rewarding clean pathing.',
    durationSeconds: 60,
    targetSize: 0.28,
    targetSpeed: 0,
    spawnRate: 8,
    targetDistance: 18,
    targetCount: 6,
    difficulty: 'Hard',
    isTrackingMode: false,
    useLatticePositions: false,
  },
  {
    id: 'Flicking',
    name: 'Flicking',
    category: 'Flicking',
    description: 'Wide-angle horizontal and vertical snaps across the full training arc.',
    durationSeconds: 60,
    targetSize: 0.46,
    targetSpeed: 0,
    spawnRate: 5,
    targetDistance: 14,
    targetCount: 2,
    difficulty: 'Standard',
    isTrackingMode: false,
    useLatticePositions: false,
  },
  {
    id: 'Tracking',
    name: 'Tracking',
    category: 'Tracking',
    description: 'Continuous smooth tracking along predictable horizontal and vertical arcs.',
    durationSeconds: 60,
    targetSize: 0.52,
    targetSpeed: 5.0,
    spawnRate: 1,
    targetDistance: 13,
    targetCount: 1,
    difficulty: 'Standard',
    isTrackingMode: true,
    useLatticePositions: false,
  },
  {
    id: 'ReactiveTracking',
    name: 'Reactive Tracking',
    category: 'Tracking',
    description: 'High-agility strafe reversals designed to challenge reaction latency.',
    durationSeconds: 60,
    targetSize: 0.45,
    targetSpeed: 7.4,
    spawnRate: 1,
    targetDistance: 12,
    targetCount: 1,
    difficulty: 'Hard',
    isTrackingMode: true,
    useLatticePositions: false,
  },
  {
    id: 'TargetSwitching',
    name: 'Target Switching',
    category: 'Switching',
    description: 'Eliminate multi-HP moving orbs and chain directly onto the next target.',
    durationSeconds: 60,
    targetSize: 0.50,
    targetSpeed: 4.2,
    spawnRate: 4,
    targetDistance: 15,
    targetCount: 4,
    difficulty: 'Standard',
    isTrackingMode: false,
    useLatticePositions: false,
  },
  {
    id: 'Precision',
    name: 'Precision',
    category: 'Flicking',
    description: 'Low-tolerance micro-orbs for steady crosshair placement and minimal overshoot.',
    durationSeconds: 60,
    targetSize: 0.20,
    targetSpeed: 1.4,
    spawnRate: 4,
    targetDistance: 19,
    targetCount: 3,
    difficulty: 'Master',
    isTrackingMode: false,
    useLatticePositions: false,
  },
  {
    id: 'SpeedTraining',
    name: 'Speed Training',
    category: 'Speed',
    description: 'Oversized targets tuned to break mouse acceleration and speed plateaus.',
    durationSeconds: 45,
    targetSize: 0.72,
    targetSpeed: 0,
    spawnRate: 12,
    targetDistance: 12,
    targetCount: 5,
    difficulty: 'Beginner',
    isTrackingMode: false,
    useLatticePositions: false,
  },
  {
    id: 'Custom',
    name: 'Custom Scenario',
    category: 'Custom',
    description: 'Fully parameterized scenario with user-defined target scale, velocity, and spawn rules.',
    durationSeconds: 60,
    targetSize: 0.48,
    targetSpeed: 2.5,
    spawnRate: 5,
    targetDistance: 14,
    targetCount: 3,
    difficulty: 'Custom',
    isTrackingMode: false,
    useLatticePositions: false,
  },
];

export function computeAccuracyPercent(hits: number, misses: number): number {
  const total = hits + misses;
  if (total <= 0) return 100;
  return Math.round((hits / total) * 10000) / 100;
}

export function computeHitsPerMinute(hits: number, elapsedSeconds: number): number {
  if (elapsedSeconds <= 0.25) return 0;
  return Math.round((hits / (elapsedSeconds / 60)) * 10) / 10;
}

export function computeHitPoints(isTracking: boolean, accuracyPercent: number): number {
  const base = isTracking ? 25 : 100;
  return Math.round(base * (0.5 + accuracyPercent / 100));
}

export const STANDARD_YAW_DEG_PER_COUNT = 0.022;

export function computeCmPer360(sensitivity: number, dpi: number, yawPerCount = STANDARD_YAW_DEG_PER_COUNT): number {
  if (sensitivity <= 0 || dpi <= 0 || yawPerCount <= 0) return 0;
  const countsFor360 = 360 / (sensitivity * yawPerCount);
  const inches = countsFor360 / dpi;
  return Math.round(inches * 2.54 * 100) / 100;
}
