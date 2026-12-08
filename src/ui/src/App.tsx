import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  ACTION_CATALOG,
  CONTROL_GUIDES,
  createDefaultMapsEarthProfile,
  createDefaultSettings,
  createSeedProfiles,
  STICK_MODES,
} from './data/defaults';
import { StudioBridge, studioBridge } from './ipc/bridge';
import {
  ActionOption,
  AutoSwitchRule,
  BindingSlot,
  ControlId,
  DiagnosticsSnapshot,
  NavTab,
  Profile,
  StickModeOption,
  StudioSettings,
  TelemetryFrame,
  ToastMessage,
} from './types/studio';
import { AboutView } from './components/AboutView';
import { ConfigPanel } from './components/ConfigPanel';
import { DiagnosticsDrawer } from './components/DiagnosticsDrawer';
import { Header } from './components/Header';
import { MappingWorkspace } from './components/MappingWorkspace';
import { NavRail } from './components/NavRail';
import { ProfilesView } from './components/ProfilesView';
import { SettingsView } from './components/SettingsView';
import { ToastContainer } from './components/ToastContainer';

const INITIAL_TELEMETRY: TelemetryFrame = {
  connected: false,
  slot: 0,
  paused: false,
  packetNumber: 0,
  pollingHz: 0,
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
  activeWindow: { title: '', processName: '' },
  autoSwitchedProfileId: null,
  heldOsInputs: [],
};

interface AppProps {
  bridge?: StudioBridge;
}

