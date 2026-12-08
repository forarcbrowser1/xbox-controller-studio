import React, { useMemo, useState } from 'react';
import {
  CONTROL_DISPLAY_NAMES,
  CONTROL_IDS,
  CONTROL_SHORT_NAMES,
  cursorSpeedToSlider,
  formatActionLabel,
  sliderToCursorSpeed,
} from '../data/defaults';
import {
  ActionOption,
  BindingSlot,
  ComboBinding,
  ControlId,
  Profile,
  StickModeCode,
  StickModeOption,
} from '../types/studio';
import {
  CaptureFrameIcon,
  CheckIcon,
  ChevronDownIcon,
  GamepadIcon,
  PlusIcon,
  ResetCcwIcon,
  SlidersIcon,
  TrashIcon,
} from './Icons';

interface ConfigPanelProps {
  profile: Profile;
  selectedControl: ControlId;
  onSelectControl: (id: ControlId) => void;
  actionCatalog: ActionOption[];
  stickModes: StickModeOption[];
  controlGuides: Record<ControlId, string>;
  capturingTarget: {
    controlId: ControlId;
    slot: BindingSlot | 'combo';
    comboId?: string;
  } | null;
  onStartCaptureKey: (
    controlId: ControlId,
    slot: BindingSlot | 'combo',
    comboId?: string
  ) => void;
  onCancelCaptureKey: () => void;
  onUpdateBinding: (controlId: ControlId, slot: BindingSlot, actionCode: string) => void;
  onResetControl: (controlId: ControlId) => void;
  onUpdateProfile: (updater: (prev: Profile) => Profile) => void;
  autoApplyLive: boolean;
  hasPendingChanges: boolean;
  lastSavedMessage: string | null;
}

const SLOT_TABS: Array<{ id: BindingSlot; label: string }> = [
  { id: 'shortPress', label: 'Short Press' },
  { id: 'longPress', label: 'Long Press' },
  { id: 'doublePress', label: 'Double Press' },
];

