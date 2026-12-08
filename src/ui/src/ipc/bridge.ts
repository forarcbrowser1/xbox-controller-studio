import {
  ACTION_CATALOG,
  CONTROL_GUIDES,
  createDefaultMapsEarthProfile,
  createDefaultSettings,
  createSeedProfiles,
  STICK_MODES,
} from '../data/defaults';
import {
  BindingSlot,
  CapturedKeyPayload,
  ConfigAppliedPayload,
  ControlId,
  DiagnosticsSnapshot,
  InitStatePayload,
  IpcEnvelope,
  Profile,
  ProfilesUpdatedPayload,
  StudioSettings,
  TelemetryFrame,
  ToastMessage,
  WindowStateChangedPayload,
} from '../types/studio';

export type HostEventMap = {
  initState: InitStatePayload;
  telemetryFrame: TelemetryFrame;
  capturedKey: CapturedKeyPayload;
  configApplied: ConfigAppliedPayload;
  profilesUpdated: ProfilesUpdatedPayload;
  diagnosticsUpdate: DiagnosticsSnapshot;
  toast: Omit<ToastMessage, 'id'>;
  windowStateChanged: WindowStateChangedPayload;
};

export type HostEventType = keyof HostEventMap;

export type HostEventListener<K extends HostEventType = HostEventType> = (
  payload: HostEventMap[K]
) => void;

interface WebView2Global {
  postMessage: (message: unknown) => void;
  addEventListener: (type: 'message', listener: (ev: MessageEvent) => void) => void;
  removeEventListener: (type: 'message', listener: (ev: MessageEvent) => void) => void;
}

declare global {
  interface Window {
    chrome?: {
      webview?: WebView2Global;
    };
  }
}

function browserKeyToVk(ev: KeyboardEvent): { vk: string; label: string } | null {
  const k = ev.key;
  if (['Control', 'Shift', 'Alt', 'Meta'].includes(k)) return null;
  if (k === ' ') return { vk: 'VK_SPACE', label: 'Space' };
  if (k === 'Enter') return { vk: 'VK_RETURN', label: 'Enter' };
  if (k === 'Tab') return { vk: 'VK_TAB', label: 'Tab' };
  if (k === 'Backspace') return { vk: 'VK_BACK', label: 'Backspace' };
  if (k === 'Escape') return { vk: 'VK_ESCAPE', label: 'Escape' };
  if (k === 'ArrowUp') return { vk: 'VK_UP', label: 'Up Arrow' };
  if (k === 'ArrowDown') return { vk: 'VK_DOWN', label: 'Down Arrow' };
  if (k === 'ArrowLeft') return { vk: 'VK_LEFT', label: 'Left Arrow' };
  if (k === 'ArrowRight') return { vk: 'VK_RIGHT', label: 'Right Arrow' };
  if (k === 'Home') return { vk: 'VK_HOME', label: 'Home' };
  if (k === 'End') return { vk: 'VK_END', label: 'End' };
  if (k === 'PageUp') return { vk: 'VK_PRIOR', label: 'Page Up' };
  if (k === 'PageDown') return { vk: 'VK_NEXT', label: 'Page Down' };
  if (k === 'Delete') return { vk: 'VK_DELETE', label: 'Delete' };
  if (k === 'Insert') return { vk: 'VK_INSERT', label: 'Insert' };
  if (/^F([1-9]|1[0-2])$/i.test(k)) {
    const upper = k.toUpperCase();
    return { vk: `VK_${upper}`, label: upper };
  }
  if (/^[a-z0-9]$/i.test(k)) {
    const upper = k.toUpperCase();
    return { vk: `VK_${upper}`, label: upper };
  }
  return null;
}

export class StudioBridge {
  private listeners = new Map<HostEventType, Set<HostEventListener<never>>>();
  private webviewHandler: ((ev: MessageEvent) => void) | null = null;
  private isMockMode = false;

