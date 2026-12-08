import React from 'react';
import { XboxSphereIcon } from './Icons';

interface AboutViewProps {
  appVersion: string;
}

const MAPS_QUICK_REF: Array<{ control: string; action: string; useCase: string }> = [
  { control: 'Right Stick', action: 'Mouse Cursor', useCase: 'Move pointer / drag Street View look' },
  { control: 'Left Stick', action: 'Arrow Keys', useCase: 'Walk forward/back & turn in Street View' },
  { control: 'A / RB', action: 'Left Click / Hold Drag', useCase: 'Pan 2D map or look 360 in Street View' },
  { control: 'LB', action: 'Ctrl + Left Drag', useCase: '3D Rotate & Tilt in Google Maps' },
  { control: 'RS (Click)', action: 'Middle Click / Drag', useCase: '3D Orbit & Tilt in Google Earth' },
  { control: 'LT / RT', action: 'Scroll Down / Up', useCase: 'Smooth analog zoom out / zoom in' },
  { control: 'Y / B', action: 'F11 / Escape', useCase: 'Toggle fullscreen / Exit Street View' },
  { control: 'Menu (Start)', action: 'Pause / Resume', useCase: 'Pause OS control before launching games' },
];

export const AboutView: React.FC<AboutViewProps> = ({ appVersion }) => {
  return (
    <div className="subview-container" role="region" aria-label="About Xbox Controller Studio">
      <div className="studio-card about-hero">
        <div className="about-hero-left">
          <XboxSphereIcon size={44} />
          <div>
            <h1 className="subview-title">Xbox Controller Studio</h1>
            <div className="about-version mono">
              Version {appVersion} • XInput + SendInput Native Engine • Three.js PBR
            </div>
          </div>
        </div>
        <a
          className="btn-secondary"
          href="https://github.com/forarcbrowser1/xbox-controller-studio"
          target="_blank"
          rel="noreferrer"
        >
          GitHub Repository
        </a>
      </div>

      <div className="about-split">
        <section className="studio-card about-ref-card">
          <h2 className="section-heading">Google Maps & Google Earth Default Quick Reference</h2>
          <table className="ref-table">
            <thead>
              <tr>
                <th>Control</th>
                <th>Default Binding</th>
                <th>Desktop & Map Action</th>
              </tr>
            </thead>
            <tbody>
              {MAPS_QUICK_REF.map((row) => (
                <tr key={row.control}>
                  <td className="mono ref-ctrl">{row.control}</td>
                  <td className="ref-act">{row.action}</td>
                  <td className="ref-use">{row.useCase}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </section>

        <section className="studio-card about-meta-card">
          <h2 className="section-heading">Architecture & License</h2>
          <p className="setting-desc">
            Xbox Controller Studio bridges low-latency native Windows XInput polling and
            hardware-isolated SendInput dispatch with an interactive 3D PBR studio interface.
          </p>
          <div className="about-kv">
            <div>
              <span className="kv-label">Hardware API</span>
              <span className="kv-val mono">XInput 1.4 / 1.3 (100Hz)</span>
            </div>
            <div>
              <span className="kv-label">Input Injection</span>
              <span className="kv-val mono">Win32 SendInput</span>
            </div>
            <div>
              <span className="kv-label">License</span>
              <span className="kv-val">MIT License</span>
            </div>
            <div>
              <span className="kv-label">Configuration Storage</span>
              <span className="kv-val mono">%AppData%\XboxControllerStudio</span>
            </div>
          </div>
        </section>
      </div>
    </div>
  );
};
