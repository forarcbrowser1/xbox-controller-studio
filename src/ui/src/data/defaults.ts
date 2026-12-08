import {
  ActionOption,
  ControlBinding,
  ControlId,
  Profile,
  StickModeOption,
  StudioSettings,
} from '../types/studio';

export const CONTROL_IDS: ControlId[] = [
  'A',
  'B',
  'X',
  'Y',
  'LB',
  'RB',
  'LT',
  'RT',
  'LS',
  'RS',
  'DPAD_UP',
  'DPAD_DOWN',
  'DPAD_LEFT',
  'DPAD_RIGHT',
  'BACK',
  'START',
];

export const CONTROL_DISPLAY_NAMES: Record<ControlId, string> = {
  A: 'A',
  B: 'B',
  X: 'X',
  Y: 'Y',
  LB: 'LB (Left Bumper)',
  RB: 'RB (Right Bumper)',
  LT: 'LT (Left Trigger)',
  RT: 'RT (Right Trigger)',
  LS: 'LS (Left Stick Click)',
  RS: 'RS (Right Stick Click)',
  DPAD_UP: 'D-Pad Up',
  DPAD_DOWN: 'D-Pad Down',
  DPAD_LEFT: 'D-Pad Left',
  DPAD_RIGHT: 'D-Pad Right',
  BACK: 'View (Back)',
  START: 'Menu (Start)',
};

export const CONTROL_SHORT_NAMES: Record<ControlId, string> = {
  A: 'A',
  B: 'B',
  X: 'X',
  Y: 'Y',
  LB: 'LB',
  RB: 'RB',
  LT: 'LT',
  RT: 'RT',
  LS: 'LS',
  RS: 'RS',
  DPAD_UP: 'D-PAD_UP',
  DPAD_DOWN: 'D-PAD_DOWN',
  DPAD_LEFT: 'D-PAD_LEFT',
  DPAD_RIGHT: 'D-PAD_RIGHT',
  BACK: 'BACK',
  START: 'START',
};

export const CONTROL_GUIDES: Record<ControlId, string> = {
  A: 'Primary click. Hold A + move Right Stick to drag the map or look 360 in Street View.',
  B: 'Exit Street View or close active side panels (Escape by default).',
  X: 'Context menu / Right-click anywhere on the map or desktop.',
  Y: 'Toggle browser fullscreen (F11) for immersive Street View.',
  LB: 'Hold LB + move Right Stick to 3D Rotate & Tilt in Google Maps (Ctrl+Drag).',
  RB: 'Ergonomic Left-Click. Hold RB with your index finger while looking around with Right Stick.',
  LT: 'Analog trigger — pulls Zoom Out (Mouse Wheel Down) while held.',
  RT: 'Analog trigger — pulls Zoom In (Mouse Wheel Up) while held.',
  LS: 'Left Thumbstick click. Stick direction pans the map or walks/turns in Street View.',
  RS: 'Right Thumbstick click. Hold RS + move stick to 3D Orbit & Tilt in Google Earth (Middle-Drag).',
  DPAD_UP: 'Step forward in Street View or pan map up.',
  DPAD_DOWN: 'Step backward in Street View or pan map down.',
  DPAD_LEFT: 'Turn left in Street View or pan map left.',
  DPAD_RIGHT: 'Turn right in Street View or pan map right.',
  START: 'Pause or resume controller input anytime (handy before launching PC games).',
  BACK: 'View / Back button. Assign any shortcut you want.',
};

export const STICK_MODES: StickModeOption[] = [
  { code: 'mouse', label: 'Mouse Cursor' },
  { code: 'arrows', label: 'Arrow Keys (Pan Map / Street View)' },
  { code: 'wasd', label: 'WASD Keys' },
  { code: 'scroll', label: 'Scroll Wheel (Zoom In / Out)' },
  { code: 'none', label: 'Disabled' },
];

