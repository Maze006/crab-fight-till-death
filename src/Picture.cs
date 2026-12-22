// The fight and its picture, the same for every kind of computer: given room
// for the pixels, it paints them, and says which part of them changed.
using System;
using System.Runtime.InteropServices;

namespace CrabFight
{
    public sealed class Picture : IDisposable
    {
        public readonly Show Show;
        public readonly int Wide, Tall;
        // The part changed by the last Paint, in pixels; empty where Left >= Right.
        public int Left, Top, Right, Bottom;
        readonly Canvas canvas, ground; // ground: the marks the fight leaves, kept under everything
        readonly Painter painter;
        readonly Coach coach;
        readonly float[][] guestBrains = new float[2][];
        readonly int[] guestLevels = new int[2];
        readonly string[] guestTags = { "", "" };
        IntPtr floor;
        int marksShown;
        double lastMarks;

        // Carries the score on from the picture it replaces, or else from the settings.
        public Picture(IntPtr bits, int wide, int tall, Settings settings, Coach coach, Picture old)
        {
            Wide = wide;
            Tall = tall;
            this.coach = coach;
            if (old != null)
            {
                for (int i = 0; i < 2; i++)
                {
                    guestBrains[i] = old.guestBrains[i];
                    guestLevels[i] = old.guestLevels[i];
                    guestTags[i] = old.guestTags[i];
                }
            }
            floor = Marshal.AllocHGlobal(new IntPtr(wide * 4L * tall));
            ground = new Canvas(floor, IntPtr.Zero, wide, tall, settings.Scale);
            canvas = new Canvas(bits, floor, wide, tall, settings.Scale);
            Show = new Show(wide / settings.Scale, tall / settings.Scale, i => guestBrains[i] ?? coach.School.Stars[i], Environment.TickCount);
            Show.Wins[0] = old != null ? old.Show.Wins[0] : settings.WinsA;
            Show.Wins[1] = old != null ? old.Show.Wins[1] : settings.WinsB;
            painter = new Painter(canvas, Show);
        }

        public bool IsExhibition { get { return guestBrains[0] != null || guestBrains[1] != null; } }

        // Sets either or both corners to a saved snapshot brain (null = live brain), and starts a fresh round.
        public void SetMatchup(float[] brainA, int levelA, string tagA, float[] brainB, int levelB, string tagB)
        {
            guestBrains[0] = brainA; guestLevels[0] = levelA; guestTags[0] = tagA ?? "";
            guestBrains[1] = brainB; guestLevels[1] = levelB; guestTags[1] = tagB ?? "";
            Show.NewRound(Show.Fight.W, Show.Fight.H);
        }

        int LevelOf(int i) { return guestBrains[i] != null ? guestLevels[i] : coach.School.Levels[i]; }
        string NoteOf(int i) { return guestBrains[i] != null ? "" : coach.Notes[i]; }

        public void Dispose()
        {
            if (floor != IntPtr.Zero) Marshal.FreeHGlobal(floor);
            floor = IntPtr.Zero;
        }

        public void Paint()
        {
            ShowMarks();
            Take(true);
        }

        // Leaves nothing to be seen, until the next Paint.
        public void Wipe()
        {
            ground.Clear();
            lastMarks = double.MaxValue;
            canvas.Touch(0, 0, Wide, Tall);
            Take(false);
        }

        void Take(bool isDrawn)
        {
            int left = canvas.Left, top = canvas.Top, right = canvas.Right, bottom = canvas.Bottom;
            canvas.Clear();
            if (isDrawn)
            {
                painter.Draw();
                painter.DrawCard(LevelOf(0), LevelOf(1), NoteOf(0), NoteOf(1), guestTags[0], guestTags[1]);
            }
            Left = Math.Min(left, canvas.Left);
            Top = Math.Min(top, canvas.Top);
            Right = Math.Max(right, canvas.Right);
            Bottom = Math.Max(bottom, canvas.Bottom);
        }

        // Repaints the floor when a mark is made, and now and then as marks fade.
        void ShowMarks()
        {
            bool isNew = Show.MarksChanged != marksShown;
            double since = Show.Clock - lastMarks;
            if (since >= 0 && (since < 0.08 || (!isNew && (since < 0.5 || Show.Marks.Count == 0)))) return;
            lastMarks = Show.Clock;
            marksShown = Show.MarksChanged;
            int left = ground.Left, top = ground.Top, right = ground.Right, bottom = ground.Bottom;
            ground.Clear();
            Painter.DrawMarks(ground, Show);
            canvas.Touch(Math.Min(left, ground.Left), Math.Min(top, ground.Top), Math.Max(right, ground.Right), Math.Max(bottom, ground.Bottom));
        }

        // ---- what the menu says -------------------------------------------------

        public string Score()
        {
            string a = (guestTags[0] != "" ? guestTags[0] + " " : "") + "Orange LV" + LevelOf(0);
            string b = (guestTags[1] != "" ? guestTags[1] + " " : "") + "Blue LV" + LevelOf(1);
            return string.Format("{0}, {1} wins   |   {2}, {3} wins", a, Show.Wins[0], b, Show.Wins[1]);
        }

        public string PracticeNews(bool isOnBattery)
        {
            string now = coach.Trouble != null ? "Practice stopped: " + coach.Trouble : !coach.IsOn ? "Practice is off"
                : isOnBattery ? "Practice waits for the charger" : coach.IsHeld ? "Practice is resting" : "Practising in the background";
            return now + "   (" + coach.School.Taught.ToString("N0") + " lessons)";
        }

        public string TrainerNews()
        {
            Trainer t = coach.Trainer;
            return "Trainer: " + (t.Trouble ?? Trainer.ShortName(t.InUse) + ", on this computer");
        }
    }
}
