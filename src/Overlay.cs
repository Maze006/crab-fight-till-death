// The see-through window over the whole screen, its stop button and its tray
// icon. Of other windows it asks only whether the front one fills the screen.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CrabFight
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct Pt { public int X, Y; public Pt(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Blend { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BitmapInfo
        {
            public int Size, Width, Height;
            public short Planes, Bits;
            public int Compression, SizeImage, XPels, YPels, Used, Important, Color;
        }
        [StructLayout(LayoutKind.Sequential)]
        public struct UpdateInfo
        {
            public int Size;
            public IntPtr ScreenDc, At, Extent, SourceDc, SourceAt;
            public int Key;
            public IntPtr Blend;
            public int Flags;
            public IntPtr Dirty;
        }

        [DllImport("user32")] public static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32")] public static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr thing);
        [DllImport("gdi32")] public static extern bool DeleteObject(IntPtr thing);
        [DllImport("gdi32", SetLastError = true)] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, int usage, out IntPtr bits, IntPtr section, int offset);
        [DllImport("user32", SetLastError = true)] public static extern bool UpdateLayeredWindowIndirect(IntPtr window, ref UpdateInfo info);
        [DllImport("user32")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32")] public static extern bool IsZoomed(IntPtr window);
        [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr window, StringBuilder name, int size);
        [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr window, int which, out Rect value, int size);
        [DllImport("winmm")] public static extern int timeBeginPeriod(int ms);
        [DllImport("winmm")] public static extern int timeEndPeriod(int ms);
    }

    // The red button at the top right: there whenever the app is, and the one
    // part of it that takes a click.
    public sealed class StopButton : Form
    {
        bool isHot;

        public StopButton(Action stop)
        {
            Text = "Stop Crab Fight";
            AccessibleName = Text;
            AccessibleRole = AccessibleRole.PushButton;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            Click += delegate { stop(); };
            MouseEnter += delegate { isHot = true; Invalidate(); };
            MouseLeave += delegate { isHot = false; Invalidate(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80 | 0x8000000 | 0x8; // tool window, takes no focus, on top
                return p;
            }
        }

        // Just under the corner, so that it never covers a window's own close button.
        public void Place(Rectangle screen)
        {
            double part;
            using (Graphics g = CreateGraphics()) part = g.DpiX / 96;
            int wide = (int)(92 * part), tall = (int)(34 * part);
            var at = new Rectangle(screen.Right - wide - (int)(14 * part), screen.Top + (int)(48 * part), wide, tall);
            if (Bounds != at) Bounds = at;
            Native.SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(isHot ? Color.FromArgb(240, 60, 50) : Color.FromArgb(208, 32, 32));
            using (var edge = new Pen(Color.White, 2)) g.DrawRectangle(edge, 1, 1, Width - 2, Height - 2);
            int side = Height / 3, left = Height / 3;
            g.FillRectangle(Brushes.White, left, (Height - side) / 2, side, side);
            using (var font = new Font("Segoe UI", 11, FontStyle.Bold))
                TextRenderer.DrawText(g, "STOP", font, new Rectangle(left + side, 0, Width - left - side, Height), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    public sealed class Overlay : Form
    {
        const int Layered = 0x80000, ClickThrough = 0x20, ToolWindow = 0x80, NoActivate = 0x8000000;
        const uint Stay = 0x1 | 0x2 | 0x10; // keep size, keep place, take no focus

        readonly Settings settings;
        readonly Coach coach;
        readonly StopButton stop;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Stopwatch watch = Stopwatch.StartNew();
        readonly ToolStripMenuItem news = new ToolStripMenuItem { Enabled = false }, coachNews = new ToolStripMenuItem { Enabled = false },
            trainerNews = new ToolStripMenuItem { Enabled = false };
        readonly ToolStripMenuItem pause = new ToolStripMenuItem("Pause");
        Rectangle area;
        IntPtr dc, bitmap, bits;
        Picture picture;
        double lastFrame, lastLook = -1;
        bool isPaused, isCovered;
        string matchupKey = "current";
        public int Frames;
        public double DrawSeconds;

        public Overlay(Settings settings, Coach coach)
        {
            this.settings = settings;
            this.coach = coach;
            Text = "Crab Fight";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            area = Screen.PrimaryScreen.Bounds;
            Bounds = area;
            coach.IsOn = settings.IsLearning;
            stop = new StopButton(Close);
            BuildTray();
            timer.Interval = 10;
            timer.Tick += delegate { Frame(); };
        }

        public Show Stage { get { return picture.Show; } }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= Layered | ClickThrough | ToolWindow | NoActivate;
                return p;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.timeBeginPeriod(1);
            Build();
            stop.Show();
            Place();
            timer.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            timer.Stop();
            stop.Close();
            Hide(); // gone at once, even if practice needs a moment to finish
            Native.timeEndPeriod(1);
            tray.Visible = false;
            tray.Dispose();
            Keep();
            coach.Stop();
            FreePicture();
            base.OnFormClosed(e);
        }

        void Keep()
        {
            if (picture != null && !picture.IsExhibition)
            {
                settings.WinsA = picture.Show.Wins[0];
                settings.WinsB = picture.Show.Wins[1];
            }
            settings.Save();
        }

        void FreePicture()
        {
            if (dc != IntPtr.Zero) Native.DeleteDC(dc);
            if (bitmap != IntPtr.Zero) Native.DeleteObject(bitmap);
            if (picture != null) picture.Dispose();
            dc = bitmap = IntPtr.Zero;
        }

        // The picture and the fight, made to the screen's size.
        void Build()
        {
            FreePicture();
            var info = new Native.BitmapInfo { Size = 40, Width = area.Width, Height = -area.Height, Planes = 1, Bits = 32 };
            dc = Native.CreateCompatibleDC(IntPtr.Zero);
            bitmap = Native.CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero) throw new InvalidOperationException("Windows would not make a picture the size of the screen.");
            Native.SelectObject(dc, bitmap);
            picture = new Picture(bits, area.Width, area.Height, settings, coach, picture);
            Present(true);
        }

        void Place()
        {
            Native.SetWindowPos(Handle, new IntPtr(settings.IsOnTop ? -1 : 1), 0, 0, 0, 0, Stay);
            stop.Place(area); // last, so that it is above everything, the crabs too
        }

        void Frame()
        {
            double now = watch.Elapsed.TotalSeconds;
            if (now - lastLook > 0.25) { lastLook = now; LookAround(); }
            double passed = now - lastFrame;
            if (passed < 0.0145) return; // some 60 pictures a second is plenty
            lastFrame = now;
            if (isPaused || isCovered) return;
            picture.Show.Advance(passed);
            Present(false);
            Frames++;
            DrawSeconds += watch.Elapsed.TotalSeconds - now;
        }

        // Paints, and hands Windows only the part that changed.
        unsafe void Present(bool isWhole)
        {
            if (isCovered) picture.Wipe(); else picture.Paint();
            var dirty = new Native.Rect { Left = picture.Left, Top = picture.Top, Right = picture.Right, Bottom = picture.Bottom };
            if (isWhole) dirty = new Native.Rect { Right = area.Width, Bottom = area.Height };
            if (dirty.Left >= dirty.Right || dirty.Top >= dirty.Bottom) return;
            var at = new Native.Pt(area.Left, area.Top);
            var extent = new Native.Pt(area.Width, area.Height);
            var from = new Native.Pt(0, 0);
            var blend = new Native.Blend { Alpha = 255, Format = 1 };
            var info = new Native.UpdateInfo
            {
                Size = Marshal.SizeOf(typeof(Native.UpdateInfo)), At = (IntPtr)(&at), Extent = (IntPtr)(&extent), SourceDc = dc,
                SourceAt = (IntPtr)(&from), Blend = (IntPtr)(&blend), Flags = 2, Dirty = (IntPtr)(&dirty)
            };
            Native.UpdateLayeredWindowIndirect(Handle, ref info);
        }

        static string ClassOf(IntPtr window)
        {
            var name = new StringBuilder(64);
            Native.GetClassName(window, name, name.Capacity);
            return name.ToString();
        }

        static bool IsShell(string name)
        {
            return name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd";
        }

        // Four times a second: where windows are, and whether to keep out of the way.
        void LookAround()
        {
            if (Screen.PrimaryScreen.Bounds != area)
            {
                area = Screen.PrimaryScreen.Bounds;
                Bounds = area;
                Build();
            }
            Place();
            bool wasCovered = isCovered;
            isCovered = settings.IsOnTop && IsFullScreen(Native.GetForegroundWindow());
            if (isCovered && !wasCovered) Present(true);
            bool isOnBattery = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
            coach.IsHeld = isPaused || isCovered || isOnBattery;
            news.Text = picture.Score();
            coachNews.Text = picture.PracticeNews(isOnBattery);
            trainerNews.Text = picture.TrainerNews();
            pause.Checked = isPaused;
        }

        // A game or a video over everything, as opposed to a window made large.
        bool IsFullScreen(IntPtr window)
        {
            Native.Rect r;
            if (window == IntPtr.Zero || window == Handle || Native.IsZoomed(window) || IsShell(ClassOf(window))) return false;
            if (Native.DwmGetWindowAttribute(window, 9, out r, 16) != 0) return false;
            return r.Left <= area.Left && r.Top <= area.Top && r.Right >= area.Right && r.Bottom >= area.Bottom;
        }

        // Asks Ollama what it has, without keeping the menu waiting for the answer.
        void FindTrainers(ToolStripMenuItem list)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                var found = new string[0];
                string trouble = "No local models found";
                try { found = Trainer.Installed().ToArray(); }
                catch (Exception) { trouble = "Ollama is not answering: open it, then look again"; }
                try { BeginInvoke((Action)delegate { ListTrainers(list, found, trouble); }); }
                catch (InvalidOperationException) { } // the app closed meanwhile
            });
        }

        void ListTrainers(ToolStripMenuItem list, string[] models, string otherwise)
        {
            list.DropDownItems.Clear();
            foreach (string model in models) AddTrainer(list, Trainer.ShortName(model), model);
            if (models.Length == 0) list.DropDownItems.Add(new ToolStripMenuItem(otherwise) { Enabled = false });
            list.DropDownItems.Add(new ToolStripSeparator());
            AddTrainer(list, "None (practise alone)", "");
        }

        void AddTrainer(ToolStripMenuItem list, string label, string model)
        {
            var item = new ToolStripMenuItem(label) { Checked = coach.Trainer.Model == model, ToolTipText = model };
            item.Click += delegate
            {
                settings.Model = model;
                coach.ChangeTrainer(model);
                Keep();
            };
            list.DropDownItems.Add(item);
        }

        void BuildTray()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add(news);
            menu.Items.Add(coachNews);
            menu.Items.Add(trainerNews);
            menu.Items.Add(new ToolStripSeparator());
            pause.Click += delegate { isPaused = !isPaused; LookAround(); };
            menu.Items.Add(pause);
            menu.Items.Add("New round", null, delegate { picture.Show.NewRound(picture.Show.Fight.W, picture.Show.Fight.H); });
            var size = new ToolStripMenuItem("Size");
            foreach (var choice in new[] { Tuple.Create("Small", 4.0), Tuple.Create("Medium", 6.0), Tuple.Create("Large", 8.0) })
            {
                double scale = choice.Item2;
                var item = new ToolStripMenuItem(choice.Item1);
                item.Click += delegate { settings.Scale = scale; Build(); Keep(); };
                size.DropDownItems.Add(item);
                menu.Opening += delegate { item.Checked = settings.Scale == scale; };
            }
            menu.Items.Add(size);
            var top = new ToolStripMenuItem("In front of my windows");
            top.Click += delegate { settings.IsOnTop = !settings.IsOnTop; LookAround(); Keep(); };
            menu.Items.Add(top);
            var learn = new ToolStripMenuItem("Keep learning");
            learn.Click += delegate { coach.IsOn = settings.IsLearning = !settings.IsLearning; LookAround(); Keep(); };
            menu.Items.Add(learn);
            menu.Opening += delegate { top.Checked = settings.IsOnTop; learn.Checked = settings.IsLearning; LookAround(); };
            var trainers = new ToolStripMenuItem("Trainer model");
            ListTrainers(trainers, new string[0], "Looking for local models...");
            menu.Items.Add(trainers);
            var matchups = new ToolStripMenuItem("Matchup");
            menu.Items.Add(matchups);
            menu.Opening += delegate { FindTrainers(trainers); ListMatchups(matchups); };
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Stop", null, delegate { Close(); });
            tray.ContextMenuStrip = menu;
            tray.Text = "Crab Fight";
            tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            tray.Visible = true;
        }

        string BatchesDir() { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "batches"); }

        void UseMatchup(string key, string batchPath, string tag, bool oldOrange, bool oldBlue)
        {
            if (picture == null) return;
            // Preserve the real all-time score before entering exhibition mode.
            if (!picture.IsExhibition) Keep();
            matchupKey = key;
            if (!oldOrange && !oldBlue)
            {
                picture.Show.Wins[0] = settings.WinsA;
                picture.Show.Wins[1] = settings.WinsB;
                picture.SetMatchup(null, 0, "", null, 0, "");
                LookAround();
                return;
            }
            var snap = new School(batchPath, 1);
            picture.Show.Wins[0] = 0;
            picture.Show.Wins[1] = 0;
            picture.SetMatchup(
                oldOrange ? snap.Stars[0] : null, snap.Levels[0], oldOrange ? tag : "",
                oldBlue ? snap.Stars[1] : null, snap.Levels[1], oldBlue ? tag : "");
            LookAround();
        }

        void SaveBatchSnapshot()
        {
            string root = BatchesDir();
            Directory.CreateDirectory(root);
            int num = 1;
            while (Directory.Exists(Path.Combine(root, num + " batch"))) num++;
            string dir = Path.Combine(root, num + " batch");
            Directory.CreateDirectory(dir);
            coach.School.Save();
            string src = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fighters.dat");
            if (File.Exists(src)) File.Copy(src, Path.Combine(dir, "fighters.dat"), true);
        }

        void ListMatchups(ToolStripMenuItem list)
        {
            list.DropDownItems.Clear();
            var live = new ToolStripMenuItem("Current Orange vs Current Blue") { Checked = matchupKey == "current" };
            live.Click += delegate { UseMatchup("current", null, "", false, false); };
            list.DropDownItems.Add(live);

            string root = BatchesDir();
            if (Directory.Exists(root))
            {
                string[] dirs = Directory.GetDirectories(root);
                Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
                foreach (string dir in dirs)
                {
                    string file = Path.Combine(dir, "fighters.dat");
                    if (!File.Exists(file)) continue;
                    string name = Path.GetFileName(dir);
                    string tag = name.ToUpperInvariant();
                    list.DropDownItems.Add(new ToolStripSeparator());

                    string k1 = name + ":oldO";
                    var m1 = new ToolStripMenuItem("Old Orange (" + name + ") vs Current Blue") { Checked = matchupKey == k1 };
                    m1.Click += delegate { UseMatchup(k1, file, tag, true, false); };
                    list.DropDownItems.Add(m1);

                    string k2 = name + ":oldB";
                    var m2 = new ToolStripMenuItem("Current Orange vs Old Blue (" + name + ")") { Checked = matchupKey == k2 };
                    m2.Click += delegate { UseMatchup(k2, file, tag, false, true); };
                    list.DropDownItems.Add(m2);

                    string k3 = name + ":both";
                    var m3 = new ToolStripMenuItem("Old Orange vs Old Blue (" + name + ")") { Checked = matchupKey == k3 };
                    m3.Click += delegate { UseMatchup(k3, file, tag, true, true); };
                    list.DropDownItems.Add(m3);
                }
            }
            list.DropDownItems.Add(new ToolStripSeparator());
            var save = new ToolStripMenuItem("Save current brains as new batch");
            save.Click += delegate { SaveBatchSnapshot(); };
            list.DropDownItems.Add(save);
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool isFirst;
            using (new Mutex(true, "CrabFight.OneAtATime", out isFirst))
            {
                if (!isFirst) return; // already fighting
                Application.EnableVisualStyles();
                string home = AppDomain.CurrentDomain.BaseDirectory;
                try
                {
                    var settings = new Settings(Path.Combine(home, "settings.txt"));
                    var coach = new Coach(new School(Path.Combine(home, "fighters.dat"), Environment.TickCount), new Trainer(settings.Model));
                    Application.Run(new Overlay(settings, coach));
                }
                catch (Exception e)
                {
                    MessageBox.Show(e.Message, "Crab Fight could not go on");
                }
            }
        }
    }
}