export const ACTION_CATALOG: ActionOption[] = [
  { code: 'none', label: 'Disabled (None)', category: 'None' },

  { code: 'left_click', label: 'Left Mouse Click / Hold to Drag', category: 'Mouse', holdCapable: true },
  { code: 'left_double_click', label: 'Double Left Click', category: 'Mouse', holdCapable: false },
  { code: 'right_click', label: 'Right Mouse Click', category: 'Mouse', holdCapable: true },
  { code: 'middle_click', label: 'Middle Click (Earth 3D Orbit & Tilt)', category: 'Mouse', holdCapable: true },
  { code: 'ctrl_left_drag', label: 'Ctrl + Left Drag (Maps 3D Rotate & Tilt)', category: 'Mouse', holdCapable: true },
  { code: 'shift_left_drag', label: 'Shift + Left Drag', category: 'Mouse', holdCapable: true },
  { code: 'wheel_up', label: 'Scroll Up (Zoom In)', category: 'Mouse', holdCapable: true },
  { code: 'wheel_down', label: 'Scroll Down (Zoom Out)', category: 'Mouse', holdCapable: true },
  { code: 'wheel_left', label: 'Horizontal Scroll Left', category: 'Mouse', holdCapable: true },
  { code: 'wheel_right', label: 'Horizontal Scroll Right', category: 'Mouse', holdCapable: true },

  { code: 'key:VK_UP', label: 'Key: Up Arrow (Forward / Pan Up)', category: 'Keys', holdCapable: true },
  { code: 'key:VK_DOWN', label: 'Key: Down Arrow (Back / Pan Down)', category: 'Keys', holdCapable: true },
  { code: 'key:VK_LEFT', label: 'Key: Left Arrow (Turn / Pan Left)', category: 'Keys', holdCapable: true },
  { code: 'key:VK_RIGHT', label: 'Key: Right Arrow (Turn / Pan Right)', category: 'Keys', holdCapable: true },
  { code: 'key:VK_ESCAPE', label: 'Key: Escape (Exit Street View)', category: 'Keys', holdCapable: true },
  { code: 'key:VK_F11', label: 'Key: F11 (Toggle Fullscreen)', category: 'Keys', holdCapable: true },
  { code: 'key:VK_SPACE', label: 'Key: Space', category: 'Keys', holdCapable: true },
  { code: 'key:VK_RETURN', label: 'Key: Enter', category: 'Keys', holdCapable: true },
  { code: 'key:VK_TAB', label: 'Key: Tab', category: 'Keys', holdCapable: true },
  { code: 'key:VK_BACK', label: 'Key: Backspace', category: 'Keys', holdCapable: true },
  { code: 'key:VK_LWIN', label: 'Key: Windows Key', category: 'Keys', holdCapable: true },
  { code: 'key:VK_N', label: 'Key: N (Reset North in Earth)', category: 'Keys', holdCapable: true },
  { code: 'key:VK_R', label: 'Key: R (Reset View in Earth)', category: 'Keys', holdCapable: true },
  { code: 'key:VK_HOME', label: 'Key: Home', category: 'Keys', holdCapable: true },
  { code: 'key:VK_END', label: 'Key: End', category: 'Keys', holdCapable: true },
  { code: 'key:VK_PRIOR', label: 'Key: Page Up', category: 'Keys', holdCapable: true },
  { code: 'key:VK_NEXT', label: 'Key: Page Down', category: 'Keys', holdCapable: true },
  { code: 'key:VK_DELETE', label: 'Key: Delete', category: 'Keys', holdCapable: true },
  { code: 'key:VK_MEDIA_PLAY_PAUSE', label: 'Media: Play / Pause', category: 'Keys', holdCapable: true },
  { code: 'key:VK_MEDIA_NEXT_TRACK', label: 'Media: Next Track', category: 'Keys', holdCapable: true },
  { code: 'key:VK_MEDIA_PREV_TRACK', label: 'Media: Previous Track', category: 'Keys', holdCapable: true },
  { code: 'key:VK_VOLUME_UP', label: 'Volume Up', category: 'Keys', holdCapable: true },
  { code: 'key:VK_VOLUME_DOWN', label: 'Volume Down', category: 'Keys', holdCapable: true },
  { code: 'key:VK_VOLUME_MUTE', label: 'Volume Mute', category: 'Keys', holdCapable: true },

  { code: 'shortcut:ALT+TAB', label: 'Shortcut: Switch Window (Alt + Tab)', category: 'Shortcuts' },
  { code: 'shortcut:WIN+TAB', label: 'Shortcut: Task View (Win + Tab)', category: 'Shortcuts' },
  { code: 'shortcut:ALT+LEFT', label: 'Shortcut: Browser Back (Alt + Left)', category: 'Shortcuts' },
  { code: 'shortcut:ALT+RIGHT', label: 'Shortcut: Browser Forward (Alt + Right)', category: 'Shortcuts' },
  { code: 'shortcut:CTRL+TAB', label: 'Shortcut: Next Tab (Ctrl + Tab)', category: 'Shortcuts' },
  { code: 'shortcut:CTRL+SHIFT+TAB', label: 'Shortcut: Prev Tab (Ctrl + Shift + Tab)', category: 'Shortcuts' },
  { code: 'shortcut:CTRL+W', label: 'Shortcut: Close Tab (Ctrl + W)', category: 'Shortcuts' },
  { code: 'shortcut:CTRL+T', label: 'Shortcut: New Tab (Ctrl + T)', category: 'Shortcuts' },
  { code: 'shortcut:CTRL+C', label: 'Shortcut: Copy (Ctrl + C)', category: 'Shortcuts' },
  { code: 'shortcut:CTRL+V', label: 'Shortcut: Paste (Ctrl + V)', category: 'Shortcuts' },
  { code: 'shortcut:CTRL+Z', label: 'Shortcut: Undo (Ctrl + Z)', category: 'Shortcuts' },
  { code: 'shortcut:WIN+D', label: 'Shortcut: Show Desktop (Win + D)', category: 'Shortcuts' },
  { code: 'shortcut:WIN+LEFT', label: 'Shortcut: Snap Window Left (Win + Left)', category: 'Shortcuts' },
  { code: 'shortcut:WIN+RIGHT', label: 'Shortcut: Snap Window Right (Win + Right)', category: 'Shortcuts' },
  { code: 'shortcut:ALT+F4', label: 'Shortcut: Close Window (Alt + F4)', category: 'Shortcuts' },

  { code: 'toggle_pause', label: 'Pause / Resume Controller', category: 'Studio' },
  { code: 'profile_next', label: 'Cycle to Next Profile', category: 'Studio' },
  { code: 'profile_prev', label: 'Cycle to Previous Profile', category: 'Studio' },
];

