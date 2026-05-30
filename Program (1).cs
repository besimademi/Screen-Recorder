using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using SharpAvi.Codecs;
using SharpAvi.Output;

class App
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

class MainForm : Form
{
    readonly Button btn;
    readonly CheckBox chk;
    volatile bool on;
    volatile bool follow = true;
    Thread worker;

    public MainForm()
    {
        Text = "Screen Recorder";
        ClientSize = new Size(290, 120);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        TopMost = true;

        btn = new Button
        {
            Text = "Record",
            Size = new Size(250, 50),
            Location = new Point(20, 10),
            Font = new Font("Segoe UI", 13, FontStyle.Bold),
            BackColor = Color.FromArgb(100, 220, 100),
            FlatStyle = FlatStyle.Flat
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.Click += Toggle;

        chk = new CheckBox
        {
            Text = "Follow mouse  (toggle anytime)",
            Location = new Point(22, 72),
            Checked = true,
            AutoSize = true,
            Font = new Font("Segoe UI", 9)
        };
        chk.CheckedChanged += (s, e) => follow = chk.Checked;

        Controls.Add(btn);
        Controls.Add(chk);
    }

    void Toggle(object s, EventArgs e)
    {
        if (on)
        {
            on = false;
            worker.Join();
            btn.Text = "Record";
            btn.BackColor = Color.FromArgb(100, 220, 100);
        }
        else
        {
            on = true;
            btn.Text = "Stop";
            btn.BackColor = Color.FromArgb(240, 80, 80);
            worker = new Thread(Record) { IsBackground = true };
            worker.Start();
        }
    }

    void Record()
    {
        var scr = Screen.PrimaryScreen.Bounds;
        int fps = 24;

        // AVI at full screen resolution (fixed for the whole recording)
        int w = scr.Width & ~1;
        int h = scr.Height & ~1;

        // Phone crop width (9:16 ratio)
        int pw = h * 9 / 16 & ~1;

        string path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            $"rec_{DateTime.Now:yyyyMMdd_HHmmss}.avi");

        using var writer = new AviWriter(path) { FramesPerSecond = fps };
        var stream = writer.AddMJpegWpfVideoStream(w, h, 85);

        using var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        var buf = new byte[w * h * 4];

        while (on)
        {
            var sw = Stopwatch.StartNew();
            var m = Cursor.Position;

            if (follow)
            {
                // Phone mode: black background + centered 9:16 crop following mouse
                g.Clear(Color.Black);
                int cx = Math.Clamp(m.X - pw / 2, 0, scr.Width - pw);
                int barX = (w - pw) / 2;
                g.CopyFromScreen(cx, 0, barX, 0, new Size(pw, h));

                IntPtr hdc = g.GetHdc();
                DrawIcon(hdc, m.X - cx + barX, m.Y, GetCursor());
                g.ReleaseHdc(hdc);
            }
            else
            {
                // Full screen: capture everything at 1:1
                g.CopyFromScreen(0, 0, 0, 0, new Size(w, h));

                IntPtr hdc = g.GetHdc();
                DrawIcon(hdc, m.X, m.Y, GetCursor());
                g.ReleaseHdc(hdc);
            }

            // Copy bitmap to BGR32 byte array and write frame
            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            bmp.UnlockBits(bd);

            stream.WriteFrame(true, buf, 0, buf.Length);

            int delay = 1000 / fps - (int)sw.ElapsedMilliseconds;
            if (delay > 0) Thread.Sleep(delay);
        }

        BeginInvoke((Action)(() =>
            MessageBox.Show($"Saved to:\n{path}", "Recording Done", MessageBoxButtons.OK, MessageBoxIcon.Information)));
    }

    [DllImport("user32.dll")] static extern IntPtr GetCursor();
    [DllImport("user32.dll")] static extern bool DrawIcon(IntPtr hdc, int x, int y, IntPtr hIcon);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (on) { on = false; worker.Join(); }
        base.OnFormClosing(e);
    }
}
