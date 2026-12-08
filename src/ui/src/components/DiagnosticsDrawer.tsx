import React from 'react';
import { DiagnosticsSnapshot, TelemetryFrame } from '../types/studio';
import { ActivityIcon, TrashIcon, WindowCloseIcon } from './Icons';

interface DiagnosticsDrawerProps {
  open: boolean;
  onClose: () => void;
  diagnostics: DiagnosticsSnapshot;
  telemetry: TelemetryFrame;
  selectedSlot: number;
  onSetSlot: (slot: number) => void;
  onTestRumble: () => void;
  onClearLog: () => void;
}

export const DiagnosticsDrawer: React.FC<DiagnosticsDrawerProps> = ({
  open,
  onClose,
  diagnostics,
  telemetry,
  selectedSlot,
  onSetSlot,
  onTestRumble,
  onClearLog,
}) => {
  if (!open) return null;

  return (
    <aside className="diagnostics-drawer" aria-label="Connection Diagnostics">
      <div className="drawer-header">
        <div className="drawer-title">
          <ActivityIcon size={16} />
          <span>Connection Diagnostics</span>
        </div>
        <button
          type="button"
          className="icon-btn"
          onClick={onClose}
          aria-label="Close diagnostics"
        >
          <WindowCloseIcon size={12} />
        </button>
      </div>

      <div className="drawer-metrics">
        <div className="metric-box">
          <span className="metric-label">State</span>
          <span className={`metric-val ${telemetry.connected ? 'text-green' : 'text-red'}`}>
            {telemetry.connected ? (telemetry.paused ? 'Paused' : 'Connected') : 'Disconnected'}
          </span>
        </div>
        <div className="metric-box">
          <span className="metric-label">Polling Rate</span>
          <span className="metric-val mono">{telemetry.pollingHz} Hz</span>
        </div>
        <div className="metric-box">
          <span className="metric-label">XInput Polls</span>
          <span className="metric-val mono">{diagnostics.xinputCalls.toLocaleString()}</span>
        </div>
        <div className="metric-box">
          <span className="metric-label">OS Dispatches</span>
          <span className="metric-val mono">{diagnostics.sendInputCalls.toLocaleString()}</span>
        </div>
      </div>

      <div className="drawer-controls-row">
        <label className="slot-picker">
          <span>Controller Slot</span>
          <select
            value={selectedSlot}
            onChange={(e) => onSetSlot(Number(e.target.value))}
            aria-label="Controller Slot"
          >
            <option value={0}>Slot 0 (Player 1)</option>
            <option value={1}>Slot 1 (Player 2)</option>
            <option value={2}>Slot 2 (Player 3)</option>
            <option value={3}>Slot 3 (Player 4)</option>
          </select>
        </label>

        <button type="button" className="btn-secondary" onClick={onTestRumble}>
          Test Vibration
        </button>
      </div>

      <div className="drawer-section">
        <div className="drawer-section-hdr">
          <span>Live Held OS Inputs</span>
        </div>
        <div className="held-chips">
          {telemetry.heldOsInputs.length === 0 ? (
            <span className="muted-text">No keys or mouse buttons currently held</span>
          ) : (
            telemetry.heldOsInputs.map((item) => (
              <span key={item} className="held-chip mono">
                {item}
              </span>
            ))
          )}
        </div>
      </div>

      <div className="drawer-section drawer-events-section">
        <div className="drawer-section-hdr">
          <span>Event Log ({diagnostics.events.length})</span>
          <button
            type="button"
            className="btn-ghost-sm"
            onClick={onClearLog}
            title="Clear diagnostic event log"
          >
            <TrashIcon size={12} />
            <span>Clear</span>
          </button>
        </div>

        <div className="events-list">
          {diagnostics.events.length === 0 ? (
            <div className="muted-text">No diagnostic events recorded.</div>
          ) : (
            diagnostics.events.map((ev) => (
              <div key={ev.id} className="event-row">
                <div className="event-meta">
                  <span className="event-kind">{ev.kind}</span>
                  <span className="event-time mono">
                    {new Date(ev.timestampUtc).toLocaleTimeString()}
                  </span>
                </div>
                <div className="event-msg">{ev.message}</div>
              </div>
            ))
          )}
        </div>
      </div>
    </aside>
  );
};
