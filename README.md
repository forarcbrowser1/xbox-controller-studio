# Xbox Controller Studio — Control Windows 11, Google Maps & Google Earth Street View

A lightweight, **single-file standalone Windows `.exe`** that turns any Xbox 360 / Xbox One / Xbox Series controller into a plug-and-play mouse, keyboard, and **Google Maps + Google Earth (Map & Street View)** navigator—complete with an interactive visual tester and live button remapper.

No Python, no runtime installers, no unsigned kernel drivers, and no separate scripts required.

---

## Features

- **All-in-One Standalone `.exe`** — Single portable executable (~25 KB) built on Windows' native XInput & SendInput APIs.
- **Interactive Controller UI** — Live visual controller diagram that lights up buttons, triggers, and thumbsticks in real time so you can learn and test inputs effortlessly.
- **Live Button & Stick Remapping** — Click any button, trigger, or D-Pad direction (or press it on your controller) to assign mouse clicks, `Ctrl + Drag`, `Middle-Click Drag`, scroll wheel, arrow keys, or capture any custom keyboard key.
- **Built for Google Maps & Google Earth** — Pre-configured for smooth 2D map panning, 3D tilt/orbit, zooming, and 360° Street View walking & looking.
- **System Tray & Auto-Start** — Minimizes cleanly to the Windows System Tray with a one-click **Start with Windows** toggle and **Pause / Resume** (`Start` button) for when you launch PC games.

---

## Quick Start

1. Download **`XboxControllerStudio.exe`** from the [**Releases**](../../releases) page.
2. Plug in your Xbox controller (USB or wireless).
3. Double-click **`XboxControllerStudio.exe`**.
4. *(Optional)* Check **Start with Windows** in the top bar for permanent plug-and-play at every login.

---

## Default Controls (Google Maps & Google Earth)

| Xbox Input | Map View | Street View |
| :--- | :--- | :--- |
| **Left Stick** / **D-Pad** | Pan map (`Arrow` keys) | Walk forward/back & turn left/right |
| **Right Stick** | Move mouse cursor | Move mouse cursor |
| **A** or **RB** *(hold + Right Stick)* | Drag-pan map / click pins | Look around 360° smoothly |
| **LB** *(hold + Right Stick)* | **3D Rotate & Tilt** in Google Maps (`Ctrl + Drag`) | — |
| **Right Stick Press** *(hold + move)* | **3D Orbit & Tilt** in Google Earth (`Middle-Click Drag`) | — |
| **RT** / **LT** | Zoom In / Zoom Out (`Mouse Wheel`) | Zoom In / Zoom Out |
| **X** | Right Click | Right Click |
| **B** | `Esc` (Close side panels) | `Esc` (Exit Street View) |
| **Y** | `F11` (Toggle Fullscreen) | `F11` (Toggle Fullscreen) |
| **Start** | Pause / Resume controller | Pause / Resume controller |

---

## Build from Source

Requires Windows 10/11 (uses the built-in .NET Framework 4.x C# compiler `csc.exe`—no Visual Studio install needed):

```cmd
git clone https://github.com/forarcbrowser1/xbox-controller-studio.git
cd xbox-controller-studio
build.bat
```

Or compile directly:

```cmd
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /out:XboxControllerStudio.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll src\XboxControllerStudio.cs
```

---

## License

[MIT](LICENSE)
