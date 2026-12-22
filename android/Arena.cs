// The one fight on a phone, shared by the app's own screen and by the crabs
// over other apps. Whichever view holds it moves the fight on and shows it;
// everything here runs on the main thread, but the practice in the background.
using System;
using System.IO;
using System.Linq;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Java.Nio;

namespace CrabFight.Droid
{
    public static class Arena
    {
        static Settings settings;
        static Coach coach;
        static Picture picture;
        static ByteBuffer pixels; // the picture paints straight into this, for the bitmap to copy
        static double paintedScale, density = 3;
        public static object Holder;
        public static int Wide, Tall, Shrink = 1;
        public static bool IsPaused, IsOnBattery;
        static readonly string[] SizeNames = { "Small", "Medium", "Large" };

        static int TaughtIn(Stream s)
        {
            var b = new byte[12];
            int got = 0;
            while (got < 12)
            {
                int n = s.Read(b, got, 12 - got);
                if (n <= 0) return -1;
                got += n;
            }
            int magic = BitConverter.ToInt32(b, 0);
            int taught = BitConverter.ToInt32(b, 8);
            return magic == 0x43524233 || magic == 0x43524234 || magic == 0x43524235 ? taught : -1;
        }

        public static void Open(Context context)
        {
            if (settings != null) return;
            string home = context.FilesDir.AbsolutePath;
            string brains = System.IO.Path.Combine(home, "fighters.dat");
            // The trained brains come with the app; upgrade local brains if the bundled ones have more lessons.
            int have = -1, bundled = -1;
            using (Stream s = context.Assets.Open("starter.dat")) bundled = TaughtIn(s);
            if (File.Exists(brains)) using (Stream s = File.OpenRead(brains)) have = TaughtIn(s);
            if (have < bundled)
                using (Stream from = context.Assets.Open("starter.dat"))
                using (FileStream to = File.Create(brains)) from.CopyTo(to);
            density = context.Resources.DisplayMetrics.Density;
            settings = new Settings(System.IO.Path.Combine(home, "settings.txt"), Sizes()[1]);
            settings.Model = ""; // a phone has no Ollama: the crabs practise alone
            var school = new School(brains, System.Environment.TickCount);
            coach = new Coach(school, new Trainer(settings.Model)) { IsOn = settings.IsLearning };
        }

        public static void Take(object who) { Holder = who; }
        public static void Let(object who) { if (Holder == who) Holder = null; }

        // Makes the picture for a view of this size, if it is not that already. Big art
        // pixels are painted at half size and doubled on screen, which looks the same.
        public static void Fit(object who, int wide, int tall)
        {
            if (settings == null || wide <= 0 || tall <= 0) return;
            if (Holder == null) Holder = who;
            if (Holder != who) return;
            int k = settings.Scale >= 8 ? 2 : 1;
            int w = Math.Max(1, wide / k), h = Math.Max(1, tall / k);
            if (picture != null && w == Wide && h == Tall && k == Shrink && settings.Scale == paintedScale) return;
            var drawing = new Settings("", settings.Scale / k) { WinsA = settings.WinsA, WinsB = settings.WinsB };
            ByteBuffer next = ByteBuffer.AllocateDirect(w * 4 * h);
            IntPtr bits = JNIEnv.GetDirectBufferAddress(next.Handle);
            Picture old = picture;
            picture = new Picture(bits, w, h, drawing, coach, old);
            if (old != null) old.Dispose();
            pixels = next;
            Wide = w;
            Tall = h;
            Shrink = k;
            paintedScale = settings.Scale;
        }

        // Moves the fight on and copies the picture into the bitmap; false if nothing changed.
        public static bool Frame(object who, double seconds, Bitmap into)
        {
            if (Holder != who || picture == null || IsPaused) return false;
            if (into.Width != Wide || into.Height != Tall) return false;
            picture.Show.Advance(Math.Min(seconds, 0.1));
            picture.Paint();
            if (picture.Left >= picture.Right || picture.Top >= picture.Bottom) return false;
            pixels.Rewind();
            into.CopyPixelsFromBuffer(pixels);
            return true;
        }

        // Twice a second: whether practice should rest. As on a computer, it waits for the charger.
        public static void Look(Context context)
        {
            if (coach == null) return;
            var battery = context.GetSystemService(Context.BatteryService).JavaCast<BatteryManager>();
            IsOnBattery = battery != null && !battery.IsCharging;
            coach.IsHeld = IsPaused || IsOnBattery || Holder == null;
        }

        public static void NewRound()
        {
            if (picture != null) picture.Show.NewRound(picture.Show.Fight.W, picture.Show.Fight.H);
        }

        public static string News()
        {
            return picture == null ? "" : picture.Score() + "\n" + picture.PracticeNews(IsOnBattery);
        }

        // Small, medium and large, in screen pixels to an art pixel.
        static double[] Sizes()
        {
            return new[] { 2.0, 3.0, 4.0 }.Select(m => Math.Max(2, Math.Min(16, Math.Round(density * m)))).ToArray();
        }

        static int SizeNow()
        {
            double[] sizes = Sizes();
            int best = 0;
            for (int i = 1; i < sizes.Length; i++)
                if (Math.Abs(sizes[i] - settings.Scale) < Math.Abs(sizes[best] - settings.Scale)) best = i;
            return best;
        }

        public static string SizeName() { return settings == null ? "" : SizeNames[SizeNow()]; }

        public static void NextSize()
        {
            settings.Scale = Sizes()[(SizeNow() + 1) % 3];
            Save();
        }

        public static bool IsLearning { get { return settings != null && settings.IsLearning; } }

        public static void ToggleLearning()
        {
            coach.IsOn = settings.IsLearning = !settings.IsLearning;
            Save();
        }

        public static void Save()
        {
            if (settings == null) return;
            if (picture != null)
            {
                settings.WinsA = picture.Show.Wins[0];
                settings.WinsB = picture.Show.Wins[1];
            }
            settings.Save();
        }
    }
}