export const App: React.FC<AppProps> = ({ bridge = studioBridge }) => {
  const [appVersion, setAppVersion] = useState('2.0.0');
  const [activeTab, setActiveTab] = useState<NavTab>('mapping');
  const [selectedControl, setSelectedControl] = useState<ControlId>('A');

  const [settings, setSettings] = useState<StudioSettings>(() => createDefaultSettings());
  const [profiles, setProfiles] = useState<Profile[]>(() => createSeedProfiles());
  const [activeProfileId, setActiveProfileId] = useState('default-maps-earth');
  const [defaultProfileId, setDefaultProfileId] = useState('default-maps-earth');

  const [startupEnabled, setStartupEnabled] = useState(false);
  const [paused, setPaused] = useState(false);
  const [isMaximized, setIsMaximized] = useState(false);

  const [actionCatalog, setActionCatalog] = useState<ActionOption[]>(ACTION_CATALOG);
  const [stickModes, setStickModes] = useState<StickModeOption[]>(STICK_MODES);
  const [controlGuides, setControlGuides] = useState<Record<ControlId, string>>(CONTROL_GUIDES);

  const [telemetry, setTelemetry] = useState<TelemetryFrame>(INITIAL_TELEMETRY);
  const [telemetryActivity, setTelemetryActivity] = useState(0);
  const telemetryRef = useRef<TelemetryFrame>(INITIAL_TELEMETRY);
  const prevPressedRef = useRef<Set<ControlId>>(new Set());
  const activeProfileIdRef = useRef(activeProfileId);
  activeProfileIdRef.current = activeProfileId;

  const [diagnostics, setDiagnostics] = useState<DiagnosticsSnapshot>({
    events: [],
    xinputCalls: 0,
    sendInputCalls: 0,
    disconnectCount: 0,
    lastError: null,
  });
  const [diagnosticsOpen, setDiagnosticsOpen] = useState(false);

  const [capturingTarget, setCapturingTarget] = useState<{
    controlId: ControlId;
    slot: BindingSlot | 'combo';
    comboId?: string;
  } | null>(null);

  const [hasPendingChanges, setHasPendingChanges] = useState(false);
  const [lastSavedMessage, setLastSavedMessage] = useState<string | null>(null);
  const [resetViewSignal, setResetViewSignal] = useState(0);
  const [toasts, setToasts] = useState<ToastMessage[]>([]);

  const activeProfile = useMemo(
    () =>
      profiles.find((p) => p.id === activeProfileId) ??
      profiles[0] ??
      createDefaultMapsEarthProfile(),
    [profiles, activeProfileId]
  );

  const pushToast = useCallback((toast: Omit<ToastMessage, 'id'>) => {
    const id = `toast-${Date.now()}-${Math.random().toString(36).slice(2, 7)}`;
    setToasts((prev) => [...prev.slice(-3), { ...toast, id }]);
    window.setTimeout(() => {
      setToasts((prev) => prev.filter((item) => item.id !== id));
    }, 4500);
  }, []);

  const dismissToast = useCallback((id: string) => {
    setToasts((prev) => prev.filter((item) => item.id !== id));
  }, []);

  // Auto-select pressed control when enabled
  const autoSelectRef = useRef(settings.autoSelectPressedInput);
  autoSelectRef.current = settings.autoSelectPressedInput;

  useEffect(() => {
    const unsubs = [
      bridge.on('initState', (data) => {
        setAppVersion(data.appVersion || '2.0.0');
        setSettings(data.settings);
        setProfiles(data.profiles);
        setActiveProfileId(data.activeProfileId);
        setDefaultProfileId(data.defaultProfileId);
        setStartupEnabled(data.startupEnabled);
        setPaused(data.paused);
        if (data.actionCatalog?.length) setActionCatalog(data.actionCatalog);
        if (data.stickModes?.length) setStickModes(data.stickModes);
        if (data.controlGuides) setControlGuides(data.controlGuides);
        setHasPendingChanges(false);
        const initialFrame: TelemetryFrame = {
          ...INITIAL_TELEMETRY,
          connected: data.controllerStatus.connected,
          slot: data.controllerStatus.slot,
          pollingHz: data.controllerStatus.pollingHz,
          paused: data.paused,
        };
        telemetryRef.current = initialFrame;
        setTelemetry(initialFrame);
      }),

      bridge.on('telemetryFrame', (frame) => {
        const prev = telemetryRef.current;
        telemetryRef.current = frame;

        const changed =
          prev.connected !== frame.connected ||
          prev.paused !== frame.paused ||
          prev.slot !== frame.slot ||
          prev.triggers.lt !== frame.triggers.lt ||
          prev.triggers.rt !== frame.triggers.rt ||
          prev.sticks.lx !== frame.sticks.lx ||
          prev.sticks.ly !== frame.sticks.ly ||
          prev.sticks.rx !== frame.sticks.rx ||
          prev.sticks.ry !== frame.sticks.ry ||
          prev.activeControls.length !== frame.activeControls.length ||
          prev.activeControls.some((c, i) => c !== frame.activeControls[i]) ||
          prev.activeWindow.title !== frame.activeWindow.title ||
          prev.activeWindow.processName !== frame.activeWindow.processName ||
          prev.heldOsInputs.length !== frame.heldOsInputs.length ||
          Boolean(frame.autoSwitchedProfileId);

        if (changed) {
          setTelemetry(frame);
          setTelemetryActivity((n) => (n + 1) % 1000000);
          if (prev.paused !== frame.paused) {
            setPaused(frame.paused);
          }
        }

        if (frame.autoSwitchedProfileId) {
          setActiveProfileId(frame.autoSwitchedProfileId);
        }

        if (autoSelectRef.current) {
          const prevSet = prevPressedRef.current;
          const newlyPressed = frame.activeControls.find((id) => !prevSet.has(id));
          if (newlyPressed) {
            setSelectedControl(newlyPressed);
          }
        }
        prevPressedRef.current = new Set(frame.activeControls);
      }),

      bridge.on('capturedKey', (payload) => {
        setCapturingTarget(null);
        if (payload.cancelled || !payload.actionCode) return;

        setProfiles((prev) =>
          prev.map((p) => {
            if (p.id !== activeProfileIdRef.current) return p;
            if (payload.slot === 'combo' && payload.comboId) {
              return {
                ...p,
                combos: p.combos.map((c) =>
                  c.id === payload.comboId ? { ...c, action: payload.actionCode } : c
                ),
              };
            }
            if (payload.slot !== 'combo') {
              const current = p.bindings[payload.controlId] ?? {
                shortPress: 'none',
                longPress: 'none',
                doublePress: 'none',
              };
              return {
                ...p,
                bindings: {
                  ...p.bindings,
                  [payload.controlId]: {
                    ...current,
                    [payload.slot]: payload.actionCode,
                  },
                },
              };
            }
            return p;
          })
        );
        setHasPendingChanges(true);
        setLastSavedMessage(null);
        pushToast({
          level: 'success',
          title: 'Key Captured',
          message: `Assigned ${payload.label || payload.actionCode} to ${payload.controlId}.`,
        });
      }),

      bridge.on('configApplied', (payload) => {
        if (payload.success) {
          setHasPendingChanges(false);
          setLastSavedMessage(payload.message || 'Applied & saved');
        }
      }),

      bridge.on('profilesUpdated', (payload) => {
        setProfiles(payload.profiles);
        setActiveProfileId(payload.activeProfileId);
        setDefaultProfileId(payload.defaultProfileId);
        setSettings((prev) => ({
          ...prev,
          activeProfileId: payload.activeProfileId,
          defaultProfileId: payload.defaultProfileId,
        }));
      }),

      bridge.on('diagnosticsUpdate', (snap) => {
        setDiagnostics(snap);
      }),

      bridge.on('toast', (t) => {
        pushToast(t);
      }),

      bridge.on('windowStateChanged', (payload) => {
        setIsMaximized(payload.isMaximized);
      }),
    ];

    bridge.send('uiReady', {});
    return () => {
      for (const u of unsubs) u();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [bridge]);

  const updateActiveProfile = useCallback(
    (updater: (prev: Profile) => Profile) => {
      let nextProfile: Profile | null = null;
      setProfiles((prev) =>
        prev.map((p) => {
          if (p.id !== activeProfileIdRef.current) return p;
          nextProfile = updater(p);
          return nextProfile;
        })
      );
      setHasPendingChanges(true);
      setLastSavedMessage(null);
      if (settings.autoApplyLive && nextProfile) {
        bridge.send('previewDraft', { profile: nextProfile, settings });
      }
    },
    [bridge, settings]
  );

  const handleUpdateBinding = useCallback(
    (controlId: ControlId, slot: BindingSlot, actionCode: string) => {
      updateActiveProfile((prev) => ({
        ...prev,
        bindings: {
          ...prev.bindings,
          [controlId]: {
            ...(prev.bindings[controlId] ?? {
              shortPress: 'none',
              longPress: 'none',
              doublePress: 'none',
            }),
            [slot]: actionCode,
          },
        },
      }));
    },
    [updateActiveProfile]
  );

  const handleUpdateSettings = useCallback(
    (updater: (prev: StudioSettings) => StudioSettings) => {
      setSettings((prev) => {
        const next = updater(prev);
        if (next.autoApplyLive) {
          bridge.send('previewDraft', { profile: activeProfile, settings: next });
        }
        return next;
      });
      setHasPendingChanges(true);
      setLastSavedMessage(null);
    },
    [activeProfile, bridge]
  );

  const handleApplyChanges = useCallback(() => {
    bridge.send('applyChanges', { profile: activeProfile, settings });
    setHasPendingChanges(false);
    setLastSavedMessage('Applied & saved');
  }, [activeProfile, bridge, settings]);

  const handleResetDefaults = useCallback(() => {
    bridge.send('resetDefaults', { scope: 'all' });
    setHasPendingChanges(false);
  }, [bridge]);

  const handleResetControl = useCallback(
    (controlId: ControlId) => {
      bridge.send('resetDefaults', { scope: 'control', controlId });
    },
    [bridge]
  );

  const handleTogglePause = useCallback(() => {
    const next = !paused;
    setPaused(next);
    bridge.send('setPaused', { paused: next });
  }, [bridge, paused]);

  const handleToggleStartup = useCallback(
    (nextVal?: boolean) => {
      const next = nextVal !== undefined ? nextVal : !startupEnabled;
      setStartupEnabled(next);
      bridge.send('setStartupWithWindows', { enabled: next });
    },
    [bridge, startupEnabled]
  );

  const handleStartCaptureKey = useCallback(
    (controlId: ControlId, slot: BindingSlot | 'combo', comboId?: string) => {
      setCapturingTarget({ controlId, slot, comboId });
      bridge.send('startCaptureKey', { controlId, slot, comboId });
    },
    [bridge]
  );

  const handleCancelCaptureKey = useCallback(() => {
    setCapturingTarget(null);
    bridge.send('cancelCaptureKey', {});
  }, [bridge]);

  const handleProfileAction = useCallback(
    (
      action: 'create' | 'rename' | 'duplicate' | 'delete' | 'switch' | 'setDefault',
      params?: { profileId?: string; name?: string; copyFromId?: string }
    ) => {
      bridge.send('profileAction', { action, ...params });
    },
    [bridge]
  );

  const handleUpdateProfileRules = useCallback(
    (profileId: string, rules: AutoSwitchRule[]) => {
      setProfiles((prev) =>
        prev.map((p) => (p.id === profileId ? { ...p, autoSwitchRules: rules } : p))
      );
      setHasPendingChanges(true);
    },
    []
  );

  const shellClasses = [
    'studio-shell',
    settings.accessibility.reducedMotion ? 'reduced-motion' : '',
    settings.accessibility.highContrastFocus ? 'high-contrast-focus' : '',
    settings.accessibility.largeText ? 'large-text' : '',
  ]
    .filter(Boolean)
    .join(' ');

  return (
    <div className={shellClasses}>
      <Header
        connected={telemetry.connected}
        paused={paused}
        startupEnabled={startupEnabled}
        hasPendingChanges={hasPendingChanges}
        isMaximized={isMaximized}
        onToggleDiagnostics={() => setDiagnosticsOpen((v) => !v)}
        onTogglePause={handleTogglePause}
        onToggleStartup={() => handleToggleStartup()}
        onResetDefaults={handleResetDefaults}
        onApplyChanges={handleApplyChanges}
        onWindowControl={(action) => bridge.send('windowControl', { action })}
      />

      <div className="studio-body">
        <NavRail activeTab={activeTab} onSelectTab={setActiveTab} />

        <main className="studio-main">
          {activeTab === 'mapping' && (
            <div className="mapping-layout">
              <MappingWorkspace
                selectedControl={selectedControl}
                onSelectControl={setSelectedControl}
                telemetry={telemetry}
                telemetryRef={telemetryRef}
                telemetryActivity={telemetryActivity}
                activeProfileName={activeProfile.name}
                autoSelectPressedInput={settings.autoSelectPressedInput}
                onToggleAutoSelect={(next) =>
                  handleUpdateSettings((prev) => ({
                    ...prev,
                    autoSelectPressedInput: next,
                  }))
                }
                autoSwitchByWindow={settings.autoSwitchByWindow}
                reducedMotion={settings.accessibility.reducedMotion}
                resetViewSignal={resetViewSignal}
                onResetView={() => setResetViewSignal((n) => n + 1)}
                onToggleDiagnostics={() => setDiagnosticsOpen((v) => !v)}
                onOpenSettings={() => setActiveTab('settings')}
              />

              <ConfigPanel
                profile={activeProfile}
                selectedControl={selectedControl}
                onSelectControl={setSelectedControl}
                actionCatalog={actionCatalog}
                stickModes={stickModes}
                controlGuides={controlGuides}
                capturingTarget={capturingTarget}
                onStartCaptureKey={handleStartCaptureKey}
                onCancelCaptureKey={handleCancelCaptureKey}
                onUpdateBinding={handleUpdateBinding}
                onResetControl={handleResetControl}
                onUpdateProfile={updateActiveProfile}
                autoApplyLive={settings.autoApplyLive}
                hasPendingChanges={hasPendingChanges}
                lastSavedMessage={lastSavedMessage}
              />
            </div>
          )}

          {activeTab === 'settings' && (
            <SettingsView
              settings={settings}
              startupEnabled={startupEnabled}
              onToggleStartup={(enabled) => handleToggleStartup(enabled)}
              onUpdateSettings={handleUpdateSettings}
              onSetSlot={(slot) => bridge.send('diagnosticsAction', { action: 'setSlot', slot })}
              onTestRumble={() => bridge.send('diagnosticsAction', { action: 'testRumble' })}
              onClearLog={() => bridge.send('diagnosticsAction', { action: 'clearLog' })}
              onApplyChanges={handleApplyChanges}
            />
          )}

          {activeTab === 'profiles' && (
            <ProfilesView
              profiles={profiles}
              activeProfileId={activeProfileId}
              defaultProfileId={defaultProfileId}
              onProfileAction={handleProfileAction}
              onImportProfile={(jsonContent) => bridge.send('profileImport', { jsonContent })}
              onExportProfile={(profileId) => bridge.send('profileExport', { profileId })}
              onUpdateProfileRules={handleUpdateProfileRules}
            />
          )}

          {activeTab === 'about' && <AboutView appVersion={appVersion} />}
        </main>

        <DiagnosticsDrawer
          open={diagnosticsOpen}
          onClose={() => setDiagnosticsOpen(false)}
          diagnostics={diagnostics}
          telemetry={telemetry}
          selectedSlot={settings.controllerSlot}
          onSetSlot={(slot) => {
            handleUpdateSettings((prev) => ({ ...prev, controllerSlot: slot }));
            bridge.send('diagnosticsAction', { action: 'setSlot', slot });
          }}
          onTestRumble={() => bridge.send('diagnosticsAction', { action: 'testRumble' })}
          onClearLog={() => bridge.send('diagnosticsAction', { action: 'clearLog' })}
        />
      </div>

      <ToastContainer toasts={toasts} onDismiss={dismissToast} />
    </div>
  );
};

export default App;
