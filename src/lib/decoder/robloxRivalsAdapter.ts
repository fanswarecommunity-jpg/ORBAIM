import type {
  AnalyzedConfigField,
  GameAdapterDescriptor,
  MeaningConfidence,
  ParsedConfigEntry,
} from './types';

interface FieldDoc {
  category: string;
  description: string;
  knownRange: string | null;
  confidence: MeaningConfidence;
}

const KNOWN_ROBLOX_RIVALS_FIELDS: Record<string, FieldDoc> = {
  // Graphics
  'Shadows Disabled': {
    category: 'Graphics',
    description: 'Disables dynamic world and character shadows to improve frame pacing and visibility.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Textures Disabled': {
    category: 'Graphics',
    description: 'Replaces detailed surface textures with flat shading for higher FPS and reduced visual clutter.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Wraps Disabled': {
    category: 'Graphics',
    description: 'Disables weapon skin wraps across player viewmodels.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },

  // Camera
  'Camera Sensitivity': {
    category: 'Camera',
    description: 'Controls how much the camera rotates in response to mouse movement.',
    knownRange: '0.05 – 5.0',
    confidence: 'Confirmed',
  },
  'Camera Sensitivity ADS': {
    category: 'Camera',
    description: 'Sensitivity multiplier applied while aiming down sights (ADS).',
    knownRange: '0.05 – 5.0',
    confidence: 'Confirmed',
  },
  'Camera Sensitivity Scoped': {
    category: 'Camera',
    description: 'Sensitivity multiplier applied while looking through a magnified optic/scope.',
    knownRange: '0.05 – 5.0',
    confidence: 'Confirmed',
  },
  'Camera Sensitivity X': {
    category: 'Camera',
    description: 'Horizontal mouse sensitivity axis multiplier.',
    knownRange: '0.1 – 5.0',
    confidence: 'Confirmed',
  },
  'Camera Sensitivity Y': {
    category: 'Camera',
    description: 'Vertical mouse sensitivity axis multiplier.',
    knownRange: '0.1 – 5.0',
    confidence: 'Confirmed',
  },
  'Camera Inverted X': {
    category: 'Camera',
    description: 'Inverts horizontal camera rotation direction.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Camera Inverted Y': {
    category: 'Camera',
    description: 'Inverts vertical camera pitch direction.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Camera FOV': {
    category: 'Camera',
    description: 'Controls the field of view of the camera. A higher value generally shows more of the surrounding environment.',
    knownRange: '70 – 120',
    confidence: 'Confirmed',
  },
  'Camera FOV Effects': {
    category: 'Camera',
    description: 'Enables dynamic field-of-view widening or narrowing during sprints and abilities.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Camera Zoom Effects': {
    category: 'Camera',
    description: 'Controls the camera zoom transition intensity during ADS.',
    knownRange: '0.0 – 1.0',
    confidence: 'Confirmed',
  },
  'Camera Zoom Effects Scoped': {
    category: 'Camera',
    description: 'Controls the camera zoom transition intensity when scoped.',
    knownRange: '0.0 – 1.0',
    confidence: 'Confirmed',
  },
  'Camera Shake': {
    category: 'Camera',
    description: 'Toggles screen/camera shake from explosions, weapon recoil, or heavy impacts.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },

  // Audio
  'Master Volume': {
    category: 'Audio',
    description: 'Global audio output level scaling all game sound channels.',
    knownRange: '0.0 – 1.0',
    confidence: 'Confirmed',
  },
  'Music Volume': {
    category: 'Audio',
    description: 'Volume multiplier for lobby and match music.',
    knownRange: '0.0 – 1.0',
    confidence: 'Confirmed',
  },
  'Finisher Volume': {
    category: 'Audio',
    description: 'Volume multiplier for elimination finisher sound effects.',
    knownRange: '0.0 – 1.0',
    confidence: 'Confirmed',
  },
  'Mute Finishers From Others': {
    category: 'Audio',
    description: 'Silences finisher sound effects triggered by other players.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Emote Volume': {
    category: 'Audio',
    description: 'Volume multiplier for player emote audio.',
    knownRange: '0.0 – 1.0',
    confidence: 'Confirmed',
  },
  'Mute Emotes From Others': {
    category: 'Audio',
    description: 'Silences emote audio triggered by other players.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Other Volume': {
    category: 'Audio',
    description: 'Volume multiplier for miscellaneous UI and ambient audio cues.',
    knownRange: '0.0 – 1.0',
    confidence: 'Confirmed',
  },

  // Gameplay
  'Auto Sprint': {
    category: 'Gameplay',
    description: 'Automatically enters sprint whenever moving forward without holding the Sprint key.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Easy Slide': {
    category: 'Gameplay',
    description: 'Enables streamlined slide activation from movement/crouch inputs.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Toggle Aim': {
    category: 'Gameplay',
    description: 'Switches Aim Down Sights from hold-to-aim to click-to-toggle.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Toggle Crouch': {
    category: 'Gameplay',
    description: 'Switches crouch from hold-to-crouch to toggle.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Toggle Sprint': {
    category: 'Gameplay',
    description: 'Switches sprint from hold-to-sprint to toggle.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Projectile Smoothing': {
    category: 'Gameplay',
    description: 'Interpolates projectile trajectories visually to smooth network jitter.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Damage Numbers': {
    category: 'Gameplay',
    description: 'Displays floating numeric damage feedback when hitting targets.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Damage Numbers Color': {
    category: 'Gameplay',
    description: 'Hex color applied to standard hit damage numbers.',
    knownRange: 'Hex (#RRGGBB)',
    confidence: 'Confirmed',
  },
  'Damage Numbers Critical Color': {
    category: 'Gameplay',
    description: 'Hex color applied to critical/headshot damage numbers.',
    knownRange: 'Hex (#RRGGBB)',
    confidence: 'Confirmed',
  },
  'Damage Flashing': {
    category: 'Gameplay',
    description: 'Visual flash style shown on targets when taking damage.',
    knownRange: 'Outline / Off / Flash',
    confidence: 'Confirmed',
  },
  'Accessible Flashes': {
    category: 'Gameplay',
    description: 'Reduces intense strobe/hit-flash effects for visual comfort.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Scroll Equip': {
    category: 'Gameplay',
    description: 'Allows cycling equipped weapons using the mouse scroll wheel.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Pings': {
    category: 'Gameplay',
    description: 'Enables teammate spatial ping markers.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'ViewModel Highlight': {
    category: 'Gameplay',
    description: 'Applies edge highlight styling on the first-person weapon viewmodel.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },

  // Crosshair
  'Crosshair Disabled': {
    category: 'Crosshair',
    description: 'Completely hides the custom crosshair reticle.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Crosshair Scale': {
    category: 'Crosshair',
    description: 'Uniform scale multiplier applied to all crosshair components.',
    knownRange: '0.25 – 3.0',
    confidence: 'Confirmed',
  },
  'Crosshair Rotation': {
    category: 'Crosshair',
    description: 'Rotates the crosshair bars around the center point in degrees.',
    knownRange: '0 – 360°',
    confidence: 'Confirmed',
  },
  'Crosshair Static': {
    category: 'Crosshair',
    description: 'Keeps crosshair spread fixed instead of expanding during movement or recoil.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Crosshair Dot Enabled': {
    category: 'Crosshair',
    description: 'Toggles visibility of the central crosshair dot.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Crosshair Dot Color': {
    category: 'Crosshair',
    description: 'Hex color of the central crosshair dot.',
    knownRange: 'Hex (#RRGGBB)',
    confidence: 'Confirmed',
  },
  'Crosshair Dot Thickness': {
    category: 'Crosshair',
    description: 'Controls the thickness of the central crosshair dot.',
    knownRange: '1 – 16 px',
    confidence: 'Confirmed',
  },
  'Crosshair Circle Enabled': {
    category: 'Crosshair',
    description: 'Toggles visibility of the circular outer crosshair ring.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Crosshair Circle Size': {
    category: 'Crosshair',
    description: 'Controls the diameter/radius size of the crosshair circle.',
    knownRange: '1 – 64 px',
    confidence: 'Confirmed',
  },
  'Crosshair Outline Enabled': {
    category: 'Crosshair',
    description: 'Draws a contrasting border outline around crosshair lines and dot.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
  'Crosshair Hitmarker Enabled': {
    category: 'Crosshair',
    description: 'Shows an angled hitmarker flash around the reticle upon landing a shot.',
    knownRange: 'true / false',
    confidence: 'Confirmed',
  },
};

function inferStructuredKey(key: string): FieldDoc | null {
  if (key.startsWith('Hotkey MouseKeyboard')) {
    return {
      category: 'Controls',
      description: `Mouse/keyboard binding slot for '${key.slice('Hotkey MouseKeyboard'.length)}'.`,
      knownRange: 'KeyCode / MouseButton / nil',
      confidence: 'Inferred',
    };
  }
  if (key.startsWith('Hotkey Gamepad')) {
    return {
      category: 'Controls',
      description: `Gamepad controller binding slot for '${key.slice('Hotkey Gamepad'.length)}'.`,
      knownRange: 'Gamepad button / nil',
      confidence: 'Inferred',
    };
  }
  if (key.startsWith('MobileButton ')) {
    return {
      category: 'Controls',
      description: `Touch/mobile HUD button parameter (${key.slice('MobileButton '.length)}).`,
      knownRange: null,
      confidence: 'Inferred',
    };
  }
  if (key.startsWith('Crosshair ')) {
    return {
      category: 'Crosshair',
      description: `Crosshair sub-property configuring '${key.slice('Crosshair '.length)}'.`,
      knownRange: null,
      confidence: 'Inferred',
    };
  }
  if (
    key.includes('HUD') ||
    key.startsWith('Hotbar ') ||
    key.startsWith('Equipped Weapon ') ||
    key.endsWith('Display') ||
    key === 'Keybinds Interface' ||
    key === 'Pick Weapons List' ||
    key === 'Equipment Background' ||
    key === 'PlayerList Leaderstat'
  ) {
    return {
      category: 'HUD & Interface',
      description: `Interface layout or visibility option for '${key}'.`,
      knownRange: null,
      confidence: 'Inferred',
    };
  }
  if (
    key.startsWith('Staff Team ') ||
    key === 'Bounty Rewards Disabled' ||
    key === 'Notifications Delivery' ||
    key === 'Challenge Requests' ||
    key === 'Party Invites' ||
    key === 'Receive Gifts'
  ) {
    return {
      category: 'Social & Account',
      description: `Lobby, social, or moderation setting '${key}'.`,
      knownRange: null,
      confidence: 'Inferred',
    };
  }
  if (
    key.startsWith('Gamepad ') ||
    key === 'Control Scheme' ||
    key.startsWith('Double Tap Shoot') ||
    key === 'Auto Jump' ||
    key === 'Easy Slide Mobile' ||
    key.startsWith('Easy Quick Attack') ||
    key.startsWith('Keep Quick Attack') ||
    key.startsWith('Aim Assist') ||
    key.startsWith('Auto Shoot') ||
    key === 'Left Handed Touch Controls' ||
    key === 'Opaque Buttons While Scoped' ||
    key === 'Mobile Buttons Transparency' ||
    key === 'Camera Mobile Button Sinking' ||
    key === 'Touch Button Ammo' ||
    key === 'Third Person Access'
  ) {
    return {
      category: 'Controls',
      description: `Input or platform control behavior setting '${key}'.`,
      knownRange: null,
      confidence: 'Inferred',
    };
  }
  if (key.startsWith('Damage ') || key === 'Hide Teammate Icons' || key === 'ViewModel Aiming' || key === 'Aiming Hides Muzzle Flashes') {
    return {
      category: 'Gameplay',
      description: `Gameplay combat feedback setting '${key}'.`,
      knownRange: null,
      confidence: 'Inferred',
    };
  }

  return null;
}

export function analyzeWithRobloxRivalsAdapter(entries: ParsedConfigEntry[]): AnalyzedConfigField[] {
  return entries.map((entry) => {
    const known = KNOWN_ROBLOX_RIVALS_FIELDS[entry.key];
    const inferred = known ? null : inferStructuredKey(entry.key);
    const doc = known ?? inferred;

    const interpretedValue = entry.isNullLike ? 'Unbound / Not Set (nil)' : entry.displayValue;
    const isEnabledState =
      entry.valueType === 'Boolean' && typeof entry.rawValue === 'boolean'
        ? entry.key.toLowerCase().includes('disabled')
          ? !entry.rawValue
          : entry.rawValue
        : null;

    if (!doc) {
      return {
        index: entry.index,
        key: entry.key,
        category: 'Unknown',
        rawValue: entry.rawValue,
        displayValue: entry.displayValue,
        interpretedValue,
        valueType: entry.valueType,
        isNullLike: entry.isNullLike,
        isEnabledState,
        description:
          'Unrecognized configuration key. ORBAIM does not fabricate meanings for undocumented fields and preserves this value verbatim.',
        knownRange: null,
        confidence: 'Unknown',
        isKnownField: false,
      };
    }

    return {
      index: entry.index,
      key: entry.key,
      category: doc.category,
      rawValue: entry.rawValue,
      displayValue: entry.displayValue,
      interpretedValue,
      valueType: entry.valueType,
      isNullLike: entry.isNullLike,
      isEnabledState,
      description: doc.description,
      knownRange: doc.knownRange,
      confidence: doc.confidence,
      isKnownField: true,
    };
  });
}

export const SUPPORTED_GAME_ADAPTERS: GameAdapterDescriptor[] = [
  {
    id: 'roblox-rivals',
    name: 'Roblox Rivals',
    supported: true,
    statusLabel: 'Active & Verified',
    formatSummary: 'Reversed string + ASCII (-1) shift -> JSON [key, value] tuple array.',
  },
  {
    id: 'roblox-generic',
    name: 'Other Roblox Experiences',
    supported: false,
    statusLabel: 'Planned Adapter',
    formatSummary: 'Per-experience export formats vary; generic JSON/key-value inspection available.',
  },
  {
    id: 'cs2',
    name: 'Counter-Strike 2',
    supported: false,
    statusLabel: 'Planned Adapter',
    formatSummary: 'Plain-text Source 2 CFG / ConVar format (adapter scheduled).',
  },
  {
    id: 'valorant',
    name: 'VALORANT',
    supported: false,
    statusLabel: 'Planned Adapter',
    formatSummary: 'INI / Riot local settings structure (adapter scheduled).',
  },
  {
    id: 'fortnite',
    name: 'Fortnite',
    supported: false,
    statusLabel: 'Planned Adapter',
    formatSummary: 'Unreal GameUserSettings.ini format (adapter scheduled).',
  },
];
