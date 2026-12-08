export type ControlId =
  | 'A'
  | 'B'
  | 'X'
  | 'Y'
  | 'LB'
  | 'RB'
  | 'LT'
  | 'RT'
  | 'LS'
  | 'RS'
  | 'DPAD_UP'
  | 'DPAD_DOWN'
  | 'DPAD_LEFT'
  | 'DPAD_RIGHT'
  | 'BACK'
  | 'START';

export type BindingSlot = 'shortPress' | 'longPress' | 'doublePress';

export type StickModeCode = 'mouse' | 'arrows' | 'wasd' | 'scroll' | 'none';

export type NavTab = 'mapping' | 'settings' | 'profiles' | 'about';

export type ToastLevel = 'info' | 'success' | 'warning' | 'error';

export interface ControlBinding {
  shortPress: string;
  longPress: string;
  doublePress: string;
}

export interface ComboBinding {
  id: string;
  name: string;
  buttons: ControlId[];
  action: string;
  enabled: boolean;
}

export interface AutoSwitchRule {
  processName: string;
  titleContains: string;
}

export interface Profile {
  id: string;
  name: string;
  description: string;
  isBuiltIn: boolean;
  autoSwitchRules: AutoSwitchRule[];
  cursorSpeed: number;
  leftDeadzone: number;
  rightDeadzone: number;
  leftStickMode: StickModeCode;
  rightStickMode: StickModeCode;
  leftStickCurve: number;
  rightStickCurve: number;
  invertLeftY: boolean;
  invertRightY: boolean;
  bindings: Record<ControlId, ControlBinding>;
  combos: ComboBinding[];
}

export interface AccessibilitySettings {
  reducedMotion: boolean;
  highContrastFocus: boolean;
  largeText: boolean;
}

export interface StudioSettings {
  schemaVersion: number;
  activeProfileId: string;
  defaultProfileId: string;
  autoApplyLive: boolean;
  autoSelectPressedInput: boolean;
  autoSwitchByWindow: boolean;
  controllerSlot: number;
  triggerThreshold: number;
  longPressMs: number;
  doublePressMs: number;
  chordArmingMs: number;
  startMinimizedToTray: boolean;
  accessibility: AccessibilitySettings;
}

export interface ActionOption {
  code: string;
  label: string;
  category: 'None' | 'Mouse' | 'Keys' | 'Shortcuts' | 'Studio';
  holdCapable?: boolean;
}

export interface StickModeOption {
  code: StickModeCode;
  label: string;
}

export interface TelemetryFrame {
  connected: boolean;
  slot: number;
  paused: boolean;
  packetNumber: number;
  pollingHz: number;
  activeControls: ControlId[];
  activeCombos: string[];
  triggers: {
    lt: number;
    rt: number;
  };
  sticks: {
    lx: number;
    ly: number;
    rx: number;
    ry: number;
    lxNorm: number;
    lyNorm: number;
    rxNorm: number;
    ryNorm: number;
  };
  activeWindow: {
    title: string;
    processName: string;
  };
  autoSwitchedProfileId?: string | null;
  heldOsInputs: string[];
}

export interface DiagnosticEvent {
  id: string;
  timestampUtc: string;
  kind: string;
  message: string;
}

export interface DiagnosticsSnapshot {
  events: DiagnosticEvent[];
  xinputCalls: number;
  sendInputCalls: number;
  disconnectCount: number;
  lastError: string | null;
}

export interface ToastMessage {
  id: string;
  level: ToastLevel;
  title: string;
  message: string;
}

export interface ControllerStatus {
  connected: boolean;
  slot: number;
  deviceName: string;
  pollingHz: number;
}

export interface InitStatePayload {
  appVersion: string;
  settings: StudioSettings;
  profiles: Profile[];
  activeProfileId: string;
  defaultProfileId: string;
  startupEnabled: boolean;
  paused: boolean;
  actionCatalog: ActionOption[];
  stickModes: StickModeOption[];
  controlGuides: Record<ControlId, string>;
  controllerStatus: ControllerStatus;
}

export interface CapturedKeyPayload {
  controlId: ControlId;
  slot: BindingSlot | 'combo';
  comboId?: string;
  actionCode: string;
  label: string;
  cancelled: boolean;
}

export interface ConfigAppliedPayload {
  success: boolean;
  profileId: string;
  savedAtUtc: string;
  message: string;
}

export interface ProfilesUpdatedPayload {
  profiles: Profile[];
  activeProfileId: string;
  defaultProfileId: string;
}

export interface WindowStateChangedPayload {
  isMaximized: boolean;
}

export interface IpcEnvelope<T = unknown> {
  type: string;
  requestId?: string;
  payload: T;
}
