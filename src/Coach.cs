// Practice in the background: one quiet thread, resting more than it works.
// The trainer, a local language model, says every few minutes what to practise.
using System;
using System.Diagnostics;
using System.Threading;

namespace CrabFight
{
    public sealed class Coach
    {
        const double PlanLasts = 360; // seconds before the trainer looks at a crab again
        public readonly School School;
        public readonly Trainer Trainer;
        public readonly string[] Notes = { "", "" }; // what the trainer last called out to each
        public volatile bool IsOn = true, IsHeld;
        public volatile string Trouble;
        volatile bool isOver, isNewTrainer;
        readonly Lessons[] plans = new Lessons[2];
        readonly double[] plannedAt = { -9999, -9999 };
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Thread thread;

        public Coach(School school, Trainer trainer)
        {
            School = school;
            Trainer = trainer;
            thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Lowest };
            thread.Start();
        }

        // Waits a moment for a lesson to end; a slow answer from the trainer is not waited for.
        public void Stop() { isOver = true; thread.Join(1500); }

        // A trainer just chosen looks at both crabs as soon as it can.
        public void ChangeTrainer(string model)
        {
            Trainer.Model = model;
            Trainer.Trouble = model == "" ? "none, the crabs practise alone" : "about to look at the crabs";
            isNewTrainer = true;
        }

        bool IsStopped { get { return isOver || !IsOn || IsHeld; } }

        void Rest(double seconds)
        {
            var watch = Stopwatch.StartNew();
            while (!isOver && watch.Elapsed.TotalSeconds < seconds) Thread.Sleep(100);
        }

        void Run()
        {
            try
            {
                Rest(5); // let the show begin first
                while (!isOver)
                {
                    if (IsStopped) { Rest(1); continue; }
                    if (isNewTrainer) { isNewTrainer = false; plannedAt[0] = plannedAt[1] = -9999; }
                    double share = School.WinRate(School.Stars[0], School.Stars[1], 200, School.Taught + 1, 1); // how often orange wins
                    // The one that is losing practises, so that the two stay well matched.
                    int side = share < 0.47 ? 0 : share > 0.53 ? 1 : School.Taught / 24 % 2;
                    if (share < 0.36 || share > 0.64) School.Follow(side);
                    if (clock.Elapsed.TotalSeconds - plannedAt[side] > PlanLasts && !IsStopped)
                    {
                        plannedAt[side] = clock.Elapsed.TotalSeconds;
                        Lessons plan = Trainer.Plan(side, Report.Of(School, side, 120, 1));
                        plans[side] = plan;
                        Notes[side] = plan == null ? "" : plan.Note;
                    }
                    for (int k = 0; k < 24 && !IsStopped && !isNewTrainer; k++)
                    {
                        var watch = Stopwatch.StartNew();
                        School.Lesson(side, 40, 12, 1, 0.01, plans[side]);
                        Rest(watch.Elapsed.TotalSeconds * 1.5);
                    }
                    if (IsStopped || isNewTrainer) continue;
                    Trainer.Tell(side, School.Trial(side, 300, 1));
                    School.Save();
                }
            }
            catch (Exception e)
            {
                Trouble = e.Message; // the fight goes on without practice; the tray menu says so
            }
        }
    }
}