export const ConfigPanel: React.FC<ConfigPanelProps> = ({
  profile,
  selectedControl,
  onSelectControl,
  actionCatalog,
  stickModes,
  controlGuides,
  capturingTarget,
  onStartCaptureKey,
  onCancelCaptureKey,
  onUpdateBinding,
  onResetControl,
  onUpdateProfile,
  autoApplyLive,
  hasPendingChanges,
  lastSavedMessage,
}) => {
  const [activeSlot, setActiveSlot] = useState<BindingSlot>('shortPress');
  const [showCombos, setShowCombos] = useState(false);
  const [showStickTuning, setShowStickTuning] = useState(false);

  const selectedBinding = profile.bindings[selectedControl] ?? {
    shortPress: 'none',
    longPress: 'none',
    doublePress: 'none',
  };
  const currentActionCode = selectedBinding[activeSlot] ?? 'none';

  const isCapturingThisControl =
    capturingTarget?.controlId === selectedControl && capturingTarget?.slot === activeSlot;

  const groupedActions = useMemo(() => {
    const groups: Record<string, ActionOption[]> = {};
    for (const item of actionCatalog) {
      if (!groups[item.category]) groups[item.category] = [];
      groups[item.category].push(item);
    }
    return groups;
  }, [actionCatalog]);

  const hasCustomAction = !actionCatalog.some((item) => item.code === currentActionCode);
  const sliderVal = cursorSpeedToSlider(profile.cursorSpeed);

  const handleAddCombo = () => {
    const firstBtn = selectedControl;
    const secondBtn: ControlId = firstBtn === 'LB' ? 'A' : 'LB';
    const newCombo: ComboBinding = {
      id: `combo-${Date.now()}`,
      name: `${secondBtn} + ${firstBtn}`,
      buttons: [secondBtn, firstBtn],
      action: 'shortcut:ALT+TAB',
      enabled: true,
    };
    onUpdateProfile((prev) => ({
      ...prev,
      combos: [...prev.combos, newCombo],
    }));
    setShowCombos(true);
  };

  const handleToggleComboBtn = (comboId: string, btn: ControlId) => {
    onUpdateProfile((prev) => ({
      ...prev,
      combos: prev.combos.map((c) => {
        if (c.id !== comboId) return c;
        const exists = c.buttons.includes(btn);
        if (exists && c.buttons.length <= 2) return c; // Keep >= 2 buttons
        const nextButtons = exists
          ? c.buttons.filter((b) => b !== btn)
          : [...c.buttons, btn];
        return {
          ...c,
          buttons: nextButtons,
          name: nextButtons.join(' + '),
        };
      }),
    }));
  };

  const footerText = hasPendingChanges
    ? 'Pending changes — Click Apply Changes'
    : lastSavedMessage
      ? lastSavedMessage
      : autoApplyLive
        ? 'Ready — Changes apply live'
        : 'Ready — Press Apply Changes to save';

  return (
    <aside className="config-panel" aria-label="Control Configuration">
      {/* Control Details Card */}
      <section className="studio-card control-card">
        <div className="card-header-row">
          <div className="card-title-group">
            <GamepadIcon size={20} className="accent-icon" />
            <h2 className="card-title">Control: {CONTROL_DISPLAY_NAMES[selectedControl]}</h2>
          </div>

          <button
            type="button"
            className="btn-ghost-sm"
            onClick={() => onResetControl(selectedControl)}
            title={`Reset ${selectedControl} to default`}
          >
            <ResetCcwIcon size={12} />
            <span>Reset</span>
          </button>
        </div>

        <p className="control-guide">{controlGuides[selectedControl]}</p>

        <div className="slot-tabs" role="tablist" aria-label="Trigger mode">
          {SLOT_TABS.map((tab) => {
            const hasBinding = (selectedBinding[tab.id] ?? 'none') !== 'none';
            return (
              <button
                key={tab.id}
                type="button"
                role="tab"
                aria-selected={activeSlot === tab.id}
                className={`slot-tab ${activeSlot === tab.id ? 'active' : ''}`}
                onClick={() => setActiveSlot(tab.id)}
              >
                <span>{tab.label}</span>
                {hasBinding && tab.id !== 'shortPress' && (
                  <span className="slot-configured-dot" aria-hidden="true" />
                )}
              </button>
            );
          })}
        </div>

        <label className="field-label" htmlFor="assigned-action-select">
          Assigned Action ({SLOT_TABS.find((t) => t.id === activeSlot)?.label})
        </label>

        <div className="action-row">
          <select
            id="assigned-action-select"
            className="studio-select"
            value={currentActionCode}
            onChange={(e) => onUpdateBinding(selectedControl, activeSlot, e.target.value)}
          >
            {hasCustomAction && (
              <option value={currentActionCode}>
                {formatActionLabel(currentActionCode, actionCatalog)}
              </option>
            )}
            {Object.entries(groupedActions).map(([category, items]) => (
              <optgroup key={category} label={category}>
                {items.map((item) => (
                  <option key={item.code} value={item.code}>
                    {item.label}
                  </option>
                ))}
              </optgroup>
            ))}
          </select>

          {isCapturingThisControl ? (
            <button
              type="button"
              className="btn-capture listening"
              onClick={onCancelCaptureKey}
              title="Press any key or shortcut, or click to cancel"
            >
              <span>Press Key...</span>
            </button>
          ) : (
            <button
              type="button"
              className="btn-capture"
              onClick={() => onStartCaptureKey(selectedControl, activeSlot)}
              title="Capture a physical keyboard key or multi-key shortcut"
            >
              <CaptureFrameIcon size={14} />
              <span>Capture Key</span>
            </button>
          )}
        </div>

        {/* Collapsible Button Combos Manager */}
        <div className="combos-accordion">
          <div className="combos-hdr">
            <button
              type="button"
              className="combos-toggle"
              onClick={() => setShowCombos((v) => !v)}
              aria-expanded={showCombos}
            >
              <ChevronDownIcon size={13} className={showCombos ? 'rotated' : ''} />
              <span>Button Combos ({profile.combos.length})</span>
            </button>
            <button
              type="button"
              className="btn-ghost-sm"
              onClick={handleAddCombo}
              title="Add button combination"
            >
              <PlusIcon size={12} />
              <span>Add Combo</span>
            </button>
          </div>

          {showCombos && (
            <div className="combos-list">
              {profile.combos.length === 0 ? (
                <div className="muted-text">
                  No combos configured. Add one to trigger shortcuts like LB + A.
                </div>
              ) : (
                profile.combos.map((combo) => {
                  const isCapturingCombo =
                    capturingTarget?.slot === 'combo' && capturingTarget?.comboId === combo.id;
                  return (
                    <div key={combo.id} className="combo-item">
                      <div className="combo-top">
                        <label className="combo-enable">
                          <input
                            type="checkbox"
                            checked={combo.enabled}
                            onChange={(e) =>
                              onUpdateProfile((prev) => ({
                                ...prev,
                                combos: prev.combos.map((c) =>
                                  c.id === combo.id ? { ...c, enabled: e.target.checked } : c
                                ),
                              }))
                            }
                          />
                          <span className="mono">{combo.buttons.join(' + ')}</span>
                        </label>
                        <button
                          type="button"
                          className="btn-icon-danger"
                          aria-label={`Delete combo ${combo.name}`}
                          onClick={() =>
                            onUpdateProfile((prev) => ({
                              ...prev,
                              combos: prev.combos.filter((c) => c.id !== combo.id),
                            }))
                          }
                        >
                          <TrashIcon size={12} />
                        </button>
                      </div>

                      <div className="combo-buttons-picker">
                        {(['LB', 'RB', 'LT', 'RT', 'A', 'B', 'X', 'Y', 'BACK', 'START'] as ControlId[]).map(
                          (btn) => (
                            <button
                              key={btn}
                              type="button"
                              className={`combo-chip ${
                                combo.buttons.includes(btn) ? 'active' : ''
                              }`}
                              onClick={() => handleToggleComboBtn(combo.id, btn)}
                            >
                              {btn}
                            </button>
                          )
                        )}
                      </div>

                      <div className="combo-action-row">
                        <select
                          className="studio-select-sm"
                          value={combo.action}
                          aria-label={`Combo action for ${combo.name}`}
                          onChange={(e) =>
                            onUpdateProfile((prev) => ({
                              ...prev,
                              combos: prev.combos.map((c) =>
                                c.id === combo.id ? { ...c, action: e.target.value } : c
                              ),
                            }))
                          }
                        >
                          {!actionCatalog.some((a) => a.code === combo.action) && (
                            <option value={combo.action}>
                              {formatActionLabel(combo.action, actionCatalog)}
                            </option>
                          )}
                          {actionCatalog.map((item) => (
                            <option key={item.code} value={item.code}>
                              {item.label}
                            </option>
                          ))}
                        </select>

                        <button
                          type="button"
                          className={`btn-capture-sm ${isCapturingCombo ? 'listening' : ''}`}
                          onClick={() =>
                            isCapturingCombo
                              ? onCancelCaptureKey()
                              : onStartCaptureKey(combo.buttons[0] ?? 'A', 'combo', combo.id)
                          }
                        >
                          {isCapturingCombo ? 'Key...' : 'Capture'}
                        </button>
                      </div>
                    </div>
                  );
                })
              )}
            </div>
          )}
        </div>
      </section>

      {/* Sticks Sensitivity Card */}
      <section className="studio-card sticks-card">
        <div className="card-header-row">
          <div className="card-title-group">
            <SlidersIcon size={15} className="accent-icon" />
            <h2 className="card-title-caps">STICKS SENSITIVITY</h2>
          </div>

          <button
            type="button"
            className="btn-ghost-sm"
            onClick={() => setShowStickTuning((v) => !v)}
            aria-expanded={showStickTuning}
          >
            <span>{showStickTuning ? 'Hide Tuning' : 'Dead-zone & Curve'}</span>
          </button>
        </div>

        <div className="stick-row">
          <label htmlFor="left-stick-mode">Left Stick</label>
          <select
            id="left-stick-mode"
            className="studio-select"
            value={profile.leftStickMode}
            onChange={(e) =>
              onUpdateProfile((prev) => ({
                ...prev,
                leftStickMode: e.target.value as StickModeCode,
              }))
            }
          >
            {stickModes.map((m) => (
              <option key={m.code} value={m.code}>
                {m.label}
              </option>
            ))}
          </select>
        </div>

        <div className="stick-row">
          <label htmlFor="right-stick-mode">Right Stick</label>
          <select
            id="right-stick-mode"
            className="studio-select"
            value={profile.rightStickMode}
            onChange={(e) =>
              onUpdateProfile((prev) => ({
                ...prev,
                rightStickMode: e.target.value as StickModeCode,
              }))
            }
          >
            {stickModes.map((m) => (
              <option key={m.code} value={m.code}>
                {m.label}
              </option>
            ))}
          </select>
        </div>

        <div className="stick-row">
          <label htmlFor="cursor-speed-slider">Cursor Speed</label>
          <div className="slider-with-badge">
            <input
              id="cursor-speed-slider"
              type="range"
              min={1}
              max={100}
              value={sliderVal}
              className="studio-range"
              style={{ ['--range-pct' as string]: `${sliderVal}%` }}
              onChange={(e) =>
                onUpdateProfile((prev) => ({
                  ...prev,
                  cursorSpeed: sliderToCursorSpeed(Number(e.target.value)),
                }))
              }
            />
            <span className="range-badge mono" aria-label="Cursor speed value">
              {sliderVal}
            </span>
          </div>
        </div>

        {showStickTuning && (
          <div className="stick-tuning-drawer">
            <div className="stick-row">
              <label htmlFor="left-deadzone">Left Dead-zone</label>
              <div className="slider-with-badge">
                <input
                  id="left-deadzone"
                  type="range"
                  min={1000}
                  max={24000}
                  step={500}
                  value={profile.leftDeadzone}
                  className="studio-range"
                  style={{
                    ['--range-pct' as string]: `${Math.round(
                      ((profile.leftDeadzone - 1000) / 23000) * 100
                    )}%`,
                  }}
                  onChange={(e) =>
                    onUpdateProfile((prev) => ({
                      ...prev,
                      leftDeadzone: Number(e.target.value),
                    }))
                  }
                />
                <span className="range-badge mono">{profile.leftDeadzone}</span>
              </div>
            </div>

            <div className="stick-row">
              <label htmlFor="right-deadzone">Right Dead-zone</label>
              <div className="slider-with-badge">
                <input
                  id="right-deadzone"
                  type="range"
                  min={1000}
                  max={24000}
                  step={500}
                  value={profile.rightDeadzone}
                  className="studio-range"
                  style={{
                    ['--range-pct' as string]: `${Math.round(
                      ((profile.rightDeadzone - 1000) / 23000) * 100
                    )}%`,
                  }}
                  onChange={(e) =>
                    onUpdateProfile((prev) => ({
                      ...prev,
                      rightDeadzone: Number(e.target.value),
                    }))
                  }
                />
                <span className="range-badge mono">{profile.rightDeadzone}</span>
              </div>
            </div>

            <div className="stick-row">
              <label htmlFor="right-curve">Response Curve</label>
              <div className="slider-with-badge">
                <input
                  id="right-curve"
                  type="range"
                  min={1.0}
                  max={3.0}
                  step={0.1}
                  value={profile.rightStickCurve}
                  className="studio-range"
                  style={{
                    ['--range-pct' as string]: `${Math.round(
                      ((profile.rightStickCurve - 1.0) / 2.0) * 100
                    )}%`,
                  }}
                  onChange={(e) => {
                    const val = Number(e.target.value);
                    onUpdateProfile((prev) => ({
                      ...prev,
                      leftStickCurve: val,
                      rightStickCurve: val,
                    }));
                  }}
                />
                <span className="range-badge mono">{profile.rightStickCurve.toFixed(1)}</span>
              </div>
            </div>

            <div className="invert-row">
              <label className="inline-check">
                <input
                  type="checkbox"
                  checked={profile.invertLeftY}
                  onChange={(e) =>
                    onUpdateProfile((prev) => ({ ...prev, invertLeftY: e.target.checked }))
                  }
                />
                <span>Invert Left Y</span>
              </label>

              <label className="inline-check">
                <input
                  type="checkbox"
                  checked={profile.invertRightY}
                  onChange={(e) =>
                    onUpdateProfile((prev) => ({ ...prev, invertRightY: e.target.checked }))
                  }
                />
                <span>Invert Right Y</span>
              </label>
            </div>
          </div>
        )}
      </section>

      {/* Mapping Summary List */}
      <section className="studio-card summary-card" aria-label="Mapping Summary">
        <div className="summary-list" role="listbox" aria-label="Control bindings summary">
          {CONTROL_IDS.map((id) => {
            const b = profile.bindings[id];
            const isSel = selectedControl === id;
            const summaryAction = formatActionLabel(b?.shortPress ?? 'none', actionCatalog);
            const hasExtra =
              (b?.longPress && b.longPress !== 'none') ||
              (b?.doublePress && b.doublePress !== 'none');

            return (
              <button
                key={id}
                type="button"
                role="option"
                aria-selected={isSel}
                className={`summary-row mono ${isSel ? 'selected' : ''}`}
                onClick={() => onSelectControl(id)}
              >
                <span className="summary-ctrl">{CONTROL_SHORT_NAMES[id]}</span>
                <span className="summary-arrow">→</span>
                <span className="summary-act truncate">
                  {summaryAction}
                  {hasExtra ? ' (+)' : ''}
                </span>
              </button>
            );
          })}

          {profile.combos.map((combo) => (
            <div key={combo.id} className={`summary-row mono combo-summary ${combo.enabled ? '' : 'disabled'}`}>
              <span className="summary-ctrl">{combo.buttons.join('+')}</span>
              <span className="summary-arrow">→</span>
              <span className="summary-act truncate">
                {formatActionLabel(combo.action, actionCatalog)}
              </span>
            </div>
          ))}
        </div>
      </section>

      {/* Live Status Footer */}
      <div className={`panel-status-footer ${hasPendingChanges ? 'pending' : 'ready'}`}>
        <CheckIcon size={14} />
        <span>{footerText}</span>
      </div>
    </aside>
  );
};
