using System.Drawing;
using System.Windows.Forms;
using XboxControllerStudio.Core;

namespace XboxControllerStudio.App;

public sealed class TrayManager : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _openItem;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _profilesMenu;
    private readonly ToolStripMenuItem _exitItem;
    private readonly Action<string> _onSwitchProfile;

    private Icon _activeIcon;
    private Icon _pausedIcon;
    private bool _disposed;

    public TrayManager(
        Action onOpenStudio,
        Action onTogglePause,
        Action<string> onSwitchProfile,
        Action onExit)
    {
        _onSwitchProfile = onSwitchProfile;
        _activeIcon = AppIconFactory.CreateTrayIcon(paused: false);
        _pausedIcon = AppIconFactory.CreateTrayIcon(paused: true);

        _menu = new ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(),
            ForeColor = Color.FromArgb(248, 250, 252),
            BackColor = Color.FromArgb(13, 16, 20),
            ShowImageMargin = false
        };

        _openItem = new ToolStripMenuItem("Open Studio", null, (_, _) => onOpenStudio())
        {
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            ForeColor = Color.FromArgb(248, 250, 252)
        };
        _pauseItem = new ToolStripMenuItem("Pause Mapping", null, (_, _) => onTogglePause())
        {
            ForeColor = Color.FromArgb(248, 250, 252)
        };
        _profilesMenu = new ToolStripMenuItem("Switch Profile")
        {
            ForeColor = Color.FromArgb(248, 250, 252)
        };
        _exitItem = new ToolStripMenuItem("Exit", null, (_, _) => onExit())
        {
            ForeColor = Color.FromArgb(248, 250, 252)
        };

        _menu.Items.Add(_openItem);
        _menu.Items.Add(_pauseItem);
        _menu.Items.Add(_profilesMenu);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _activeIcon,
            Text = "Xbox Controller Studio (Active)",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => onOpenStudio();
    }

    public void UpdateState(bool paused, IReadOnlyList<Profile> profiles, string activeProfileId)
    {
        if (_disposed)
        {
            return;
        }

        _pauseItem.Text = paused ? "Resume Mapping" : "Pause Mapping";
        _notifyIcon.Icon = paused ? _pausedIcon : _activeIcon;
        _notifyIcon.Text = paused
            ? "Xbox Controller Studio (Paused)"
            : "Xbox Controller Studio (Active)";

        _profilesMenu.DropDownItems.Clear();
        foreach (var profile in profiles)
        {
            string id = profile.Id;
            bool isActive = string.Equals(id, activeProfileId, StringComparison.Ordinal);
            var item = new ToolStripMenuItem(isActive ? $"● {profile.Name}" : profile.Name)
            {
                Checked = isActive,
                ForeColor = isActive ? Color.FromArgb(74, 222, 128) : Color.FromArgb(248, 250, 252),
                BackColor = Color.FromArgb(13, 16, 20)
            };
            item.Click += (_, _) => _onSwitchProfile(id);
            _profilesMenu.DropDownItems.Add(item);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _activeIcon.Dispose();
        _pausedIcon.Dispose();
    }

    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColorTable()) { }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected
                ? Color.FromArgb(248, 250, 252)
                : e.Item.ForeColor;
            base.OnRenderItemText(e);
        }
    }

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color MenuBorder => Color.FromArgb(35, 42, 51);
        public override Color MenuItemBorder => Color.FromArgb(34, 197, 94);
        public override Color MenuItemSelected => Color.FromArgb(26, 33, 42);
        public override Color MenuStripGradientBegin => Color.FromArgb(13, 16, 20);
        public override Color MenuStripGradientEnd => Color.FromArgb(13, 16, 20);
        public override Color ToolStripDropDownBackground => Color.FromArgb(13, 16, 20);
        public override Color ImageMarginGradientBegin => Color.FromArgb(13, 16, 20);
        public override Color ImageMarginGradientMiddle => Color.FromArgb(13, 16, 20);
        public override Color ImageMarginGradientEnd => Color.FromArgb(13, 16, 20);
        public override Color SeparatorDark => Color.FromArgb(35, 42, 51);
        public override Color SeparatorLight => Color.FromArgb(35, 42, 51);
    }
}
