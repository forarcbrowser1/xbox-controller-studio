using System.Drawing;
using System.Drawing.Drawing2D;

namespace XboxControllerStudio.App;

public static class AppIconFactory
{
    private const string EmbeddedIconResourceName = "XboxControllerStudio.App.Resources.app.ico";

    public static Icon CreateAppIcon()
    {
        try
        {
            using Stream? stream = typeof(AppIconFactory).Assembly.GetManifestResourceStream(EmbeddedIconResourceName);
            if (stream != null)
            {
                return new Icon(stream);
            }
        }
        catch
        {
            // Fall back to programmatic icon rendering if resource is unavailable.
        }

        return RenderProgrammaticIcon(paused: false);
    }

    public static Icon CreateTrayIcon(bool paused)
    {
        if (!paused)
        {
            return CreateAppIcon();
        }

        return RenderProgrammaticIcon(paused: true);
    }

    private static Icon RenderProgrammaticIcon(bool paused)
    {
        const int size = 32;
        using var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        Color ringColor = paused
            ? Color.FromArgb(245, 158, 11)   // Amber when paused
            : Color.FromArgb(34, 197, 94);   // Xbox green when active

        using var bgBrush = new SolidBrush(Color.FromArgb(13, 16, 20));
        using var ringPen = new Pen(ringColor, 2.2f);
        g.FillEllipse(bgBrush, 2, 2, size - 4, size - 4);
        g.DrawEllipse(ringPen, 2.5f, 2.5f, size - 5, size - 5);

        using var armPen = new Pen(ringColor, 3.4f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };
        g.DrawLine(armPen, 9.5f, 9.5f, 22.5f, 22.5f);
        g.DrawLine(armPen, 22.5f, 9.5f, 9.5f, 22.5f);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            NativeWindowMethods.DestroyIcon(hIcon);
        }
    }
}
