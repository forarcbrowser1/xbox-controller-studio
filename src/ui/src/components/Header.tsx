import React from 'react';
import {
  CheckIcon,
  PauseIcon,
  PlayIcon,
  ResetCcwIcon,
  WindowsIcon,
  WindowCloseIcon,
  WindowMaxIcon,
  WindowMinIcon,
  XboxSphereIcon,
} from './Icons';

interface HeaderProps {
  connected: boolean;
  paused: boolean;
  startupEnabled: boolean;
  hasPendingChanges: boolean;
  isMaximized: boolean;
  onToggleDiagnostics: () => void;
  onTogglePause: () => void;
  onToggleStartup: () => void;
  onResetDefaults: () => void;
  onApplyChanges: () => void;
  onWindowControl: (action: 'minimize' | 'maximize' | 'close' | 'startDrag') => void;
}

export const Header: React.FC<HeaderProps> = ({
  connected,
  paused,
  startupEnabled,
  hasPendingChanges,
  isMaximized,
  onToggleDiagnostics,
  onTogglePause,
  onToggleStartup,
  onResetDefaults,
  onApplyChanges,
  onWindowControl,
}) => {
  const statusText = !connected
    ? 'Disconnected — Plug in Xbox Controller'
    : paused
      ? 'Xbox Controller Connected (Paused)'
      : 'Xbox Controller Connected';

  const dotClass = !connected ? 'dot-offline' : paused ? 'dot-paused' : 'dot-connected';

  return (
    <header className="studio-header">
      <div
        className="header-drag-zone"
        onMouseDown={(e) => {
          if (e.button === 0 && !(e.target as HTMLElement).closest('button')) {
            onWindowControl('startDrag');
          }
        }}
        onDoubleClick={(e) => {
          if (!(e.target as HTMLElement).closest('button')) {
            onWindowControl('maximize');
          }
        }}
      >
        <div className="brand-block">
          <XboxSphereIcon size={30} className="brand-logo" />
          <div className="brand-text">
            <div className="brand-title">
              <span>XBOX CONTROLLER</span>{' '}
              <span className="brand-accent">STUDIO</span>
            </div>
            <div className="brand-subtitle">Configure • Map • Customize</div>
          </div>
        </div>

        <div className="header-status-group">
          <button
            type="button"
            className="status-pill-btn"
            onClick={onToggleDiagnostics}
            title="Open connection diagnostics"
            aria-label={`Controller status: ${statusText}. Open diagnostics.`}
          >
            <span className={`status-dot ${dotClass}`} />
            <span className={`status-label ${!connected ? 'offline' : paused ? 'paused' : ''}`}>
              {statusText}
            </span>
          </button>

          <button
            type="button"
            className={`header-pause-btn ${paused ? 'is-paused' : ''}`}
            onClick={onTogglePause}
            title={paused ? 'Resume controller OS mapping' : 'Pause controller OS mapping'}
            aria-pressed={paused}
          >
            {paused ? <PlayIcon size={12} /> : <PauseIcon size={12} />}
            <span>{paused ? 'Resume' : 'Pause'}</span>
          </button>
        </div>
      </div>

      <div className="header-actions">
        <button
          type="button"
          className={`header-btn ${startupEnabled ? 'is-active' : ''}`}
          onClick={onToggleStartup}
          aria-pressed={startupEnabled}
          title="Launch Xbox Controller Studio automatically when Windows starts"
        >
          <WindowsIcon size={13} />
          <span>Start with Windows</span>
        </button>

        <button
          type="button"
          className="header-btn"
          onClick={onResetDefaults}
          title="Reset active profile mappings to default Google Maps & Street View layout"
        >
          <ResetCcwIcon size={14} />
          <span>Reset Defaults</span>
        </button>

        <button
          type="button"
          className={`header-cta ${hasPendingChanges ? 'has-dirty' : ''}`}
          onClick={onApplyChanges}
          title="Save and apply profile & settings"
        >
          <CheckIcon size={15} />
          <span>Apply Changes</span>
          {hasPendingChanges && <span className="dirty-dot" aria-label="Unsaved changes" />}
        </button>

        <div className="window-controls" role="group" aria-label="Window controls">
          <button
            type="button"
            className="win-btn"
            aria-label="Minimize window"
            onClick={() => onWindowControl('minimize')}
          >
            <WindowMinIcon />
          </button>
          <button
            type="button"
            className="win-btn"
            aria-label={isMaximized ? 'Restore window' : 'Maximize window'}
            onClick={() => onWindowControl('maximize')}
          >
            <WindowMaxIcon />
          </button>
          <button
            type="button"
            className="win-btn win-close"
            aria-label="Close window"
            onClick={() => onWindowControl('close')}
          >
            <WindowCloseIcon />
          </button>
        </div>
      </div>
    </header>
  );
};