export function cursorSpeedToSlider(cursorSpeed: number): number {
  const raw = Math.round(((cursorSpeed - 4.0) / 45.0) * 100.0);
  return Math.max(1, Math.min(100, raw));
}

export function sliderToCursorSpeed(sliderValue: number): number {
  const clamped = Math.max(1, Math.min(100, Math.round(sliderValue)));
  return Number((4.0 + (clamped / 100.0) * 45.0).toFixed(2));
}

export function formatActionLabel(code: string, catalog: ActionOption[] = ACTION_CATALOG): string {
  const hit = catalog.find((item) => item.code === code);
  if (hit) return hit.label;
  if (code.startsWith('key:')) {
    return `Key: ${code.slice(4).replace(/^VK_/, '')}`;
  }
  if (code.startsWith('shortcut:')) {
    return `Shortcut: ${code.slice(9).replace(/VK_/g, '')}`;
  }
  return code;
}

function makeBindings(overrides: Partial<Record<ControlId, Partial<ControlBinding>>>): Record<ControlId, ControlBinding> {
  const base = {} as Record<ControlId, ControlBinding>;
  for (const id of CONTROL_IDS) {
    const ov = overrides[id] ?? {};
    base[id] = {
      shortPress: ov.shortPress ?? 'none',
      longPress: ov.longPress ?? 'none',
      doublePress: ov.doublePress ?? 'none',
    };
  }
  return base;
}

export function createDefaultMapsEarthProfile(): Profile {
  return {
    id: 'default-maps-earth',
    name: 'Google Maps & Street View',
    description: 'Pre-configured for 2D map panning, 3D tilt/orbit, zooming, and 360 Street View.',
    isBuiltIn: true,
    autoSwitchRules: [
      { processName: '', titleContains: 'Google Maps' },
      { processName: '', titleContains: 'Google Earth' },
    ],
    cursorSpeed: 22.0,
    leftDeadzone: 9500,
    rightDeadzone: 7000,
    leftStickMode: 'arrows',
    rightStickMode: 'mouse',
    leftStickCurve: 1.7,
    rightStickCurve: 1.7,
    invertLeftY: false,
    invertRightY: false,
    bindings: makeBindings({
      A: { shortPress: 'left_click' },
      B: { shortPress: 'key:VK_ESCAPE' },
      X: { shortPress: 'right_click' },
      Y: { shortPress: 'key:VK_F11' },
      LB: { shortPress: 'ctrl_left_drag' },
      RB: { shortPress: 'left_click' },
      LT: { shortPress: 'wheel_down' },
      RT: { shortPress: 'wheel_up' },
      LS: { shortPress: 'none' },
      RS: { shortPress: 'middle_click' },
      DPAD_UP: { shortPress: 'key:VK_UP' },
      DPAD_DOWN: { shortPress: 'key:VK_DOWN' },
      DPAD_LEFT: { shortPress: 'key:VK_LEFT' },
      DPAD_RIGHT: { shortPress: 'key:VK_RIGHT' },
      START: { shortPress: 'toggle_pause' },
      BACK: { shortPress: 'none' },
    }),
    combos: [
      {
        id: 'combo-task-switcher',
        name: 'Task Switcher',
        buttons: ['LB', 'A'],
        action: 'shortcut:ALT+TAB',
        enabled: true,
      },
    ],
  };
}

