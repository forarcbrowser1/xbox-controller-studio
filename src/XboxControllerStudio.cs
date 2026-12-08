using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace XboxControllerStudio
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct XINPUT_GAMEPAD
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct XINPUT_STATE
        {
            public uint dwPacketNumber;
            public XINPUT_GAMEPAD Gamepad;
        }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState_1_4(uint dwUserIndex, out XINPUT_STATE pState);

        [DllImport("xinput1_3.dll", EntryPoint = "XInputGetState")]
        private static extern uint XInputGetState_1_3(uint dwUserIndex, out XINPUT_STATE pState);

        public static uint GetXInputState(uint index, out XINPUT_STATE state)
        {
            try { return XInputGetState_1_4(index, out state); }
            catch (DllNotFoundException)
            {
                try { return XInputGetState_1_3(index, out state); }
                catch { state = new XINPUT_STATE(); return 1167; }
            }
        }

        public const int INPUT_MOUSE = 0;
        public const int INPUT_KEYBOARD = 1;
        public const uint MOUSEEVENTF_MOVE = 0x0001;
        public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        public const uint MOUSEEVENTF_LEFTUP = 0x0004;
        public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        public const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        public const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        public const uint MOUSEEVENTF_WHEEL = 0x0800;
        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct INPUT_UNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public int type;
            public INPUT_UNION u;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKeyW(uint uCode, uint uMapType);

        private static readonly HashSet<ushort> ExtendedVks = new HashSet<ushort>
        {
            0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2E, 0x5B
        };

        public static void SendMouse(uint flags, int dx = 0, int dy = 0, int wheelDelta = 0)
        {
            var inp = new INPUT
            {
                type = INPUT_MOUSE,
                u = new INPUT_UNION
                {
                    mi = new MOUSEINPUT
                    {
                        dx = dx,
                        dy = dy,
                        mouseData = unchecked((uint)wheelDelta),
                        dwFlags = flags,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };
            SendInput(1, new[] { inp }, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void SendKey(ushort vk, bool pressed)
        {
            uint flags = pressed ? 0u : KEYEVENTF_KEYUP;
            if (ExtendedVks.Contains(vk)) flags |= KEYEVENTF_EXTENDEDKEY;
            ushort scan = (ushort)MapVirtualKeyW(vk, 0);
            var inp = new INPUT
            {
                type = INPUT_KEYBOARD,
                u = new INPUT_UNION
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = scan,
                        dwFlags = flags,
                        time = 0,
                        dwExtraInfo = IntPtr.Zero
                    }
                }
            };
            SendInput(1, new[] { inp }, Marshal.SizeOf(typeof(INPUT)));
        }
    }

    public class AppConfig
    {
        public double cursor_speed = 22.0;
        public int left_deadzone = 9500;
        public int right_deadzone = 7000;
        public string left_stick_mode = "arrows";
        public string right_stick_mode = "mouse";
        public Dictionary<string, string> bindings = new Dictionary<string, string>();

        public static AppConfig CreateDefault()
        {
            return new AppConfig
            {
                cursor_speed = 22.0,
                left_deadzone = 9500,
                right_deadzone = 7000,
                left_stick_mode = "arrows",
                right_stick_mode = "mouse",
                bindings = new Dictionary<string, string>
                {
                    { "A", "left_click" },
                    { "B", "key:VK_ESCAPE" },
                    { "X", "right_click" },
                    { "Y", "key:VK_F11" },
                    { "LB", "ctrl_left_drag" },
                    { "RB", "left_click" },
                    { "LT", "wheel_down" },
                    { "RT", "wheel_up" },
                    { "LS", "none" },
                    { "RS", "middle_click" },
                    { "DPAD_UP", "key:VK_UP" },
                    { "DPAD_DOWN", "key:VK_DOWN" },
                    { "DPAD_LEFT", "key:VK_LEFT" },
                    { "DPAD_RIGHT", "key:VK_RIGHT" },
                    { "START", "toggle_pause" },
                    { "BACK", "none" }
                }
            };
        }

        public static AppConfig Load(string path)
        {
            var def = CreateDefault();
            try
            {
                if (!File.Exists(path))
                {
                    def.Save(path);
                    return def;
                }
                var ser = new JavaScriptSerializer();
                var loaded = ser.Deserialize<AppConfig>(File.ReadAllText(path));
                if (loaded == null) return def;
                if (loaded.bindings == null) loaded.bindings = def.bindings;
                foreach (var kv in def.bindings)
                {
                    if (!loaded.bindings.ContainsKey(kv.Key))
                        loaded.bindings[kv.Key] = kv.Value;
                }
                return loaded;
            }
            catch { return def; }
        }

        public void Save(string path)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            var ser = new JavaScriptSerializer();
            File.WriteAllText(path, ser.Serialize(this));
        }
    }

    internal class MapperEngine
    {
        public static readonly Dictionary<string, ushort> ButtonMasks = new Dictionary<string, ushort>
        {
            { "DPAD_UP", 0x0001 },
            { "DPAD_DOWN", 0x0002 },
            { "DPAD_LEFT", 0x0004 },
            { "DPAD_RIGHT", 0x0008 },
            { "START", 0x0010 },
            { "BACK", 0x0020 },
            { "LS", 0x0040 },
            { "RS", 0x0080 },
            { "LB", 0x0100 },
            { "RB", 0x0200 },
            { "A", 0x1000 },
            { "B", 0x2000 },
            { "X", 0x4000 },
            { "Y", 0x8000 }
        };

        private static readonly Dictionary<string, ushort> VkMap = new Dictionary<string, ushort>
        {
            { "VK_BACK", 0x08 }, { "VK_TAB", 0x09 }, { "VK_RETURN", 0x0D },
            { "VK_CONTROL", 0x11 }, { "VK_ESCAPE", 0x1B }, { "VK_SPACE", 0x20 },
            { "VK_LEFT", 0x25 }, { "VK_UP", 0x26 }, { "VK_RIGHT", 0x27 }, { "VK_DOWN", 0x28 },
            { "VK_LWIN", 0x5B }, { "VK_F11", 0x7A },
            { "VK_W", 0x57 }, { "VK_A", 0x41 }, { "VK_S", 0x53 }, { "VK_D", 0x44 },
            { "VK_N", 0x4E }, { "VK_R", 0x52 }
        };

        public bool Paused { get; set; }
        public bool Connected { get; private set; }
        public Native.XINPUT_GAMEPAD LastGamepad { get; private set; }

        private readonly string _configPath;
        private AppConfig _cfg;
        private DateTime _lastConfigMtime;
        private int _tickCount;

        private readonly HashSet<string> _prevActive = new HashSet<string>();
        private HashSet<ushort> _heldKeys = new HashSet<ushort>();
        private bool _leftHeld, _rightHeld, _middleHeld;
        private double _remX, _remY;
        private long _lastWheelMs;

        public MapperEngine(string configPath)
        {
            _configPath = configPath;
            ReloadConfig();
        }

        public void ReloadConfig()
        {
            _cfg = AppConfig.Load(_configPath);
            if (File.Exists(_configPath))
                _lastConfigMtime = File.GetLastWriteTimeUtc(_configPath);
        }

        public void ReleaseAll()
        {
            foreach (var vk in _heldKeys) Native.SendKey(vk, false);
            _heldKeys.Clear();
            if (_leftHeld) { Native.SendMouse(Native.MOUSEEVENTF_LEFTUP); _leftHeld = false; }
            if (_rightHeld) { Native.SendMouse(Native.MOUSEEVENTF_RIGHTUP); _rightHeld = false; }
            if (_middleHeld) { Native.SendMouse(Native.MOUSEEVENTF_MIDDLEUP); _middleHeld = false; }
        }

        private static ushort ResolveVk(string action)
        {
            string name = action.Substring(4);
            ushort vk;
            if (VkMap.TryGetValue(name, out vk)) return vk;
            ushort num;
            if (ushort.TryParse(name, out num)) return num;
            return 0;
        }

        private static void NormalizeStick(short x, short y, int deadzone, out double nx, out double ny)
        {
            double mag = Math.Sqrt((double)x * x + (double)y * y);
            if (mag <= deadzone) { nx = 0; ny = 0; return; }
            double norm = Math.Min(1.0, (mag - deadzone) / (32767.0 - deadzone));
            double curved = Math.Pow(norm, 1.7);
            nx = (x / mag) * curved;
            ny = (y / mag) * curved;
        }

        public void Tick()
        {
            _tickCount++;
            if (_tickCount % 60 == 0 && File.Exists(_configPath))
            {
                var mtime = File.GetLastWriteTimeUtc(_configPath);
                if (mtime != _lastConfigMtime)
                {
                    ReloadConfig();
                    ReleaseAll();
                }
            }

            Native.XINPUT_STATE state;
            if (Native.GetXInputState(0, out state) != 0)
            {
                if (Connected) ReleaseAll();
                Connected = false;
                return;
            }

            Connected = true;
            var gp = state.Gamepad;
            LastGamepad = gp;

            var active = new HashSet<string>();
            foreach (var kv in ButtonMasks)
            {
                if ((gp.wButtons & kv.Value) != 0) active.Add(kv.Key);
            }
            if (gp.bLeftTrigger > 40) active.Add("LT");
            if (gp.bRightTrigger > 40) active.Add("RT");

            string act;
            foreach (var inp in active)
            {
                if (!_prevActive.Contains(inp) && _cfg.bindings.TryGetValue(inp, out act) && act == "toggle_pause")
                {
                    Paused = !Paused;
                    if (Paused) ReleaseAll();
                }
            }

            _prevActive.Clear();
            foreach (var a in active) _prevActive.Add(a);

            if (Paused) return;

            var desiredKeys = new HashSet<ushort>();
            bool wantLeft = false, wantRight = false, wantMiddle = false;
            bool wantWheelUp = false, wantWheelDown = false;

            ProcessStick(_cfg.left_stick_mode, gp.sThumbLX, gp.sThumbLY, _cfg.left_deadzone, desiredKeys, ref wantWheelUp, ref wantWheelDown);
            ProcessStick(_cfg.right_stick_mode, gp.sThumbRX, gp.sThumbRY, _cfg.right_deadzone, desiredKeys, ref wantWheelUp, ref wantWheelDown);

            foreach (var inp in active)
            {
                if (!_cfg.bindings.TryGetValue(inp, out act)) continue;
                if (act == "left_click") wantLeft = true;
                else if (act == "right_click") wantRight = true;
                else if (act == "middle_click") wantMiddle = true;
                else if (act == "ctrl_left_drag") { wantLeft = true; desiredKeys.Add(0x11); }
                else if (act == "wheel_up") wantWheelUp = true;
                else if (act == "wheel_down") wantWheelDown = true;
                else if (act.StartsWith("key:"))
                {
                    ushort vk = ResolveVk(act);
                    if (vk != 0) desiredKeys.Add(vk);
                }
            }

            if (wantLeft != _leftHeld) { Native.SendMouse(wantLeft ? Native.MOUSEEVENTF_LEFTDOWN : Native.MOUSEEVENTF_LEFTUP); _leftHeld = wantLeft; }
            if (wantRight != _rightHeld) { Native.SendMouse(wantRight ? Native.MOUSEEVENTF_RIGHTDOWN : Native.MOUSEEVENTF_RIGHTUP); _rightHeld = wantRight; }
            if (wantMiddle != _middleHeld) { Native.SendMouse(wantMiddle ? Native.MOUSEEVENTF_MIDDLEDOWN : Native.MOUSEEVENTF_MIDDLEUP); _middleHeld = wantMiddle; }

            foreach (var vk in desiredKeys) if (!_heldKeys.Contains(vk)) Native.SendKey(vk, true);
            foreach (var vk in _heldKeys) if (!desiredKeys.Contains(vk)) Native.SendKey(vk, false);
            _heldKeys = desiredKeys;

            long nowMs = Environment.TickCount & int.MaxValue;
            if ((wantWheelUp || wantWheelDown) && Math.Abs(nowMs - _lastWheelMs) >= 80)
            {
                Native.SendMouse(Native.MOUSEEVENTF_WHEEL, 0, 0, wantWheelUp ? 120 : -120);
                _lastWheelMs = nowMs;
            }
        }

        private void ProcessStick(string mode, short sx, short sy, int dz, HashSet<ushort> keys, ref bool wUp, ref bool wDown)
        {
            double nx, ny;
            if (mode == "mouse")
            {
                NormalizeStick(sx, sy, dz, out nx, out ny);
                if (nx != 0 || ny != 0)
                {
                    _remX += nx * _cfg.cursor_speed;
                    _remY -= ny * _cfg.cursor_speed;
                    int dx = (int)_remX;
                    int dy = (int)_remY;
                    _remX -= dx;
                    _remY -= dy;
                    if (dx != 0 || dy != 0) Native.SendMouse(Native.MOUSEEVENTF_MOVE, dx, dy);
                }
            }
            else if (mode == "arrows")
            {
                if (sy > dz) keys.Add(0x26);
                else if (sy < -dz) keys.Add(0x28);
                if (sx < -dz) keys.Add(0x25);
                else if (sx > dz) keys.Add(0x27);
            }
            else if (mode == "wasd")
            {
                if (sy > dz) keys.Add(0x57);
                else if (sy < -dz) keys.Add(0x53);
                if (sx < -dz) keys.Add(0x41);
                else if (sx > dz) keys.Add(0x44);
            }
            else if (mode == "scroll")
            {
                if (sy > dz) wUp = true;
                else if (sy < -dz) wDown = true;
            }
        }
    }

    internal class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
        }
    }

    internal class ActionItem
    {
        public string Code { get; set; }
        public string Label { get; set; }
        public override string ToString() { return Label; }
    }

    public class StudioForm : Form
    {
        private const string StartupRegKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupAppName = "XboxControllerStudio";

        private static readonly Color BgRoot = Color.FromArgb(0, 0, 0);
        private static readonly Color BgPanel = Color.FromArgb(14, 14, 14);
        private static readonly Color BgCard = Color.FromArgb(24, 24, 24);
        private static readonly Color Border = Color.FromArgb(46, 46, 46);
        private static readonly Color TextPri = Color.FromArgb(255, 255, 255);
        private static readonly Color TextSec = Color.FromArgb(156, 163, 175);
        private static readonly Color Accent = Color.FromArgb(34, 197, 94);
        private static readonly Color AccentDim = Color.FromArgb(20, 83, 45);
        private static readonly Color Warn = Color.FromArgb(239, 68, 68);

        private static readonly List<ActionItem> Actions = new List<ActionItem>
        {
            new ActionItem { Code = "none", Label = "Disabled (None)" },
            new ActionItem { Code = "left_click", Label = "Left Mouse Click / Hold to Drag" },
            new ActionItem { Code = "right_click", Label = "Right Mouse Click" },
            new ActionItem { Code = "middle_click", Label = "Middle Click (Earth 3D Orbit & Tilt)" },
            new ActionItem { Code = "ctrl_left_drag", Label = "Ctrl + Left Drag (Maps 3D Rotate & Tilt)" },
            new ActionItem { Code = "wheel_up", Label = "Scroll Up (Zoom In)" },
            new ActionItem { Code = "wheel_down", Label = "Scroll Down (Zoom Out)" },
            new ActionItem { Code = "toggle_pause", Label = "Pause / Resume Controller" },
            new ActionItem { Code = "key:VK_UP", Label = "Key: Up Arrow (Forward / Pan Up)" },
            new ActionItem { Code = "key:VK_DOWN", Label = "Key: Down Arrow (Back / Pan Down)" },
            new ActionItem { Code = "key:VK_LEFT", Label = "Key: Left Arrow (Turn / Pan Left)" },
            new ActionItem { Code = "key:VK_RIGHT", Label = "Key: Right Arrow (Turn / Pan Right)" },
            new ActionItem { Code = "key:VK_ESCAPE", Label = "Key: Escape (Exit Street View)" },
            new ActionItem { Code = "key:VK_F11", Label = "Key: F11 (Toggle Fullscreen)" },
            new ActionItem { Code = "key:VK_SPACE", Label = "Key: Space" },
            new ActionItem { Code = "key:VK_RETURN", Label = "Key: Enter" },
            new ActionItem { Code = "key:VK_TAB", Label = "Key: Tab" },
            new ActionItem { Code = "key:VK_LWIN", Label = "Key: Windows Key" },
            new ActionItem { Code = "key:VK_N", Label = "Key: N (Reset North in Earth)" },
            new ActionItem { Code = "key:VK_R", Label = "Key: R (Reset View in Earth)" }
        };

        private static readonly List<ActionItem> StickModes = new List<ActionItem>
        {
            new ActionItem { Code = "mouse", Label = "Mouse Cursor" },
            new ActionItem { Code = "arrows", Label = "Arrow Keys (Pan Map / Street View)" },
            new ActionItem { Code = "wasd", Label = "WASD Keys" },
            new ActionItem { Code = "scroll", Label = "Scroll Wheel (Zoom In / Out)" },
            new ActionItem { Code = "none", Label = "Disabled" }
        };

        private static readonly Dictionary<string, string> Guides = new Dictionary<string, string>
        {
            { "A", "Primary click. Hold A + move Right Stick to drag the map or look 360 in Street View." },
            { "B", "Exit Street View or close active side panels (Escape by default)." },
            { "X", "Context menu / Right-click anywhere on the map or desktop." },
            { "Y", "Toggle browser fullscreen (F11) for immersive Street View." },
            { "LB", "Hold LB + move Right Stick to 3D Rotate & Tilt in Google Maps (Ctrl+Drag)." },
            { "RB", "Ergonomic Left-Click. Hold RB with your index finger while looking around with Right Stick." },
            { "LT", "Analog trigger — pulls Zoom Out (Mouse Wheel Down) while held." },
            { "RT", "Analog trigger — pulls Zoom In (Mouse Wheel Up) while held." },
            { "LS", "Left Thumbstick click. Stick direction pans the map or walks/turns in Street View." },
            { "RS", "Right Thumbstick click. Hold RS + move stick to 3D Orbit & Tilt in Google Earth (Middle-Drag)." },
            { "DPAD_UP", "Step forward in Street View or pan map up." },
            { "DPAD_DOWN", "Step backward in Street View or pan map down." },
            { "DPAD_LEFT", "Turn left in Street View or pan map left." },
            { "DPAD_RIGHT", "Turn right in Street View or pan map right." },
            { "START", "Pause or resume controller input anytime (handy before launching PC games)." },
            { "BACK", "View / Back button. Assign any shortcut you want." }
        };

        private readonly string _configPath;
        private readonly MapperEngine _engine;
        private readonly EventWaitHandle _wakeEvent;
        private AppConfig _cfg;
        private string _selected = "A";
        private bool _capturingKey;
        private bool _suppressEvents;

        private readonly Dictionary<string, RectangleF> _hitRegions = new Dictionary<string, RectangleF>();
        private readonly HashSet<string> _pressedNow = new HashSet<string>();

        private DoubleBufferedPanel _canvas;
        private Label _connLabel, _selTitle, _selGuide, _readoutLabel, _statusLabel;
        private ComboBox _actionCombo, _lsCombo, _rsCombo;
        private Button _captureBtn, _pauseBtn;
        private TrackBar _speedTrack;
        private ListBox _bindingsList;
        private CheckBox _autoFollowChk, _startupChk;
        private NotifyIcon _trayIcon;
        private System.Windows.Forms.Timer _pollTimer;

        public StudioForm(bool startMinimized, EventWaitHandle wakeEvent)
        {
            _wakeEvent = wakeEvent;
            string appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XboxControllerStudio");
            _configPath = Path.Combine(appDataDir, "config.json");
            _cfg = AppConfig.Load(_configPath);
            _engine = new MapperEngine(_configPath);

            Text = "Xbox Controller Studio";
            BackColor = BgRoot;
            ForeColor = TextPri;
            Size = new Size(1060, 670);
            MinimumSize = new Size(940, 600);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;

            BuildHitRegions();
            BuildUi();
            SetupTray();
            RefreshInspector();
            RefreshBindingsList();

            _pollTimer = new System.Windows.Forms.Timer { Interval = 10 };
            _pollTimer.Tick += PollTick;
            _pollTimer.Start();

            if (startMinimized)
            {
                WindowState = FormWindowState.Minimized;
                ShowInTaskbar = false;
                Load += (s, e) => Hide();
            }
        }

        private void BuildHitRegions()
        {
            _hitRegions["LT"] = new RectangleF(105, 22, 76, 34);
            _hitRegions["RT"] = new RectangleF(355, 22, 76, 34);
            _hitRegions["LB"] = new RectangleF(100, 68, 90, 30);
            _hitRegions["RB"] = new RectangleF(346, 68, 90, 30);
            _hitRegions["LS"] = new RectangleF(114, 140, 68, 68);
            _hitRegions["RS"] = new RectangleF(290, 200, 68, 68);
            _hitRegions["DPAD_UP"] = new RectangleF(196, 198, 28, 26);
            _hitRegions["DPAD_DOWN"] = new RectangleF(196, 250, 28, 26);
            _hitRegions["DPAD_LEFT"] = new RectangleF(168, 224, 28, 26);
            _hitRegions["DPAD_RIGHT"] = new RectangleF(224, 224, 28, 26);
            _hitRegions["BACK"] = new RectangleF(216, 152, 26, 26);
            _hitRegions["START"] = new RectangleF(292, 152, 26, 26);
            _hitRegions["Y"] = new RectangleF(372, 118, 34, 34);
            _hitRegions["X"] = new RectangleF(336, 154, 34, 34);
            _hitRegions["B"] = new RectangleF(408, 154, 34, 34);
            _hitRegions["A"] = new RectangleF(372, 190, 34, 34);
        }

        private void BuildUi()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = BgPanel, Padding = new Padding(14, 0, 14, 0) };
            header.Paint += (s, e) => e.Graphics.DrawLine(new Pen(Border), 0, header.Height - 1, header.Width, header.Height - 1);
            Controls.Add(header);

            var title = new Label
            {
                Text = "XBOX CONTROLLER STUDIO",
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                ForeColor = TextPri,
                AutoSize = true,
                Location = new Point(16, 15)
            };
            header.Controls.Add(title);

            _connLabel = new Label
            {
                Text = "Checking controller...",
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = TextSec,
                AutoSize = true,
                Location = new Point(240, 17)
            };
            header.Controls.Add(_connLabel);

            _startupChk = new CheckBox
            {
                Text = "Start with Windows",
                Checked = IsStartupEnabled(),
                ForeColor = TextSec,
                Font = new Font("Segoe UI", 9f),
                Dock = DockStyle.Right,
                Width = 140,
                TextAlign = ContentAlignment.MiddleLeft
            };
            _startupChk.CheckedChanged += (s, e) => SetStartupEnabled(_startupChk.Checked);
            header.Controls.Add(_startupChk);

            var resetBtn = MakeButton("Reset Defaults", 115, (s, e) => ResetDefaults());
            resetBtn.Dock = DockStyle.Right;
            header.Controls.Add(resetBtn);

            _pauseBtn = MakeButton("Active (Click to Pause)", 175, (s, e) =>
            {
                _engine.Paused = !_engine.Paused;
                if (_engine.Paused) _engine.ReleaseAll();
                UpdatePauseButton();
            });
            _pauseBtn.Dock = DockStyle.Right;
            header.Controls.Add(_pauseBtn);

            var body = new Panel { Dock = DockStyle.Fill, BackColor = BgRoot, Padding = new Padding(12) };
            Controls.Add(body);
            body.BringToFront();

            var right = new Panel { Dock = DockStyle.Right, Width = 410, BackColor = BgPanel, Padding = new Padding(12) };
            body.Controls.Add(right);

            var selCard = new Panel { Dock = DockStyle.Top, Height = 175, BackColor = BgCard, Padding = new Padding(12) };
            right.Controls.Add(selCard);

            _selTitle = new Label { Text = "Control: A", Font = new Font("Segoe UI", 12f, FontStyle.Bold), ForeColor = TextPri, Dock = DockStyle.Top, Height = 26 };
            _selGuide = new Label { Text = "", Font = new Font("Segoe UI", 9f), ForeColor = TextSec, Dock = DockStyle.Top, Height = 56 };

            var assignLbl = new Label { Text = "Assigned Action", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = TextSec, Dock = DockStyle.Top, Height = 20 };
            var comboRow = new Panel { Dock = DockStyle.Top, Height = 32 };

            _actionCombo = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = BgPanel, ForeColor = TextPri, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9.5f) };
            _actionCombo.SelectedIndexChanged += (s, e) => OnActionChanged();

            _captureBtn = MakeButton("Capture Key", 95, (s, e) => StartKeyCapture());
            _captureBtn.Dock = DockStyle.Right;

            comboRow.Controls.Add(_actionCombo);
            comboRow.Controls.Add(_captureBtn);

            selCard.Controls.Add(comboRow);
            selCard.Controls.Add(assignLbl);
            selCard.Controls.Add(_selGuide);
            selCard.Controls.Add(_selTitle);

            var tuneCard = new Panel { Dock = DockStyle.Top, Height = 158, BackColor = BgCard, Padding = new Padding(12, 8, 12, 8) };
            right.Controls.Add(tuneCard);
            tuneCard.BringToFront();

            var tuneHdr = new Label { Text = "STICKS & SENSITIVITY", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = TextSec, Dock = DockStyle.Top, Height = 22 };
            tuneCard.Controls.Add(tuneHdr);

            _lsCombo = AddStickRow(tuneCard, "Left Stick", _cfg.left_stick_mode, m => { _cfg.left_stick_mode = m; SaveAndReload(); });
            _rsCombo = AddStickRow(tuneCard, "Right Stick", _cfg.right_stick_mode, m => { _cfg.right_stick_mode = m; SaveAndReload(); });

            var spRow = new Panel { Dock = DockStyle.Top, Height = 42 };
            spRow.Controls.Add(new Label { Text = "Cursor Speed", ForeColor = TextPri, Font = new Font("Segoe UI", 9f), Dock = DockStyle.Left, Width = 92, TextAlign = ContentAlignment.MiddleLeft });
            _speedTrack = new TrackBar { Minimum = 6, Maximum = 45, Value = (int)_cfg.cursor_speed, TickStyle = TickStyle.None, Dock = DockStyle.Fill, BackColor = BgCard };
            _speedTrack.Scroll += (s, e) => { _cfg.cursor_speed = _speedTrack.Value; SaveAndReload(); };
            spRow.Controls.Add(_speedTrack);
            tuneCard.Controls.Add(spRow);
            spRow.BringToFront();

            _statusLabel = new Label { Text = "Ready — changes apply live", ForeColor = Accent, Font = new Font("Segoe UI", 9f), Dock = DockStyle.Bottom, Height = 24 };
            right.Controls.Add(_statusLabel);

            _bindingsList = new ListBox
            {
                Dock = DockStyle.Fill,
                BackColor = BgCard,
                ForeColor = TextPri,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Consolas", 9f),
                IntegralHeight = false
            };
            _bindingsList.SelectedIndexChanged += (s, e) =>
            {
                if (_bindingsList.SelectedIndex >= 0)
                {
                    var keys = new List<string>(_cfg.bindings.Keys);
                    if (_bindingsList.SelectedIndex < keys.Count)
                    {
                        _selected = keys[_bindingsList.SelectedIndex];
                        RefreshInspector();
                        _canvas.Invalidate();
                    }
                }
            };
            right.Controls.Add(_bindingsList);
            _bindingsList.BringToFront();

            var left = new Panel { Dock = DockStyle.Fill, BackColor = BgPanel, Padding = new Padding(8) };
            body.Controls.Add(left);
            left.BringToFront();

            var leftTop = new Panel { Dock = DockStyle.Top, Height = 30 };
            leftTop.Controls.Add(new Label { Text = "INTERACTIVE CONTROLLER (CLICK TO ASSIGN)", ForeColor = TextSec, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Dock = DockStyle.Left, AutoSize = true, Padding = new Padding(4, 6, 0, 0) });
            _autoFollowChk = new CheckBox { Text = "Auto-select pressed input", Checked = true, ForeColor = TextSec, Font = new Font("Segoe UI", 9f), Dock = DockStyle.Right, AutoSize = true };
            leftTop.Controls.Add(_autoFollowChk);
            left.Controls.Add(leftTop);

            _readoutLabel = new Label { Text = "Waiting for controller...", ForeColor = TextSec, BackColor = BgCard, Font = new Font("Consolas", 9f), Dock = DockStyle.Bottom, Height = 30, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(10, 0, 0, 0) };
            left.Controls.Add(_readoutLabel);

            _canvas = new DoubleBufferedPanel { Dock = DockStyle.Fill, BackColor = BgPanel };
            _canvas.Paint += DrawController;
            _canvas.MouseClick += CanvasClick;
            left.Controls.Add(_canvas);
            _canvas.BringToFront();
        }

        private static bool IsStartupEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(StartupRegKey, false))
                    return key != null && key.GetValue(StartupAppName) != null;
            }
            catch { return false; }
        }

        private void SetStartupEnabled(bool enable)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(StartupRegKey, true))
                {
                    if (key == null) return;
                    if (enable)
                        key.SetValue(StartupAppName, "\"" + Application.ExecutablePath + "\" --background");
                    else
                        key.DeleteValue(StartupAppName, false);
                }
                _statusLabel.Text = enable ? "Auto-start with Windows enabled" : "Auto-start with Windows disabled";
            }
            catch { }
        }

        private ComboBox AddStickRow(Panel parent, string label, string currentCode, Action<string> onChange)
        {
            var row = new Panel { Dock = DockStyle.Top, Height = 32 };
            row.Controls.Add(new Label { Text = label, ForeColor = TextPri, Font = new Font("Segoe UI", 9f), Dock = DockStyle.Left, Width = 92, TextAlign = ContentAlignment.MiddleLeft });
            var cb = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, BackColor = BgPanel, ForeColor = TextPri, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 9f) };
            foreach (var m in StickModes) cb.Items.Add(m);
            for (int i = 0; i < StickModes.Count; i++) if (StickModes[i].Code == currentCode) cb.SelectedIndex = i;
            cb.SelectedIndexChanged += (s, e) =>
            {
                var item = cb.SelectedItem as ActionItem;
                if (!_suppressEvents && item != null) onChange(item.Code);
            };
            row.Controls.Add(cb);
            parent.Controls.Add(row);
            row.BringToFront();
            return cb;
        }

        private Button MakeButton(string text, int width, EventHandler onClick)
        {
            var btn = new Button
            {
                Text = text,
                Width = width,
                BackColor = BgCard,
                ForeColor = TextPri,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderColor = Border;
            btn.Click += onClick;
            return btn;
        }

        private void SetupTray()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open Xbox Controller Studio", null, (s, e) => RestoreFromTray());
            menu.Items.Add("Pause / Resume Mapper", null, (s, e) =>
            {
                _engine.Paused = !_engine.Paused;
                if (_engine.Paused) _engine.ReleaseAll();
                UpdatePauseButton();
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (s, e) =>
            {
                _engine.ReleaseAll();
                _trayIcon.Visible = false;
                Application.Exit();
            });

            _trayIcon = new NotifyIcon
            {
                Icon = SystemIcons.Application,
                Text = "Xbox Controller Studio (Active)",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (s, e) => RestoreFromTray();
        }

        private void RestoreFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                ShowInTaskbar = false;
                return;
            }
            _engine.ReleaseAll();
            _trayIcon.Visible = false;
            base.OnFormClosing(e);
        }

        private void DrawController(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            float ox = Math.Max(10, (_canvas.Width - 536) / 2f);
            float oy = Math.Max(10, (_canvas.Height - 360) / 2f);
            g.TranslateTransform(ox, oy);

            var bodyPts = new[]
            {
                new PointF(115, 105), new PointF(421, 105), new PointF(472, 165),
                new PointF(492, 295), new PointF(445, 345), new PointF(378, 305),
                new PointF(336, 260), new PointF(200, 260), new PointF(158, 305),
                new PointF(91, 345), new PointF(44, 295), new PointF(64, 165)
            };
            using (var bodyBrush = new SolidBrush(BgCard))
            using (var bodyPen = new Pen(Border, 2))
            {
                g.FillClosedCurve(bodyBrush, bodyPts, FillMode.Alternate, 0.35f);
                g.DrawClosedCurve(bodyPen, bodyPts, 0.35f, FillMode.Alternate);
            }

            foreach (var kv in _hitRegions)
            {
                string k = kv.Key;
                RectangleF r = kv.Value;
                bool pressed = _pressedNow.Contains(k);
                bool selected = k == _selected;

                Color fill = pressed ? AccentDim : BgRoot;
                Color stroke = selected ? Accent : (pressed ? Accent : Border);
                float strokeW = selected ? 2.5f : 1.5f;

                bool isCircle = (k == "A" || k == "B" || k == "X" || k == "Y" || k == "LS" || k == "RS" || k == "START" || k == "BACK");
                using (var b = new SolidBrush(fill))
                using (var p = new Pen(stroke, strokeW))
                {
                    if (isCircle) { g.FillEllipse(b, r); g.DrawEllipse(p, r); }
                    else { g.FillRectangle(b, r); g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height); }
                }

                if (k == "LT" || k == "RT")
                {
                    byte val = k == "LT" ? _engine.LastGamepad.bLeftTrigger : _engine.LastGamepad.bRightTrigger;
                    if (val > 5)
                    {
                        float h = (val / 255f) * (r.Height - 4);
                        using (var tb = new SolidBrush(Accent))
                            g.FillRectangle(tb, r.X + 2, r.Bottom - 2 - h, r.Width - 4, h);
                    }
                }

                if (k == "LS" || k == "RS")
                {
                    short sx = k == "LS" ? _engine.LastGamepad.sThumbLX : _engine.LastGamepad.sThumbRX;
                    short sy = k == "LS" ? _engine.LastGamepad.sThumbLY : _engine.LastGamepad.sThumbRY;
                    float cx = r.X + r.Width / 2f + (sx / 32767f) * 18f;
                    float cy = r.Y + r.Height / 2f - (sy / 32767f) * 18f;
                    using (var db = new SolidBrush(pressed ? Accent : Color.FromArgb(64, 64, 64)))
                    using (var dp = new Pen(TextSec, 1.5f))
                    {
                        g.FillEllipse(db, cx - 12, cy - 12, 24, 24);
                        g.DrawEllipse(dp, cx - 12, cy - 12, 24, 24);
                    }
                }
                else
                {
                    string lbl = k == "DPAD_UP" ? "^" : k == "DPAD_DOWN" ? "v" : k == "DPAD_LEFT" ? "<" : k == "DPAD_RIGHT" ? ">" : k == "START" ? "St" : k == "BACK" ? "Bk" : k;
                    using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    using (var fnt = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                    using (var tb = new SolidBrush(TextPri))
                        g.DrawString(lbl, fnt, tb, r, sf);
                }
            }
        }

        private void CanvasClick(object sender, MouseEventArgs e)
        {
            float ox = Math.Max(10, (_canvas.Width - 536) / 2f);
            float oy = Math.Max(10, (_canvas.Height - 360) / 2f);
            float x = e.X - ox;
            float y = e.Y - oy;

            foreach (var kv in _hitRegions)
            {
                if (kv.Value.Contains(x, y))
                {
                    _selected = kv.Key;
                    RefreshInspector();
                    _canvas.Invalidate();
                    return;
                }
            }
        }

        private void RefreshInspector()
        {
            _suppressEvents = true;
            _selTitle.Text = "Control: " + _selected;
            string g;
            _selGuide.Text = Guides.TryGetValue(_selected, out g) ? g : "";

            string c;
            string code = _cfg.bindings.TryGetValue(_selected, out c) ? c : "none";
            _actionCombo.Items.Clear();
            int matchIdx = -1;
            for (int i = 0; i < Actions.Count; i++)
            {
                _actionCombo.Items.Add(Actions[i]);
                if (Actions[i].Code == code) matchIdx = i;
            }
            if (matchIdx == -1)
            {
                var custom = new ActionItem { Code = code, Label = "Custom Key (" + code + ")" };
                _actionCombo.Items.Insert(0, custom);
                matchIdx = 0;
            }
            _actionCombo.SelectedIndex = matchIdx;
            _suppressEvents = false;
        }

        private void RefreshBindingsList()
        {
            _bindingsList.Items.Clear();
            foreach (var kv in _cfg.bindings)
            {
                string lbl = kv.Value;
                foreach (var a in Actions) if (a.Code == kv.Value) { lbl = a.Label; break; }
                _bindingsList.Items.Add(string.Format("{0,-11} -> {1}", kv.Key, lbl));
            }
        }

        private void OnActionChanged()
        {
            if (_suppressEvents) return;
            var item = _actionCombo.SelectedItem as ActionItem;
            if (item != null)
            {
                _cfg.bindings[_selected] = item.Code;
                SaveAndReload();
                RefreshBindingsList();
            }
        }

        private void StartKeyCapture()
        {
            _capturingKey = true;
            _captureBtn.Text = "Press Key...";
            _captureBtn.BackColor = AccentDim;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_capturingKey)
            {
                _capturingKey = false;
                _captureBtn.Text = "Capture Key";
                _captureBtn.BackColor = BgCard;
                _cfg.bindings[_selected] = "key:" + e.KeyValue;
                SaveAndReload();
                RefreshInspector();
                RefreshBindingsList();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        private void ResetDefaults()
        {
            _cfg = AppConfig.CreateDefault();
            _suppressEvents = true;
            _speedTrack.Value = (int)_cfg.cursor_speed;
            for (int i = 0; i < StickModes.Count; i++)
            {
                if (StickModes[i].Code == _cfg.left_stick_mode) _lsCombo.SelectedIndex = i;
                if (StickModes[i].Code == _cfg.right_stick_mode) _rsCombo.SelectedIndex = i;
            }
            _suppressEvents = false;
            SaveAndReload();
            RefreshInspector();
            RefreshBindingsList();
            _statusLabel.Text = "Reset to Google Maps & Street View defaults";
        }

        private void SaveAndReload()
        {
            _cfg.Save(_configPath);
            _engine.ReloadConfig();
            _statusLabel.Text = "Saved — applied live";
        }

        private void UpdatePauseButton()
        {
            _pauseBtn.Text = _engine.Paused ? "PAUSED (Click to Resume)" : "Active (Click to Pause)";
            _pauseBtn.ForeColor = _engine.Paused ? Warn : Accent;
            _trayIcon.Text = _engine.Paused ? "Xbox Controller Studio (Paused)" : "Xbox Controller Studio (Active)";
        }

        private void PollTick(object sender, EventArgs e)
        {
            if (_wakeEvent != null && _wakeEvent.WaitOne(0))
                RestoreFromTray();

            _engine.Tick();
            _pressedNow.Clear();

            if (_engine.Connected)
            {
                _connLabel.Text = _engine.Paused ? "Connected (PAUSED)" : "Xbox Controller Connected";
                _connLabel.ForeColor = _engine.Paused ? Warn : Accent;

                var gp = _engine.LastGamepad;
                foreach (var kv in MapperEngine.ButtonMasks)
                    if ((gp.wButtons & kv.Value) != 0) _pressedNow.Add(kv.Key);
                if (gp.bLeftTrigger > 40) _pressedNow.Add("LT");
                if (gp.bRightTrigger > 40) _pressedNow.Add("RT");

                if (Visible && _autoFollowChk.Checked && _pressedNow.Count > 0)
                {
                    foreach (var p in _pressedNow)
                    {
                        if (p != _selected)
                        {
                            _selected = p;
                            RefreshInspector();
                        }
                        break;
                    }
                }

                if (Visible)
                {
                    string act = _pressedNow.Count > 0 ? string.Join(", ", _pressedNow) : "Idle";
                    _readoutLabel.Text = string.Format("Active: {0,-14} | LS({1,6},{2,6}) | RS({3,6},{4,6}) | LT:{5,3} RT:{6,3}",
                        act, gp.sThumbLX, gp.sThumbLY, gp.sThumbRX, gp.sThumbRY, gp.bLeftTrigger, gp.bRightTrigger);
                    _canvas.Invalidate();
                }
            }
            else
            {
                _connLabel.Text = "Disconnected — Plug in Xbox Controller";
                _connLabel.ForeColor = Warn;
                if (Visible)
                {
                    _readoutLabel.Text = "Waiting for Xbox controller...";
                    _canvas.Invalidate();
                }
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            bool createdNew;
            using (var mutex = new Mutex(true, "Global\\XboxControllerStudio_SingleInstance", out createdNew))
            using (var wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "Global\\XboxControllerStudio_Wake"))
            {
                if (!createdNew)
                {
                    wakeEvent.Set();
                    return;
                }

                bool bg = args.Length > 0 && args[0] == "--background";
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new StudioForm(bg, wakeEvent));
            }
        }
    }
}
