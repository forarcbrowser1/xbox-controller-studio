# Xbox Controller Studio

A Windows desktop application that turns any Xbox 360, Xbox One, or Xbox Series controller into a full system-wide mouse, keyboard, and **Google Maps + Google Earth (Map & Street View)** controller—featuring an interactive 3D PBR controller centerpiece, customizable profiles, and native XInput/`SendInput` control.

---
<img width="1379" height="853" alt="image" src="https://github.com/user-attachments/assets/e5f7ea0e-5e34-430d-ab0a-cbf9babfdbf1" />

## Features

- **Interactive 3D PBR Controller** — Real-time Three.js / React Three Fiber 3D controller with PBR materials, studio lighting, multi-angle orbit camera, clickable raycasted components, and 60Hz physical animation of thumbsticks, triggers, bumpers, D-pad, and face buttons.
- **Native System-Wide Windows Control** — Built directly on Windows `XInput` (100Hz polling) and `SendInput` APIs with simulated-input tagging (`dwExtraInfo`), graceful disconnect/reconnect input release, radial dead-zones, and acceleration curves.
- **Deep Input Customization** — Click any 3D control or enable **Auto-select pressed input**, assign mouse actions, drag modes (`Ctrl + Drag`, `Middle-Click Drag`), scroll wheel, keyboard keys, **Capture Key** chords, multi-key Windows shortcuts, **Short / Long / Double Press**, and **Custom Button Combinations**.
- **Built for Google Maps & Google Earth** — Ships with **Google Maps & Street View** as the default profile, alongside **Windows Desktop & Browser** and **Media & Presentation** presets.
- **Profiles & Auto-Switching** — Create, rename, duplicate, delete, import, and export JSON profiles with optional active-window auto-switching and atomic persistence in `%AppData%\XboxControllerStudio\`.
- **Lightweight Tray Mode & Auto-Start** — Minimizes to the Windows System Tray (releasing heavy UI rendering when hidden while keeping controller polling active) and supports one-click **Start with Windows**.

---

## Installation (Windows 10 / 11 x64)

1. Download **`XboxControllerStudio-2.0.0-x64.msi`** (recommended) or the portable **`XboxControllerStudio-2.0.0-win-x64.zip`** from the [**Releases**](../../releases) page.
2. Run the MSI installer—no separate `.NET` or `Node.js` installation is required (the self-contained app targets Windows 10/11 x64 and uses the built-in Microsoft Edge WebView2 Runtime).
3. Plug in or connect your Xbox controller and launch **Xbox Controller Studio** from the Start Menu or Desktop shortcut.

---

## Default Controls (Google Maps & Street View)

| Xbox Input | Map View | Street View |
| :--- | :--- | :--- |
| **Left Stick** / **D-Pad** | Pan map (`Arrow` keys) | Walk forward/back & turn left/right |
| **Right Stick** | Move mouse cursor | Move mouse cursor |
| **A** or **RB** *(hold + Right Stick)* | Drag-pan map / click pins | Look around 360° smoothly |
| **LB** *(hold + Right Stick)* | **3D Rotate & Tilt** in Google Maps (`Ctrl + Drag`) | — |
| **RS (Right Stick Press)** *(hold + move)* | **3D Orbit & Tilt** in Google Earth (`Middle-Click Drag`) | — |
| **RT** / **LT** | Zoom In / Zoom Out (`Mouse Wheel`) | Zoom In / Zoom Out |
| **X** | Right Click | Right Click |
| **B** | `Esc` (Close side panels) | `Esc` (Exit Street View) |
| **Y** | `F11` (Toggle Fullscreen) | `F11` (Toggle Fullscreen) |
| **Start** | Pause / Resume controller mapping | Pause / Resume controller mapping |

---

## Build from Source

### Prerequisites
- Windows 10/11 (x64)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Node.js 20+](https://nodejs.org/)

### Single-Command Build (UI + Tests + Publish + MSI Installer)

```cmd
git clone https://github.com/forarcbrowser1/xbox-controller-studio.git
cd xbox-controller-studio
build.bat
```

Or run via PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Outputs are written to `dist/`:
- `dist\publish\XboxControllerStudio.exe`
- `dist\XboxControllerStudio-2.0.0-x64.msi`
- `dist\XboxControllerStudio-2.0.0-win-x64.zip`

### Verification Scripts

```powershell
# Run automated .NET and frontend tests
dotnet test XboxControllerStudio.sln -c Release
npm --prefix src/ui test

# Smoke-test silent MSI install, launch, metadata, and clean uninstall
powershell -ExecutionPolicy Bypass -File .\scripts\verify-installer.ps1

# Verify repository and build outputs contain no personal paths or secrets
powershell -ExecutionPolicy Bypass -File .\scripts\verify-privacy.ps1
```

---

## License

[MIT](LICENSE)