export function createSeedProfiles(): Profile[] {
  return [
    createDefaultMapsEarthProfile(),
    {
      id: 'windows-desktop',
      name: 'Windows Desktop & Browser',
      description: 'Full Windows navigation, tab switching, scrolling, and pointer control.',
      isBuiltIn: true,
      autoSwitchRules: [{ processName: 'explorer', titleContains: '' }],
      cursorSpeed: 24.25,
      leftDeadzone: 8500,
      rightDeadzone: 6500,
      leftStickMode: 'scroll',
      rightStickMode: 'mouse',
      leftStickCurve: 1.7,
      rightStickCurve: 1.7,
      invertLeftY: false,
      invertRightY: false,
      bindings: makeBindings({
        A: { shortPress: 'left_click' },
        B: { shortPress: 'shortcut:ALT+LEFT' },
        X: { shortPress: 'right_click' },
        Y: { shortPress: 'shortcut:WIN+TAB' },
        LB: { shortPress: 'shortcut:CTRL+SHIFT+TAB' },
        RB: { shortPress: 'shortcut:CTRL+TAB' },
        LT: { shortPress: 'wheel_down' },
        RT: { shortPress: 'wheel_up' },
        LS: { shortPress: 'middle_click' },
        RS: { shortPress: 'left_double_click' },
        DPAD_UP: { shortPress: 'key:VK_UP' },
        DPAD_DOWN: { shortPress: 'key:VK_DOWN' },
        DPAD_LEFT: { shortPress: 'key:VK_LEFT' },
        DPAD_RIGHT: { shortPress: 'key:VK_RIGHT' },
        BACK: { shortPress: 'shortcut:ALT+TAB' },
        START: { shortPress: 'toggle_pause' },
      }),
      combos: [],
    },
    {
      id: 'media-presentation',
      name: 'Media & Presentation',
      description: 'Couch-friendly playback, volume triggers, slide stepping, and fullscreen.',
      isBuiltIn: true,
      autoSwitchRules: [],
      cursorSpeed: 19.75,
      leftDeadzone: 9000,
      rightDeadzone: 7000,
      leftStickMode: 'arrows',
      rightStickMode: 'mouse',
      leftStickCurve: 1.7,
      rightStickCurve: 1.7,
      invertLeftY: false,
      invertRightY: false,
      bindings: makeBindings({
        A: { shortPress: 'key:VK_MEDIA_PLAY_PAUSE' },
        B: { shortPress: 'key:VK_ESCAPE' },
        X: { shortPress: 'key:VK_VOLUME_MUTE' },
        Y: { shortPress: 'key:VK_F11' },
        LB: { shortPress: 'key:VK_MEDIA_PREV_TRACK' },
        RB: { shortPress: 'key:VK_MEDIA_NEXT_TRACK' },
        LT: { shortPress: 'key:VK_VOLUME_DOWN' },
        RT: { shortPress: 'key:VK_VOLUME_UP' },
        LS: { shortPress: 'none' },
        RS: { shortPress: 'left_click' },
        DPAD_UP: { shortPress: 'key:VK_UP' },
        DPAD_DOWN: { shortPress: 'key:VK_DOWN' },
        DPAD_LEFT: { shortPress: 'key:VK_LEFT' },
        DPAD_RIGHT: { shortPress: 'key:VK_RIGHT' },
        BACK: { shortPress: 'shortcut:ALT+TAB' },
        START: { shortPress: 'toggle_pause' },
      }),
      combos: [],
    },
  ];
}

export function createDefaultSettings(): StudioSettings {
  return {
    schemaVersion: 2,
    activeProfileId: 'default-maps-earth',
    defaultProfileId: 'default-maps-earth',
    autoApplyLive: false,
    autoSelectPressedInput: true,
    autoSwitchByWindow: false,
    controllerSlot: 0,
    triggerThreshold: 40,
    longPressMs: 450,
    doublePressMs: 280,
    chordArmingMs: 45,
    startMinimizedToTray: false,
    accessibility: {
      reducedMotion: false,
      highContrastFocus: false,
      largeText: false,
    },
  };
}