  // Mock host state when running outside WebView2 (browser dev / Vitest)
  private mockSettings: StudioSettings = createDefaultSettings();
  private mockProfiles: Profile[] = createSeedProfiles();
  private mockStartupEnabled = false;
  private mockPaused = false;
  private mockMaximized = false;
  private mockTelemetryTimer: number | null = null;
  private mockPacketNumber = 1024;
  private mockCaptureCleanup: (() => void) | null = null;
  private mockDiagnostics: DiagnosticsSnapshot = {
    events: [
      {
        id: 'evt-boot',
        timestampUtc: new Date().toISOString(),
        kind: 'Connected',
        message: 'Xbox 360 Controller for Windows detected on Slot 0 (Mock Preview)',
      },
    ],
    xinputCalls: 120,
    sendInputCalls: 0,
    disconnectCount: 0,
    lastError: null,
  };

  constructor() {
    const webview = typeof window !== 'undefined' ? window.chrome?.webview : undefined;
    const forceMock =
      typeof window !== 'undefined' &&
      new URLSearchParams(window.location.search).get('mock') === '1';

    if (webview && !forceMock) {
      this.isMockMode = false;
      this.webviewHandler = (ev: MessageEvent) => {
        try {
          const parsed = typeof ev.data === 'string' ? JSON.parse(ev.data) : ev.data;
          if (parsed && typeof parsed.type === 'string') {
            this.emit(parsed.type as HostEventType, parsed.payload);
          }
        } catch {
          // Ignore malformed host frames
        }
      };
      webview.addEventListener('message', this.webviewHandler);
    } else {
      this.isMockMode = true;
    }
  }

  get runningInMockMode(): boolean {
    return this.isMockMode;
  }

  on<K extends HostEventType>(type: K, listener: HostEventListener<K>): () => void {
    let set = this.listeners.get(type);
    if (!set) {
      set = new Set();
      this.listeners.set(type, set);
    }
    set.add(listener as HostEventListener<never>);
    return () => {
      set?.delete(listener as HostEventListener<never>);
    };
  }

  private emit<K extends HostEventType>(type: K, payload: HostEventMap[K]): void {
    const set = this.listeners.get(type);
    if (!set) return;
    for (const fn of set) {
      (fn as HostEventListener<K>)(payload);
    }
  }

  send<T = unknown>(type: string, payload: T): void {
    const envelope: IpcEnvelope<T> = { type, payload };
    const webview = typeof window !== 'undefined' ? window.chrome?.webview : undefined;
    if (!this.isMockMode && webview) {
      webview.postMessage(JSON.stringify(envelope));
      return;
    }
    this.handleMockCommand(type, payload as Record<string, unknown>);
  }

  destroy(): void {
    const webview = typeof window !== 'undefined' ? window.chrome?.webview : undefined;
    if (this.webviewHandler && webview) {
      webview.removeEventListener('message', this.webviewHandler);
    }
    if (this.mockTelemetryTimer !== null && typeof window !== 'undefined') {
      window.clearInterval(this.mockTelemetryTimer);
      this.mockTelemetryTimer = null;
    }
    this.mockCaptureCleanup?.();
    this.mockCaptureCleanup = null;
  }

  private emitDiagnostics(): void {
    this.emit('diagnosticsUpdate', {
      ...this.mockDiagnostics,
      events: [...this.mockDiagnostics.events],
    });
  }

  private emitProfiles(): void {
    this.emit('profilesUpdated', {
      profiles: structuredClone(this.mockProfiles),
      activeProfileId: this.mockSettings.activeProfileId,
      defaultProfileId: this.mockSettings.defaultProfileId,
    });
  }

  private buildTelemetryFrame(overrides?: Partial<TelemetryFrame>): TelemetryFrame {
    this.mockPacketNumber += 1;
    return {
      connected: true,
      slot: this.mockSettings.controllerSlot,
      paused: this.mockPaused,
      packetNumber: this.mockPacketNumber,
      pollingHz: 100,
      activeControls: [],
      activeCombos: [],
      triggers: { lt: 0, rt: 0 },
      sticks: {
        lx: 0,
        ly: 0,
        rx: 0,
        ry: 0,
        lxNorm: 0,
        lyNorm: 0,
        rxNorm: 0,
        ryNorm: 0,
      },
      activeWindow: {
        title: 'Google Maps — Browser Preview',
        processName: 'chrome',
      },
      autoSwitchedProfileId: null,
      heldOsInputs: [],
      ...overrides,
    };
  }

