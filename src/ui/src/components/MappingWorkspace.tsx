import React, { MutableRefObject } from 'react';
import { ControlId, TelemetryFrame } from '../types/studio';
import { Controller3D } from './Controller3D';
import { ActivityIcon, GearIcon, PointerIcon, ResetCcwIcon } from './Icons';

interface MappingWorkspaceProps {
  selectedControl: ControlId;
  onSelectControl: (id: ControlId) => void;
  telemetry: TelemetryFrame;
  telemetryRef: MutableRefObject<TelemetryFrame>;
  telemetryActivity: number;
  activeProfileName: string;
  autoSelectPressedInput: boolean;
  onToggleAutoSelect: (next: boolean) => void;
  autoSwitchByWindow: boolean;
  reducedMotion: boolean;
  resetViewSignal: number;
  onResetView: () => void;
  onToggleDiagnostics: () => void;
  onOpenSettings: () => void;
}

export const MappingWorkspace: React.FC<MappingWorkspaceProps> = ({
  selectedControl,
  onSelectControl,
  telemetry,
  telemetryRef,
  telemetryActivity,
  activeProfileName,
  autoSelectPressedInput,
  onToggleAutoSelect,
  autoSwitchByWindow,
  reducedMotion,
  resetViewSignal,
  onResetView,
  onToggleDiagnostics,
  onOpenSettings,
}) => {
  const activeSet = new Set(telemetry.activeControls);
  const ltPct = Math.round((telemetry.triggers.lt / 255) * 100);
  const rtPct = Math.round((telemetry.triggers.rt / 255) * 100);

  const connLabel = !telemetry.connected
    ? 'Disconnected'
    : telemetry.paused
      ? 'Paused'
      : 'Connected';

  const renderHudPill = (id: 'LT' | 'LB' | 'RT' | 'RB', analogPct?: number) => {
    const isSel = selectedControl === id;
    const isPressed = activeSet.has(id);
    return (
      <button
        key={id}
        type="button"
        className={`hud-pill ${isSel ? 'selected' : ''} ${isPressed ? 'pressed' : ''}`}
        onClick={() => onSelectControl(id)}
        aria-pressed={isSel}
      >
        <span className="hud-pill-label">{id}</span>
        {analogPct !== undefined && (
          <span className="hud-analog-track" aria-hidden="true">
            <span className="hud-analog-fill" style={{ width: `${analogPct}%` }} />
          </span>
        )}
      </button>
    );
  };

  return (
    <section className="workspace-panel" aria-label="Interactive Controller Workspace">
      <div className="workspace-topbar">
        <div className="workspace-title">
          <PointerIcon size={15} className="workspace-title-icon" />
          <span>INTERACTIVE CONTROLLER (CLICK TO ASSIGN)</span>
        </div>

        <div className="workspace-topbar-actions">
          <button
            type="button"
            className="btn-workspace-sm"
            onClick={onResetView}
            title="Reset 3D camera angle"
          >
            <ResetCcwIcon size={12} />
            <span>Reset View</span>
          </button>

          <button
            type="button"
            className="btn-workspace-sm"
            onClick={onToggleDiagnostics}
            title="Open live XInput diagnostics"
          >
            <ActivityIcon size={12} />
            <span>Diagnostics</span>
          </button>

          <label className="autoselect-toggle">
            <input
              type="checkbox"
              checked={autoSelectPressedInput}
              onChange={(e) => onToggleAutoSelect(e.target.checked)}
            />
            <span>Auto-select pressed input</span>
          </label>
        </div>
      </div>

      <div className="controller-stage">
        <div className="hud-pills-left">
          {renderHudPill('LT', ltPct)}
          {renderHudPill('LB')}
        </div>

        <div className="hud-pills-right">
          {renderHudPill('RT', rtPct)}
          {renderHudPill('RB')}
        </div>

        <Controller3D
          selectedControl={selectedControl}
          onSelectControl={onSelectControl}
          telemetryRef={telemetryRef}
          telemetryActivity={telemetryActivity}
          reducedMotion={reducedMotion}
          resetViewSignal={resetViewSignal}
        />
      </div>

      <div className="bottom-status-bar" role="status" aria-label="Live controller telemetry">
        <div className="status-seg status-seg-conn">
          <span
            className={`mini-dot ${
              !telemetry.connected ? 'offline' : telemetry.paused ? 'paused' : 'online'
            }`}
          />
          <span className="status-key">{connLabel}</span>
          <span className="status-sep">•</span>
          <span className="status-val">Slot {telemetry.slot}</span>
        </div>

        <div className="status-seg status-seg-profile" title={telemetry.activeWindow?.title || ''}>
          <span className="status-key">Active:</span>
          <span className="status-val truncate">{activeProfileName}</span>
          {autoSwitchByWindow && telemetry.activeWindow?.processName && (
            <span className="status-window-tag mono">
              [{telemetry.activeWindow.processName}]
            </span>
          )}
        </div>

        <div className="status-seg mono">
          <span className="status-stick-label">LS</span>
          <span className="status-val">
            {telemetry.sticks.lxNorm.toFixed(1)},{telemetry.sticks.lyNorm.toFixed(1)}
          </span>
        </div>

        <div className={`status-seg mono ${activeSet.has('LS') ? 'seg-active' : ''}`}>
          <span>L3</span>
        </div>

        <div className="status-seg mono">
          <span className="status-stick-label">RS</span>
          <span className="status-val">
            {telemetry.sticks.rxNorm.toFixed(1)},{telemetry.sticks.ryNorm.toFixed(1)}
          </span>
        </div>

        <div className={`status-seg mono ${activeSet.has('RS') ? 'seg-active' : ''}`}>
          <span>R3</span>
        </div>

        <div className="status-seg status-seg-triggers mono">
          <span>LT+RT</span>
          <span className="trigger-mini-val">
            {telemetry.triggers.lt}/{telemetry.triggers.rt}
          </span>
        </div>

        <button
          type="button"
          className="status-gear-btn"
          onClick={onOpenSettings}
          aria-label="Open settings"
          title="Open Settings"
        >
          <GearIcon size={15} />
        </button>
      </div>
    </section>
  );
};
