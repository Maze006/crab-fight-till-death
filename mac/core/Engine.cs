// The way in from the Mac app: plain C functions around the shared fight.
// All are called from the app's main thread, but crab_models, which may wait.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace CrabFight
{
    public static class Engine
    {
        static Settings settings;
        static Coach coach;
        static Picture picture;
        static IntPtr bits;
        static bool isOnBattery;
        static string trouble = "";

        // Nothing may be thrown across to Swift: it is kept, to be asked for instead.
        static int Try(Action work)
        {
            try { work(); return 1; }
            catch (Exception e) { trouble = e.Message; return 0; }
        }

        static string From(IntPtr text) { return text == IntPtr.Zero ? "" : Marshal.PtrToStringUTF8(text); }

        [UnmanagedCallersOnly(EntryPoint = "crab_open")]
        public static int Open(IntPtr home, double usualSize)
        {
            string folder = From(home);
            return Try(() =>
            {
                settings = new Settings(Path.Combine(folder, "settings.txt"), usualSize);
                var school = new School(Path.Combine(folder, "fighters.dat"), Environment.TickCount);
                coach = new Coach(school, new Trainer(settings.Model)) { IsOn = settings.IsLearning };
            });
        }

        // Makes the picture for a screen of this size, and anew after a change of size.
        [UnmanagedCallersOnly(EntryPoint = "crab_size")]
        public static int Size(int wide, int tall)
        {
            return Try(() =>
            {
                IntPtr oldBits = bits;
                Picture old = picture;
                bits = Marshal.AllocHGlobal(new IntPtr(wide * 4L * tall));
                picture = new Picture(bits, wide, tall, settings, coach, old);
                if (old != null) old.Dispose();
                if (oldBits != IntPtr.Zero) Marshal.FreeHGlobal(oldBits);
            });
        }

        // Moves the fight on and paints it: the pixels, or null if none of them changed.
        [UnmanagedCallersOnly(EntryPoint = "crab_frame")]
        public static IntPtr Frame(double seconds)
        {
            IntPtr pixels = IntPtr.Zero;
            Try(() =>
            {
                picture.Show.Advance(seconds);
                picture.Paint();
                if (picture.Left < picture.Right && picture.Top < picture.Bottom) pixels = bits;
            });
            return pixels;
        }

        [UnmanagedCallersOnly(EntryPoint = "crab_hold")]
        public static void Hold(int isHeld, int onBattery)
        {
            isOnBattery = onBattery != 0;
            coach.IsHeld = isHeld != 0 || isOnBattery;
        }

        [UnmanagedCallersOnly(EntryPoint = "crab_new_round")]
        public static void NewRound()
        {
            Try(() => picture.Show.NewRound(picture.Show.Fight.W, picture.Show.Fight.H));
        }

        [UnmanagedCallersOnly(EntryPoint = "crab_set")]
        public static void Set(IntPtr what, double number, IntPtr text)
        {
            string name = From(what), words = From(text);
            Try(() =>
            {
                if (name == "size") settings.Scale = number;
                if (name == "ontop") settings.IsOnTop = number != 0;
                if (name == "learn") coach.IsOn = settings.IsLearning = number != 0;
                if (name == "trainer")
                {
                    settings.Model = words;
                    coach.ChangeTrainer(words);
                }
                Keep();
            });
        }

        [UnmanagedCallersOnly(EntryPoint = "crab_number")]
        public static double Number(IntPtr what)
        {
            switch (From(what))
            {
                case "size": return settings.Scale;
                case "ontop": return settings.IsOnTop ? 1 : 0;
                case "learn": return settings.IsLearning ? 1 : 0;
                default: return -1;
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "crab_text")]
        public static void Text(IntPtr what, IntPtr into, int room)
        {
            string name = From(what), answer = "";
            Try(() =>
            {
                answer = name == "score" ? picture.Score() : name == "practice" ? picture.PracticeNews(isOnBattery)
                    : name == "trainer" ? picture.TrainerNews() : name == "model" ? settings.Model : trouble;
            });
            Copy(answer, into, room);
        }

        // The local models, one to a line; 0 if Ollama does not answer.
        [UnmanagedCallersOnly(EntryPoint = "crab_models")]
        public static int Models(IntPtr into, int room)
        {
            try
            {
                Copy(string.Join("\n", Trainer.Installed()), into, room);
                return 1;
            }
            catch (Exception) { return 0; }
        }

        [UnmanagedCallersOnly(EntryPoint = "crab_close")]
        public static void Close()
        {
            Try(() =>
            {
                Keep();
                coach.Stop();
            });
        }

        static void Keep()
        {
            if (picture != null)
            {
                settings.WinsA = picture.Show.Wins[0];
                settings.WinsB = picture.Show.Wins[1];
            }
            settings.Save();
        }

        static void Copy(string text, IntPtr into, int room)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            int count = Math.Min(bytes.Length, room - 1);
            Marshal.Copy(bytes, 0, into, count);
            Marshal.WriteByte(into, count, 0);
        }
    }
}