  private startMockTelemetry(): void {
    if (this.mockTelemetryTimer !== null || typeof window === 'undefined') return;
    this.emit('telemetryFrame', this.buildTelemetryFrame());
    this.mockTelemetryTimer = window.setInterval(() => {
      this.mockDiagnostics.xinputCalls += 2;
      this.emit('telemetryFrame', this.buildTelemetryFrame());
    }, 100);
  }

  private handleMockCommand(type: string, payload: Record<string, unknown>): void {
    switch (type) {
      case 'uiReady': {
        this.emit('initState', {
          appVersion: '2.0.0',
          settings: structuredClone(this.mockSettings),
          profiles: structuredClone(this.mockProfiles),
          activeProfileId: this.mockSettings.activeProfileId,
          defaultProfileId: this.mockSettings.defaultProfileId,
          startupEnabled: this.mockStartupEnabled,
          paused: this.mockPaused,
          actionCatalog: ACTION_CATALOG,
          stickModes: STICK_MODES,
          controlGuides: CONTROL_GUIDES,
          controllerStatus: {
            connected: true,
            slot: this.mockSettings.controllerSlot,
            deviceName: 'Xbox 360 Controller for Windows',
            pollingHz: 100,
          },
        });
        this.emitProfiles();
        this.emitDiagnostics();
        this.startMockTelemetry();
        break;
      }

      case 'applyChanges':
      case 'previewDraft': {
        const profile = payload.profile as Profile | undefined;
        const settings = payload.settings as StudioSettings | undefined;
        if (settings) {
          this.mockSettings = structuredClone(settings);
        }
        if (profile) {
          const idx = this.mockProfiles.findIndex((p) => p.id === profile.id);
          if (idx >= 0) {
            this.mockProfiles[idx] = structuredClone(profile);
          }
        }
        if (type === 'applyChanges') {
          const savedAtUtc = new Date().toISOString();
          this.mockDiagnostics.events.unshift({
            id: `evt-${Date.now()}`,
            timestampUtc: savedAtUtc,
            kind: 'ConfigApplied',
            message: `Saved profile "${profile?.name ?? this.mockSettings.activeProfileId}"`,
          });
          this.emit('configApplied', {
            success: true,
            profileId: profile?.id ?? this.mockSettings.activeProfileId,
            savedAtUtc,
            message: 'Applied & saved',
          });
          this.emitProfiles();
          this.emitDiagnostics();
          this.emit('toast', {
            level: 'success',
            title: 'Changes Applied',
            message: `Saved "${profile?.name ?? 'Active Profile'}" and updated live mapping.`,
          });
        }
        break;
      }

      case 'resetDefaults': {
        const scope = payload.scope as 'all' | 'control';
        const controlId = payload.controlId as ControlId | undefined;
        const activeIdx = this.mockProfiles.findIndex(
          (p) => p.id === this.mockSettings.activeProfileId
        );
        const def = createDefaultMapsEarthProfile();
        if (activeIdx >= 0) {
          if (scope === 'control' && controlId) {
            this.mockProfiles[activeIdx].bindings[controlId] = structuredClone(
              def.bindings[controlId]
            );
          } else {
            this.mockProfiles[activeIdx] = {
              ...structuredClone(def),
              id: this.mockProfiles[activeIdx].id,
              name:
                this.mockProfiles[activeIdx].id === 'default-maps-earth'
                  ? def.name
                  : this.mockProfiles[activeIdx].name,
              isBuiltIn: this.mockProfiles[activeIdx].isBuiltIn,
            };
          }
        }
        this.emitProfiles();
        this.emit('configApplied', {
          success: true,
          profileId: this.mockSettings.activeProfileId,
          savedAtUtc: new Date().toISOString(),
          message:
            scope === 'control' && controlId
              ? `Reset ${controlId} to default`
              : 'Reset profile to defaults',
        });
        this.emit('toast', {
          level: 'info',
          title: 'Defaults Restored',
          message:
            scope === 'control' && controlId
              ? `Control ${controlId} restored to default binding.`
              : 'All mappings restored to Google Maps & Street View defaults.',
        });
        break;
      }

      case 'setPaused': {
        this.mockPaused = Boolean(payload.paused);
        this.emit('telemetryFrame', this.buildTelemetryFrame());
        this.emit('toast', {
          level: 'info',
          title: this.mockPaused ? 'Mapping Paused' : 'Mapping Active',
          message: this.mockPaused
            ? 'OS input injection paused. Live 3D diagnostics remain active.'
            : 'Controller OS mapping resumed.',
        });
        break;
      }

      case 'setStartupWithWindows': {
        this.mockStartupEnabled = Boolean(payload.enabled);
        this.emit('toast', {
          level: 'success',
          title: 'Startup Preference Updated',
          message: this.mockStartupEnabled
            ? 'Xbox Controller Studio will start with Windows.'
            : 'Removed from Windows startup.',
        });
        break;
      }

      case 'startCaptureKey': {
        const controlId = payload.controlId as ControlId;
        const slot = payload.slot as BindingSlot | 'combo';
        const comboId = payload.comboId as string | undefined;
        this.mockCaptureCleanup?.();
        if (typeof window === 'undefined') break;
        const onKeyDown = (ev: KeyboardEvent) => {
          ev.preventDefault();
          ev.stopPropagation();
          if (ev.key === 'Escape' && !ev.ctrlKey && !ev.altKey && !ev.shiftKey && !ev.metaKey) {
            this.mockCaptureCleanup?.();
            this.mockCaptureCleanup = null;
            this.emit('capturedKey', {
              controlId,
              slot,
              comboId,
              actionCode: '',
              label: '',
              cancelled: true,
            });
            return;
          }
          const parsed = browserKeyToVk(ev);
          if (!parsed) return;
          const mods: string[] = [];
          if (ev.ctrlKey) mods.push('CTRL');
          if (ev.shiftKey) mods.push('SHIFT');
          if (ev.altKey) mods.push('ALT');
          if (ev.metaKey) mods.push('WIN');
          const actionCode =
            mods.length > 0
              ? `shortcut:${mods.join('+')}+${parsed.vk.replace(/^VK_/, '')}`
              : `key:${parsed.vk}`;
          const label =
            mods.length > 0
              ? `Shortcut: ${mods.join(' + ')} + ${parsed.label}`
              : `Key: ${parsed.label}`;
          this.mockCaptureCleanup?.();
          this.mockCaptureCleanup = null;
          this.emit('capturedKey', {
            controlId,
            slot,
            comboId,
            actionCode,
            label,
            cancelled: false,
          });
        };
        window.addEventListener('keydown', onKeyDown, true);
        this.mockCaptureCleanup = () => {
          window.removeEventListener('keydown', onKeyDown, true);
        };
        break;
      }

      case 'cancelCaptureKey': {
        this.mockCaptureCleanup?.();
        this.mockCaptureCleanup = null;
        break;
      }

      case 'profileAction': {
        const action = payload.action as string;
        const profileId = payload.profileId as string | undefined;
        const name = payload.name as string | undefined;
        const copyFromId = payload.copyFromId as string | undefined;

        if (action === 'create') {
          const base =
            this.mockProfiles.find((p) => p.id === (copyFromId ?? this.mockSettings.activeProfileId)) ??
            createDefaultMapsEarthProfile();
          const newId = `profile-${Date.now()}`;
          const created: Profile = {
            ...structuredClone(base),
            id: newId,
            name: name?.trim() || `Custom Profile ${this.mockProfiles.length + 1}`,
            description: 'User custom controller profile.',
            isBuiltIn: false,
          };
          this.mockProfiles.push(created);
          this.mockSettings.activeProfileId = newId;
          this.emitProfiles();
          this.emit('toast', {
            level: 'success',
            title: 'Profile Created',
            message: `Switched to "${created.name}".`,
          });
        } else if (action === 'duplicate' && profileId) {
          const src = this.mockProfiles.find((p) => p.id === profileId);
          if (src) {
            const newId = `profile-${Date.now()}`;
            const dup: Profile = {
              ...structuredClone(src),
              id: newId,
              name: name?.trim() || `${src.name} (Copy)`,
              isBuiltIn: false,
            };
            this.mockProfiles.push(dup);
            this.mockSettings.activeProfileId = newId;
            this.emitProfiles();
            this.emit('toast', {
              level: 'success',
              title: 'Profile Duplicated',
              message: `Created "${dup.name}".`,
            });
          }
        } else if (action === 'rename' && profileId && name?.trim()) {
          const target = this.mockProfiles.find((p) => p.id === profileId);
          if (target) {
            target.name = name.trim();
            this.emitProfiles();
          }
        } else if (action === 'delete' && profileId) {
          if (this.mockProfiles.length <= 1) {
            this.emit('toast', {
              level: 'warning',
              title: 'Cannot Delete Profile',
              message: 'At least one profile must remain.',
            });
            break;
          }
          this.mockProfiles = this.mockProfiles.filter((p) => p.id !== profileId);
          if (this.mockSettings.activeProfileId === profileId) {
            this.mockSettings.activeProfileId = this.mockProfiles[0].id;
          }
          if (this.mockSettings.defaultProfileId === profileId) {
            this.mockSettings.defaultProfileId = this.mockProfiles[0].id;
          }
          this.emitProfiles();
          this.emit('toast', {
            level: 'info',
            title: 'Profile Deleted',
            message: 'Profile removed.',
          });
        } else if (action === 'switch' && profileId) {
          if (this.mockProfiles.some((p) => p.id === profileId)) {
            this.mockSettings.activeProfileId = profileId;
            this.emitProfiles();
          }
        } else if (action === 'setDefault' && profileId) {
          if (this.mockProfiles.some((p) => p.id === profileId)) {
            this.mockSettings.defaultProfileId = profileId;
            this.emitProfiles();
            this.emit('toast', {
              level: 'success',
              title: 'Default Profile Updated',
              message: 'This profile will load automatically on startup.',
            });
          }
        }
        break;
      }

      case 'profileImport': {
        const jsonContent = payload.jsonContent as string | undefined;
        if (!jsonContent) break;
        try {
          const parsed = JSON.parse(jsonContent) as Profile;
          if (!parsed || !parsed.name || !parsed.bindings) {
            throw new Error('Invalid profile JSON schema.');
          }
          const imported: Profile = {
            ...createDefaultMapsEarthProfile(),
            ...parsed,
            id: `imported-${Date.now()}`,
            isBuiltIn: false,
          };
          this.mockProfiles.push(imported);
          this.mockSettings.activeProfileId = imported.id;
          this.emitProfiles();
          this.emit('toast', {
            level: 'success',
            title: 'Profile Imported',
            message: `Imported "${imported.name}".`,
          });
        } catch (err) {
          this.emit('toast', {
            level: 'error',
            title: 'Import Failed',
            message: err instanceof Error ? err.message : 'Invalid profile JSON.',
          });
        }
        break;
      }

      case 'profileExport': {
        const profileId = payload.profileId as string;
        const target = this.mockProfiles.find((p) => p.id === profileId);
        if (target && typeof document !== 'undefined') {
          const blob = new Blob([JSON.stringify(target, null, 2)], {
            type: 'application/json',
          });
          const url = URL.createObjectURL(blob);
          const a = document.createElement('a');
          a.href = url;
          a.download = `${target.id}.json`;
          a.click();
          URL.revokeObjectURL(url);
          this.emit('toast', {
            level: 'success',
            title: 'Profile Exported',
            message: `Exported "${target.name}".`,
          });
        }
        break;
      }

      case 'diagnosticsAction': {
        const action = payload.action as string;
        if (action === 'clearLog') {
          this.mockDiagnostics.events = [];
          this.emitDiagnostics();
        } else if (action === 'testRumble') {
          this.mockDiagnostics.events.unshift({
            id: `evt-${Date.now()}`,
            timestampUtc: new Date().toISOString(),
            kind: 'RumbleTest',
            message: `Pulsed vibration motors on Slot ${this.mockSettings.controllerSlot} (300ms)`,
          });
          this.emitDiagnostics();
          this.emit('toast', {
            level: 'info',
            title: 'Vibration Test Sent',
            message: `Pulsed controller motors on Slot ${this.mockSettings.controllerSlot}.`,
          });
        } else if (action === 'setSlot') {
          const slot = Math.max(0, Math.min(3, Number(payload.slot ?? 0)));
          this.mockSettings.controllerSlot = slot;
          this.emit('telemetryFrame', this.buildTelemetryFrame({ slot }));
        }
        break;
      }

      case 'windowControl': {
        const action = payload.action as string;
        if (action === 'maximize') {
          this.mockMaximized = !this.mockMaximized;
          this.emit('windowStateChanged', { isMaximized: this.mockMaximized });
        }
        break;
      }
    }
  }
}

export const studioBridge = new StudioBridge();
