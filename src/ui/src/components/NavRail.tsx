import React from 'react';
import { NavTab } from '../types/studio';
import { GamepadIcon, GearIcon, InfoIcon, ProfilesIcon } from './Icons';

interface NavRailProps {
  activeTab: NavTab;
  onSelectTab: (tab: NavTab) => void;
}

const NAV_ITEMS: Array<{ id: NavTab; label: string; Icon: React.FC<{ size?: number }> }> = [
  { id: 'mapping', label: 'Mapping', Icon: GamepadIcon },
  { id: 'settings', label: 'Settings', Icon: GearIcon },
  { id: 'profiles', label: 'Profiles', Icon: ProfilesIcon },
  { id: 'about', label: 'About', Icon: InfoIcon },
];

export const NavRail: React.FC<NavRailProps> = ({ activeTab, onSelectTab }) => {
  return (
    <nav className="nav-rail" aria-label="Primary navigation">
      {NAV_ITEMS.map(({ id, label, Icon }) => {
        const isActive = activeTab === id;
        return (
          <button
            key={id}
            type="button"
            className={`nav-item ${isActive ? 'active' : ''}`}
            onClick={() => onSelectTab(id)}
            aria-current={isActive ? 'page' : undefined}
          >
            <span className="nav-active-bar" aria-hidden="true" />
            <Icon size={21} />
            <span className="nav-label">{label}</span>
          </button>
        );
      })}
    </nav>
  );
};
