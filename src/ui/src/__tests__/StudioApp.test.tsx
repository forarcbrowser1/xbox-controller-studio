import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import App from '../App';
import { StudioBridge } from '../ipc/bridge';

describe('Xbox Controller Studio UI', () => {
  it('renders header, nav rail, 3D/fallback workspace, config panel, and status bar', () => {
    const bridge = new StudioBridge();
    render(<App bridge={bridge} />);

    expect(screen.getByText('XBOX CONTROLLER')).toBeInTheDocument();
    expect(screen.getByText('STUDIO')).toBeInTheDocument();
    expect(screen.getByText('Xbox Controller Connected')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Start with Windows/i })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Reset Defaults/i })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Apply Changes/i })).toBeInTheDocument();
    expect(screen.getByText('Control: A')).toBeInTheDocument();
    expect(screen.getByLabelText('Cursor speed value')).toHaveTextContent('40');

    bridge.destroy();
  });

  it('selects controls via HUD pills and fallback buttons, updates actions, and applies changes', () => {
    const bridge = new StudioBridge();
    const sendSpy = vi.spyOn(bridge, 'send');
    render(<App bridge={bridge} />);

    // Click HUD pill LB
    fireEvent.click(screen.getByRole('button', { name: 'LB' }));
    expect(screen.getByText('Control: LB (Left Bumper)')).toBeInTheDocument();

    // Click fallback button X
    fireEvent.click(screen.getByRole('button', { name: /X X/i }));
    expect(screen.getByText('Control: X')).toBeInTheDocument();

    // Switch to Long Press tab and assign Shortcut: Alt + Tab
    fireEvent.click(screen.getByRole('tab', { name: /Long Press/i }));
    const actionSelect = screen.getByLabelText(/Assigned Action/i);
    fireEvent.change(actionSelect, { target: { value: 'shortcut:ALT+TAB' } });

    expect(screen.getByText(/Pending changes — Click Apply Changes/i)).toBeInTheDocument();

    // Apply Changes
    fireEvent.click(screen.getByRole('button', { name: /Apply Changes/i }));
    expect(sendSpy).toHaveBeenCalledWith(
      'applyChanges',
      expect.objectContaining({
        profile: expect.objectContaining({
          id: 'default-maps-earth',
          bindings: expect.objectContaining({
            X: expect.objectContaining({
              shortPress: 'right_click',
              longPress: 'shortcut:ALT+TAB',
            }),
          }),
        }),
      })
    );
    expect(screen.getByText('Applied & saved')).toBeInTheDocument();

    bridge.destroy();
  });

  it('supports Capture Key workflow and Reset Defaults', async () => {
    const bridge = new StudioBridge();
    const sendSpy = vi.spyOn(bridge, 'send');
    render(<App bridge={bridge} />);

    fireEvent.click(screen.getByRole('button', { name: /Capture Key/i }));
    expect(sendSpy).toHaveBeenCalledWith('startCaptureKey', {
      controlId: 'A',
      slot: 'shortPress',
      comboId: undefined,
    });
    expect(screen.getByRole('button', { name: /Press Key\.\.\./i })).toBeInTheDocument();

    // Simulate user pressing Ctrl+K
    fireEvent.keyDown(window, { key: 'k', ctrlKey: true });

    await waitFor(() => {
      expect(screen.getByLabelText(/Assigned Action/i)).toHaveValue('shortcut:CTRL+K');
    });

    // Reset Defaults restores A -> left_click
    fireEvent.click(screen.getByRole('button', { name: /Reset Defaults/i }));
    await waitFor(() => {
      expect(screen.getByLabelText(/Assigned Action/i)).toHaveValue('left_click');
    });

    bridge.destroy();
  });

  it('updates cursor speed slider and manages button combos', () => {
    const bridge = new StudioBridge();
    render(<App bridge={bridge} />);

    const slider = screen.getByLabelText('Cursor Speed');
    fireEvent.change(slider, { target: { value: '65' } });
    expect(screen.getByLabelText('Cursor speed value')).toHaveTextContent('65');

    // Open Button Combos accordion & add combo
    fireEvent.click(screen.getByRole('button', { name: /Add Combo/i }));
    expect(screen.getByText(/Button Combos \(2\)/i)).toBeInTheDocument();

    bridge.destroy();
  });

  it('navigates between Mapping, Settings, Profiles, About and manages profiles safely', () => {
    const bridge = new StudioBridge();
    render(<App bridge={bridge} />);

    // Open Diagnostics drawer
    fireEvent.click(screen.getByRole('button', { name: 'Diagnostics' }));
    expect(screen.getByRole('complementary', { name: /Connection Diagnostics/i })).toBeInTheDocument();
    fireEvent.click(screen.getByRole('button', { name: /Close diagnostics/i }));

    // Settings view
    fireEvent.click(screen.getByRole('button', { name: 'Settings' }));
    expect(screen.getByRole('region', { name: /Studio Settings/i })).toBeInTheDocument();

    // Profiles view
    fireEvent.click(screen.getByRole('button', { name: 'Profiles' }));
    expect(screen.getByRole('region', { name: /Profiles Manager/i })).toBeInTheDocument();

    const nameInput = screen.getByLabelText('New profile name');
    fireEvent.change(nameInput, { target: { value: 'CAD Workspace' } });
    fireEvent.click(screen.getByRole('button', { name: /Create Profile/i }));
    expect(screen.getByRole('heading', { name: 'CAD Workspace' })).toBeInTheDocument();

    // Delete profiles until only 1 remains; Delete button should disable on last profile
    let deleteBtns = screen.getAllByRole('button', { name: 'Delete' });
    const initialCount = deleteBtns.length;
    expect(initialCount).toBeGreaterThan(1);
    for (let i = 0; i < initialCount - 1; i += 1) {
      fireEvent.click(deleteBtns[0]);
      deleteBtns = screen.getAllByRole('button', { name: 'Delete' });
    }
    expect(deleteBtns).toHaveLength(1);
    expect(deleteBtns[0]).toBeDisabled();

    // About view
    fireEvent.click(screen.getByRole('button', { name: 'About' }));
    expect(screen.getByRole('region', { name: /About Xbox Controller Studio/i })).toBeInTheDocument();
    expect(screen.getByText(/Version 2\.0\.0/i)).toBeInTheDocument();

    bridge.destroy();
  });

  it('registers and cleans up document visibilitychange listener for 3D render pausing', () => {
    const addSpy = vi.spyOn(document, 'addEventListener');
    const removeSpy = vi.spyOn(document, 'removeEventListener');
    const bridge = new StudioBridge();
    const { unmount } = render(<App bridge={bridge} />);

    expect(addSpy).toHaveBeenCalledWith('visibilitychange', expect.any(Function));
    unmount();
    expect(removeSpy).toHaveBeenCalledWith('visibilitychange', expect.any(Function));

    addSpy.mockRestore();
    removeSpy.mockRestore();
    bridge.destroy();
  });
});
