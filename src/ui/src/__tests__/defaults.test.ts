import { describe, expect, it } from 'vitest';
import {
  CONTROL_IDS,
  createDefaultMapsEarthProfile,
  cursorSpeedToSlider,
  formatActionLabel,
  sliderToCursorSpeed,
} from '../data/defaults';

describe('defaults and math invariants', () => {
  it('round-trips canonical cursorSpeed 22.0 <-> slider 40 exactly', () => {
    expect(cursorSpeedToSlider(22.0)).toBe(40);
    expect(sliderToCursorSpeed(40)).toBe(22.0);
  });

  it('clamps slider values into 1..100 and converts linearly', () => {
    expect(cursorSpeedToSlider(0)).toBe(1);
    expect(cursorSpeedToSlider(100)).toBe(100);
    expect(sliderToCursorSpeed(1)).toBeCloseTo(4.45, 2);
    expect(sliderToCursorSpeed(100)).toBe(49.0);
  });

  it('defines all 16 canonical controls in default Google Maps & Street View profile', () => {
    const profile = createDefaultMapsEarthProfile();
    expect(profile.id).toBe('default-maps-earth');
    expect(profile.leftStickMode).toBe('arrows');
    expect(profile.rightStickMode).toBe('mouse');
    expect(profile.leftDeadzone).toBe(9500);
    expect(profile.rightDeadzone).toBe(7000);
    expect(Object.keys(profile.bindings).sort()).toEqual([...CONTROL_IDS].sort());
    expect(profile.bindings.A.shortPress).toBe('left_click');
    expect(profile.bindings.LB.shortPress).toBe('ctrl_left_drag');
    expect(profile.bindings.RS.shortPress).toBe('middle_click');
    expect(profile.bindings.START.shortPress).toBe('toggle_pause');
  });

  it('formats known and custom key/shortcut action codes cleanly', () => {
    expect(formatActionLabel('left_click')).toBe('Left Mouse Click / Hold to Drag');
    expect(formatActionLabel('key:VK_K')).toBe('Key: K');
    expect(formatActionLabel('shortcut:CTRL+SHIFT+P')).toBe('Shortcut: CTRL+SHIFT+P');
  });
});
