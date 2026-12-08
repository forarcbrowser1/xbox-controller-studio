import React, { useRef, useState } from 'react';
import { AutoSwitchRule, Profile } from '../types/studio';
import { DownloadIcon, PlusIcon, TrashIcon, UploadIcon } from './Icons';

interface ProfilesViewProps {
  profiles: Profile[];
  activeProfileId: string;
  defaultProfileId: string;
  onProfileAction: (
    action: 'create' | 'rename' | 'duplicate' | 'delete' | 'switch' | 'setDefault',
    params?: { profileId?: string; name?: string; copyFromId?: string }
  ) => void;
  onImportProfile: (jsonContent?: string) => void;
  onExportProfile: (profileId: string) => void;
  onUpdateProfileRules: (profileId: string, rules: AutoSwitchRule[]) => void;
}

export const ProfilesView: React.FC<ProfilesViewProps> = ({
  profiles,
  activeProfileId,
  defaultProfileId,
  onProfileAction,
  onImportProfile,
  onExportProfile,
  onUpdateProfileRules,
}) => {
  const [newName, setNewName] = useState('');
  const [editingId, setEditingId] = useState<string | null>(null);
  const [renameDraft, setRenameDraft] = useState('');
  const fileInputRef = useRef<HTMLInputElement | null>(null);

  const inspectedProfile =
    profiles.find((p) => p.id === activeProfileId) ?? profiles[0] ?? null;

  const handleCreate = (e: React.FormEvent) => {
    e.preventDefault();
    const trimmed = newName.trim();
    onProfileAction('create', {
      name: trimmed || `Custom Profile ${profiles.length + 1}`,
      copyFromId: activeProfileId,
    });
    setNewName('');
  };

  const handleFileChange = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    const text = await file.text();
    onImportProfile(text);
    e.target.value = '';
  };

  return (
    <div className="subview-container" role="region" aria-label="Profiles Manager">
      <div className="subview-header">
        <div>
          <h1 className="subview-title">Profiles</h1>
          <p className="subview-subtitle">
            Manage controller mapping presets, startup default, JSON import/export, and window rules.
          </p>
        </div>

        <div className="profiles-header-btns">
          <input
            ref={fileInputRef}
            type="file"
            accept=".json,application/json"
            style={{ display: 'none' }}
            onChange={handleFileChange}
          />
          <button
            type="button"
            className="btn-secondary"
            onClick={() => {
              if (typeof window !== 'undefined' && window.chrome?.webview) {
                onImportProfile(undefined);
              } else {
                fileInputRef.current?.click();
              }
            }}
          >
            <UploadIcon size={14} />
            <span>Import JSON</span>
          </button>

          {inspectedProfile && (
            <button
              type="button"
              className="btn-secondary"
              onClick={() => onExportProfile(inspectedProfile.id)}
            >
              <DownloadIcon size={14} />
              <span>Export Active</span>
            </button>
          )}
        </div>
      </div>

      <form className="studio-card profile-create-bar" onSubmit={handleCreate}>
        <input
          type="text"
          className="studio-input"
          placeholder="New profile name (clones active bindings)..."
          value={newName}
          onChange={(e) => setNewName(e.target.value)}
          aria-label="New profile name"
        />
        <button type="submit" className="header-cta">
          <PlusIcon size={14} />
          <span>Create Profile</span>
        </button>
      </form>

      <div className="profiles-split">
        <div className="profiles-list">
          {profiles.map((p) => {
            const isActive = p.id === activeProfileId;
            const isDefault = p.id === defaultProfileId;
            const isEditing = editingId === p.id;

            return (
              <div
                key={p.id}
                className={`studio-card profile-card ${isActive ? 'is-active' : ''}`}
              >
                <div className="profile-card-top">
                  <div>
                    {isEditing ? (
                      <div className="rename-inline">
                        <input
                          type="text"
                          className="studio-input"
                          value={renameDraft}
                          onChange={(e) => setRenameDraft(e.target.value)}
                          aria-label="Rename profile"
                        />
                        <button
                          type="button"
                          className="btn-secondary"
                          onClick={() => {
                            if (renameDraft.trim()) {
                              onProfileAction('rename', {
                                profileId: p.id,
                                name: renameDraft.trim(),
                              });
                            }
                            setEditingId(null);
                          }}
                        >
                          Save
                        </button>
                      </div>
                    ) : (
                      <h2 className="profile-name">{p.name}</h2>
                    )}
                    <p className="profile-desc">{p.description}</p>
                  </div>

                  <div className="profile-badges">
                    {isActive && <span className="badge badge-green">Active</span>}
                    {isDefault && <span className="badge badge-neutral">Default</span>}
                  </div>
                </div>

                <div className="profile-meta-line mono">
                  <span>LS: {p.leftStickMode}</span>
                  <span>•</span>
                  <span>RS: {p.rightStickMode}</span>
                  <span>•</span>
                  <span>Combos: {p.combos.length}</span>
                </div>

                <div className="profile-card-actions">
                  {!isActive && (
                    <button
                      type="button"
                      className="btn-secondary"
                      onClick={() => onProfileAction('switch', { profileId: p.id })}
                    >
                      Activate
                    </button>
                  )}
                  {!isDefault && (
                    <button
                      type="button"
                      className="btn-secondary"
                      onClick={() => onProfileAction('setDefault', { profileId: p.id })}
                    >
                      Set Default
                    </button>
                  )}
                  <button
                    type="button"
                    className="btn-secondary"
                    onClick={() => onProfileAction('duplicate', { profileId: p.id })}
                  >
                    Duplicate
                  </button>
                  <button
                    type="button"
                    className="btn-secondary"
                    onClick={() => {
                      setEditingId(p.id);
                      setRenameDraft(p.name);
                    }}
                  >
                    Rename
                  </button>
                  <button
                    type="button"
                    className="btn-secondary"
                    onClick={() => onExportProfile(p.id)}
                  >
                    Export
                  </button>
                  <button
                    type="button"
                    className="btn-danger-outline"
                    disabled={profiles.length <= 1}
                    title={
                      profiles.length <= 1
                        ? 'At least one profile must remain'
                        : `Delete ${p.name}`
                    }
                    onClick={() => onProfileAction('delete', { profileId: p.id })}
                  >
                    <TrashIcon size={13} />
                    <span>Delete</span>
                  </button>
                </div>
              </div>
            );
          })}
        </div>

        {inspectedProfile && (
          <section className="studio-card rules-card" aria-label="Auto-Switch Window Rules">
            <div className="card-header-row">
              <div>
                <h2 className="section-heading">Auto-Switch Window Rules</h2>
                <p className="setting-desc">
                  Rules for <strong>{inspectedProfile.name}</strong> when auto-switching is enabled in Settings.
                </p>
              </div>
              <button
                type="button"
                className="btn-secondary"
                onClick={() =>
                  onUpdateProfileRules(inspectedProfile.id, [
                    ...inspectedProfile.autoSwitchRules,
                    { processName: '', titleContains: '' },
                  ])
                }
              >
                <PlusIcon size={13} />
                <span>Add Rule</span>
              </button>
            </div>

            {inspectedProfile.autoSwitchRules.length === 0 ? (
              <div className="muted-text">No auto-switch rules defined for this profile.</div>
            ) : (
              <div className="rules-list">
                {inspectedProfile.autoSwitchRules.map((rule, idx) => (
                  <div key={idx} className="rule-row">
                    <input
                      type="text"
                      className="studio-input"
                      placeholder="Process (e.g. chrome)"
                      value={rule.processName}
                      aria-label={`Rule ${idx + 1} process name`}
                      onChange={(e) => {
                        const next = inspectedProfile.autoSwitchRules.map((r, i) =>
                          i === idx ? { ...r, processName: e.target.value } : r
                        );
                        onUpdateProfileRules(inspectedProfile.id, next);
                      }}
                    />
                    <input
                      type="text"
                      className="studio-input"
                      placeholder="Window title contains..."
                      value={rule.titleContains}
                      aria-label={`Rule ${idx + 1} window title`}
                      onChange={(e) => {
                        const next = inspectedProfile.autoSwitchRules.map((r, i) =>
                          i === idx ? { ...r, titleContains: e.target.value } : r
                        );
                        onUpdateProfileRules(inspectedProfile.id, next);
                      }}
                    />
                    <button
                      type="button"
                      className="btn-icon-danger"
                      aria-label={`Remove rule ${idx + 1}`}
                      onClick={() => {
                        const next = inspectedProfile.autoSwitchRules.filter((_, i) => i !== idx);
                        onUpdateProfileRules(inspectedProfile.id, next);
                      }}
                    >
                      <TrashIcon size={13} />
                    </button>
                  </div>
                ))}
              </div>
            )}
          </section>
        )}
      </div>
    </div>
  );
};
