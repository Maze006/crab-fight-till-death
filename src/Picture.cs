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
        IntPtr floor;
        int marksShown;
        double lastMarks;

        // Carries the score on from the picture it replaces, or else from the settings.
        public Picture(IntPtr bits, int wide, int tall, Settings settings, Coach coach, Picture old)
        {
            Wide = wide;
            Tall = tall;
            this.coach = coach;
            floor = Marshal.AllocHGlobal(new IntPtr(wide * 4L * tall));
            ground = new Canvas(floor, IntPtr.Zero, wide, tall, settings.Scale);
            canvas = new Canvas(bits, floor, wide, tall, settings.Scale);
            Show = new Show(wide / settings.Scale, tall / settings.Scale, i => coach.School.Stars[i], Environment.TickCount);
            Show.Wins[0] = old != null ? old.Show.Wins[0] : settings.WinsA;
            Show.Wins[1] = old != null ? old.Show.Wins[1] : settings.WinsB;
            painter = new Painter(canvas, Show);
        }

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
                painter.DrawCard(coach.School.Levels[0], coach.School.Levels[1], coach.Notes[0], coach.Notes[1]);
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
            int[] levels = coach.School.Levels;
            return string.Format("Orange LV{0}, {1} wins   |   Blue LV{2}, {3} wins", levels[0], Show.Wins[0], levels[1], Show.Wins[1]);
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
