import React from 'react';
import { StudioSettings } from '../types/studio';

interface SettingsViewProps {
  settings: StudioSettings;
  startupEnabled: boolean;
  onToggleStartup: (enabled: boolean) => void;
  onUpdateSettings: (updater: (prev: StudioSettings) => StudioSettings) => void;
  onSetSlot: (slot: number) => void;
  onTestRumble: () => void;
  onClearLog: () => void;
  onApplyChanges: () => void;
}

export const SettingsView: React.FC<SettingsViewProps> = ({
  settings,
  startupEnabled,
  onToggleStartup,
  onUpdateSettings,
  onSetSlot,
  onTestRumble,
  onClearLog,
  onApplyChanges,
}) => {
  return (
    <div className="subview-container" role="region" aria-label="Studio Settings">
      <div className="subview-header">
        <div>
          <h1 className="subview-title">Settings</h1>
          <p className="subview-subtitle">
            Configure Windows startup, XInput timing thresholds, accessibility, and diagnostics.
          </p>
        </div>
        <button type="button" className="header-cta" onClick={onApplyChanges}>
          Save Settings
        </button>
      </div>

      <div className="settings-layout">
        <section className="studio-card settings-section">
          <h2 className="section-heading">Startup & Window Behavior</h2>
          <label className="setting-toggle-row">
            <div>
              <div className="setting-name">Start with Windows</div>
              <div className="setting-desc">
                Register Xbox Controller Studio in Windows user startup for seamless desktop control.
              </div>
            </div>
            <input
              type="checkbox"
              checked={startupEnabled}
              onChange={(e) => onToggleStartup(e.target.checked)}
            />
          </label>

          <label className="setting-toggle-row">
            <div>
              <div className="setting-name">Start minimized to system tray</div>
              <div className="setting-desc">
                Launch silently in the notification tray when started automatically.
              </div>
            </div>
            <input
              type="checkbox"
              checked={settings.startMinimizedToTray}
              onChange={(e) =>
                onUpdateSettings((prev) => ({
                  ...prev,
                  startMinimizedToTray: e.target.checked,
                }))
              }
            />
          </label>

          <label className="setting-toggle-row">
            <div>
              <div className="setting-name">Auto-apply edits live</div>
              <div className="setting-desc">
                Push mapping and sensitivity edits to the active XInput engine as you adjust controls.
              </div>
            </div>
            <input
              type="checkbox"
              checked={settings.autoApplyLive}
              onChange={(e) =>
                onUpdateSettings((prev) => ({
                  ...prev,
                  autoApplyLive: e.target.checked,
                }))
              }
            />
          </label>

          <label className="setting-toggle-row">
            <div>
              <div className="setting-name">Auto-select pressed controller input</div>
              <div className="setting-desc">
                Automatically highlight and inspect whichever button or trigger you press physically.
              </div>
            </div>
            <input
              type="checkbox"
              checked={settings.autoSelectPressedInput}
              onChange={(e) =>
                onUpdateSettings((prev) => ({
                  ...prev,
                  autoSelectPressedInput: e.target.checked,
                }))
              }
            />
          </label>

          <label className="setting-toggle-row">
            <div>
              <div className="setting-name">Auto-switch profile by foreground window</div>
              <div className="setting-desc">
                Match active Windows process or title rules (e.g., Google Maps, Explorer) automatically.
              </div>
            </div>
            <input
              type="checkbox"
              checked={settings.autoSwitchByWindow}
              onChange={(e) =>
                onUpdateSettings((prev) => ({
                  ...prev,
                  autoSwitchByWindow: e.target.checked,
                }))
              }
            />
          </label>
        </section>

        <section className="studio-card settings-section">
          <h2 className="section-heading">Input Timing & Hardware Slot</h2>

          <div className="setting-field-row">
            <div>
              <div className="setting-name">Active XInput Controller Slot</div>
              <div className="setting-desc">Select player index 0–3 when multiple controllers are attached.</div>
            </div>
            <select
              className="studio-select compact-select"
              value={settings.controllerSlot}
              aria-label="Active XInput Controller Slot"
              onChange={(e) => {
                const slot = Number(e.target.value);
                onUpdateSettings((prev) => ({ ...prev, controllerSlot: slot }));
                onSetSlot(slot);
              }}
            >
              <option value={0}>Slot 0 (Player 1)</option>
              <option value={1}>Slot 1 (Player 2)</option>
              <option value={2}>Slot 2 (Player 3)</option>
              <option value={3}>Slot 3 (Player 4)</option>
            </select>
          </div>

          <div className="setting-field-row">
            <div>
              <div className="setting-name">Analog Trigger Threshold ({settings.triggerThreshold} / 255)</div>
              <div className="setting-desc">Minimum trigger pull depth before LT/RT registers as pressed.</div>
            </div>
            <input
              type="range"
              min={10}
              max={200}
              value={settings.triggerThreshold}
              className="studio-range compact-range"
              aria-label="Analog Trigger Threshold"
              style={{
                ['--range-pct' as string]: `${Math.round(
                  ((settings.triggerThreshold - 10) / 190) * 100
                )}%`,
              }}
              onChange={(e) =>
                onUpdateSettings((prev) => ({
                  ...prev,
                  triggerThreshold: Number(e.target.value),
                }))
              }
            />
          </div>

          <div className="setting-field-row">
            <div>
              <div className="setting-name">Long Press Threshold ({settings.longPressMs} ms)</div>
              <div className="setting-desc">Hold duration required to trigger Long Press bindings.</div>
            </div>
            <input
              type="range"
              min={250}
              max={1200}
              step={25}
              value={settings.longPressMs}
              className="studio-range compact-range"
              aria-label="Long Press Threshold"
              style={{
                ['--range-pct' as string]: `${Math.round(
                  ((settings.longPressMs - 250) / 950) * 100
                )}%`,
              }}
              onChange={(e) =>
                onUpdateSettings((prev) => ({
                  ...prev,
                  longPressMs: Number(e.target.value),
                }))
              }
            />
          </div>

          <div className="setting-field-row">
            <div>
              <div className="setting-name">Double Press Window ({settings.doublePressMs} ms)</div>
              <div className="setting-desc">Maximum gap between two taps to trigger Double Press bindings.</div>
            </div>
            <input
              type="range"
              min={150}
              max={600}
              step={10}
              value={settings.doublePressMs}
              className="studio-range compact-range"
              aria-label="Double Press Window"
              style={{
                ['--range-pct' as string]: `${Math.round(
                  ((settings.doublePressMs - 150) / 450) * 100
                )}%`,
              }}
              onChange={(e) =>
                onUpdateSettings((prev) => ({
                  ...prev,
                  doublePressMs: Number(e.target.value),
                }))
              }
            />
          </div>

          <div className="setting-field-row">
            <div>
              <div className="setting-name">Combo Chord Arming Window ({settings.chordArmingMs} ms)</div>
              <div className="setting-desc">Grace window before firing single-button actions on combo members.</div>
            </div>
            <input
              type="range"
              min={0}
              max={150}
              step={5}
              value={settings.chordArmingMs}
              className="studio-range compact-range"
              aria-label="Combo Chord Arming Window"
              style={{
                ['--range-pct' as string]: `${Math.round((settings.chordArmingMs / 150) * 100)}%`,
              }}
              onChange={(e) =>
                onUpdateSettings((prev) => ({
                  ...prev,
                  chordArmingMs: Number(e.target.value),
                }))
              }
            />
          </div>
        </section>

        <section className="studio-card settings-section">
          <h2 className="section-heading">Accessibility & Hardware Diagnostics</h2>

          <label className="setting-toggle-row">
            <div>
              <div className="setting-name">Reduced motion</div>
              <div className="setting-desc">Disables 3D idle floating motion and UI transition animations.</div>
            </div>
            <input
              type="checkbox"
              checked={settings.accessibility.reducedMotion}
              onChange={(e) =>
                onUpdateSettings((prev) => ({
                  ...prev,
                  accessibility: { ...prev.accessibility, reducedMotion: e.target.checked },
                }))
              }
            />
          </label>

          <label className="setting-toggle-row">
            <div>
              <div className="setting-name">High-contrast keyboard focus rings</div>
              <div className="setting-desc">Strengthens focus outlines for keyboard navigation.</div>
            </div>
            <input
              type="checkbox"
              checked={settings.accessibility.highContrastFocus}
              onChange={(e) =>
                onUpdateSettings((prev) => ({
                  ...prev,
                  accessibility: { ...prev.accessibility, highContrastFocus: e.target.checked },
                }))
              }
            />
          </label>

          <label className="setting-toggle-row">
            <div>
              <div className="setting-name">Large text mode</div>
              <div className="setting-desc">Increases base typography scale across panels and tables.</div>
            </div>
            <input
              type="checkbox"
              checked={settings.accessibility.largeText}
              onChange={(e) =>
                onUpdateSettings((prev) => ({
                  ...prev,
                  accessibility: { ...prev.accessibility, largeText: e.target.checked },
                }))
              }
            />
          </label>

          <div className="diagnostics-actions-bar">
            <button type="button" className="btn-secondary" onClick={onTestRumble}>
              Test Controller Vibration
            </button>
            <button type="button" className="btn-secondary" onClick={onClearLog}>
              Clear Event Log
            </button>
          </div>
        </section>
      </div>
    </div>
  );
};
