// Standalone Windows Framework process. It never downloads or installs files.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

internal sealed class UpdateSplash : Form
{
    private readonly EventWaitHandle shown, finished;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly string version;
    private readonly bool animate = SystemInformation.IsMenuAnimationEnabled;
    private bool timedOut;
    private readonly float scale;
    private readonly Bitmap logo;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length != 2 || !Guid.TryParseExact(args[0], "N", out _) || args[1].Length > 48) return;
        SetProcessDPIAware();
        string key = @"Local\LegendsIdleTransition." + args[0];
        try
        {
            using (var ready = EventWaitHandle.OpenExisting(key))
            using (var done = EventWaitHandle.OpenExisting(key + ".Done"))
            using (var form = new UpdateSplash(ready, done, args[1]))
                Application.Run(form);
        }
        catch (WaitHandleCannotBeOpenedException) { }
    }

    private UpdateSplash(EventWaitHandle ready, EventWaitHandle done, string target)
    {
        using (var stream = typeof(UpdateSplash).Assembly.GetManifestResourceStream("LegendsIdleMark.png"))
        using (var image = Image.FromStream(stream))
            logo = new Bitmap(image);
        shown = ready;
        finished = done;
        version = target;
        Text = "Legends Idle · Atualização";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(10, 19, 31);
        AutoScaleMode = AutoScaleMode.None;
        using (var screen = Graphics.FromHwnd(IntPtr.Zero)) scale = screen.DpiX / 96f;
        ClientSize = new Size((int)Math.Round(416 * scale), (int)Math.Round(208 * scale));
        DoubleBuffered = true;
        timer.Interval = animate ? 32 : 150;
        timer.Tick += (s, e) =>
        {
            if (finished.WaitOne(0) || clock.Elapsed.TotalSeconds >= 55) { Close(); return; }
            bool timeout = clock.Elapsed.TotalSeconds >= 45;
            if (animate || timedOut != timeout) Invalidate();
            timedOut = timeout;
        };
        Shown += (s, e) => { Refresh(); shown.Set(); timer.Start(); };
        FormClosed += (s, e) => { timer.Dispose(); logo.Dispose(); };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.ScaleTransform(scale, scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var background = new LinearGradientBrush(new Rectangle(0, 0, 416, 208),
            Color.FromArgb(22, 41, 59), BackColor, 75f))
            g.FillRectangle(background, 0, 0, 416, 208);
        var gold = Color.FromArgb(231, 194, 130);
        using (var border = new Pen(Color.FromArgb(135, 106, 63)))
            g.DrawRectangle(border, .5f, .5f, 415, 207);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(logo, 172, 10, 72, 73);
        DrawLabel(g, "LEGENDS IDLE", 84, 21, "Georgia", gold);
        DrawLabel(g, timedOut ? "Se o launcher não abrir, inicie-o novamente."
            : "Instalando a versão " + version + " e reiniciando…", 119, 14, "Segoe UI", Color.WhiteSmoke);
        var track = new Rectangle(38, 170, 340, 4);
        using (var line = new SolidBrush(Color.FromArgb(43, 61, 81))) g.FillRectangle(line, track);
        if (!animate || timedOut) return;
        int offset = (int)(222 * (1 - Math.Cos(clock.Elapsed.TotalSeconds * 2.8))) - 102;
        var pulse = new Rectangle(track.X + offset, track.Y, 104, track.Height);
        g.SetClip(track);
        using (var glow = new LinearGradientBrush(pulse, Color.Transparent, gold, 0f))
        {
            glow.SetBlendTriangularShape(0.5f);
            g.FillRectangle(glow, pulse);
        }
    }

    private static void DrawLabel(Graphics g, string text, int y, float size, string family, Color color)
    {
        using (var font = new Font(family, size, size > 16 ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
        using (var ink = new SolidBrush(color))
        using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(text, font, ink, new RectangleF(4, y, 408, 29), format);
    }
}
