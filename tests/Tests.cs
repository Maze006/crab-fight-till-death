// Run with test.cmd. Each test builds a small scene by hand and lets the real rules play it out.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using CrabFight;

static class Tests
{
    static int failed;

    static void Check(string name, Func<string> test)
    {
        string trouble;
        try { trouble = test(); }
        catch (Exception e) { trouble = e.ToString(); }
        Console.WriteLine((trouble == null ? "pass  " : "FAIL  ") + name + (trouble == null ? "" : "\n      " + trouble));
        if (trouble != null) failed++;
    }

    static string Near(double got, double want) { return Math.Abs(got - want) < 1e-6 ? null : "got " + got + ", wanted " + want; }

    // Both standing on the floor, the second (dx, dy) from the first, with nothing else due to fall.
    static Fight Scene(double dx, double dy = 0)
    {
        var f = new Fight(true);
        f.Reset(5, 320, 200);
        f.NextDrop = 1000000;
        for (int i = 0; i < 2; i++)
        {
            Crab c = f.Crabs[i];
            c.X = 120 + i * dx;
            c.Y = 80 + i * dy;
            c.Z = 0;
            c.Mana = 100;
            c.Begin(Act.Free);
        }
        return f;
    }

    static void Run(Fight f, int ticks, Do a, Do b)
    {
        for (int t = 0; t < ticks; t++) f.Step(0, 0, a, 0, 0, b, t == 0);
    }

    static double Lost(Fight f, int i) { return Fight.HpMax - f.Crabs[i].Hp; }

    static double LossTo(Gear gear, bool isGuarding, bool isBehind)
    {
        Fight f = Scene(60);
        Crab foe = f.Crabs[1];
        foe.Gear = gear;
        foe.Uses = 5;
        foe.Ax = -1;
        if (isGuarding) foe.Begin(Act.Guard);
        f.Hurt(1, 1, isBehind ? -1 : 1, 0, false, Move.Slash);
        return Lost(f, 1);
    }

    static int Main()
    {
        Check("a raised shield stops 99%", () => Near(LossTo(Gear.Shield, true, false), 0.01));
        foreach (Gear g in new[] { Gear.Spear, Gear.Gun, Gear.Hammer, Gear.Bow, Gear.Bomb })
        {
            Gear gear = g;
            Check("a raised " + gear + " stops 60%", () => Near(LossTo(gear, true, false), 0.4));
        }
        Check("a lowered shield stops nothing", () => Near(LossTo(Gear.Shield, false, false), 1));
        Check("a guard does not cover the back", () => Near(LossTo(Gear.Shield, true, true), 1));
        Check("no attack comes out of a raised guard", () =>
        {
            foreach (Do what in new[] { Do.Light, Do.Heavy, Do.Fire, Do.Meteor, Do.Dash, Do.Heal })
            {
                Fight f = Scene(60);
                f.Crabs[0].Hp = 5;
                Run(f, 5, Do.Guard, Do.Nothing);
                if (f.Crabs[0].Act != Act.Guard) return "the guard never went up";
                for (int t = 0; t < 12 && f.Crabs[0].Act == Act.Guard; t++) f.Step(0, 0, what, 0, 0, Do.Nothing, true);
                if (f.Crabs[0].Act != Act.Free) return what + " went straight from guard to " + f.Crabs[0].Act;
            }
            return null;
        });

        Check("the whole screen can be walked, corner to corner", () =>
        {
            foreach (int cx in new[] { 0, 1 })
                foreach (int cy in new[] { 0, 1 })
                {
                    Fight f = Scene(60);
                    Crab me = f.Crabs[0], foe = f.Crabs[1];
                    foe.X = cx == 0 ? 8 : f.W - 8;
                    foe.Y = cy == 0 ? 3 : f.H - 16;
                    for (int t = 0; t < 200; t++) { foe.Begin(Act.Land); foe.T = -5; f.Step(1, 0, Do.Nothing, 0, 0, Do.Nothing, true); }
                    if (Fight.Far(me.X - foe.X, me.Y - foe.Y) > 22) return "stuck at " + me.X.ToString("0") + "," + me.Y.ToString("0");
                }
            return null;
        });
        Check("up and down is walked just as fast as left and right", () =>
        {
            Fight a = Scene(100), b = Scene(0, 90);
            for (int t = 0; t < 20; t++) { a.Step(1, 0, Do.Nothing, 0, 0, Do.Nothing, true); b.Step(1, 0, Do.Nothing, 0, 0, Do.Nothing, true); }
            return Near(a.Crabs[0].X - 120, b.Crabs[0].Y - 80);
        });
        Check("blows land above, below and aslant", () =>
        {
            foreach (var way in new[] { new[] { 16, 0 }, new[] { 0, 16 }, new[] { 0, -16 }, new[] { -12, 11 } })
            {
                Fight f = Scene(way[0], way[1]);
                Run(f, 12, Do.Light, Do.Nothing);
                if (Lost(f, 1) <= 0) return "missed at " + way[0] + "," + way[1];
            }
            return null;
        });

        Check("both drop in together, whole and unarmed", () =>
        {
            var f = new Fight(true);
            f.Reset(9, 320, 180);
            f.Crabs[0].Hp = 1;
            f.Crabs[0].Gear = Gear.Gun;
            f.Reset(10, 320, 180);
            for (int t = 0; t < 200 && f.Crabs[0].Act == Act.Enter; t++)
            {
                if (f.Crabs[0].Z != f.Crabs[1].Z) return "one is ahead of the other";
                f.Step(0, 0, Do.Light, 0, 0, Do.Light, true);
            }
            Crab a = f.Crabs[0], b = f.Crabs[1];
            return a.Hp == Fight.HpMax && b.Hp == Fight.HpMax && a.Gear == Gear.Spear && b.Act == Act.Land ? null : "not a fresh start";
        });
        Check("the first crab to a weapon keeps it", () =>
        {
            for (int kind = 1; kind <= 5; kind++)
            {
                Fight f = Scene(100);
                f.Item = (Gear)kind;
                f.ItemX = 150;
                f.ItemY = 80;
                f.ItemZ = 0;
                for (int t = 0; t < 60 && f.Item != Gear.Spear; t++) f.Step(1, 0, Do.Nothing, 1, 0, Do.Nothing, true);
                if (f.Crabs[0].Gear != (Gear)kind || f.Crabs[1].Gear != Gear.Spear) return (Gear)kind + " went to the wrong crab";
            }
            return null;
        });
        Check("gun, bow, bomb and hammer all hurt, any way they are aimed", () =>
        {
            foreach (Gear gear in new[] { Gear.Gun, Gear.Bow, Gear.Bomb, Gear.Hammer })
                foreach (var way in new[] { new[] { 1.0, 0 }, new[] { 0, 1.0 }, new[] { -0.7, -0.7 } })
                {
                    double far = gear == Gear.Hammer ? 20 : 60;
                    Fight f = Scene(way[0] * far, way[1] * far);
                    f.Crabs[0].Gear = gear;
                    f.Crabs[0].Uses = 3;
                    Run(f, 60, Do.Heavy, Do.Nothing);
                    if (Lost(f, 1) <= 0) return gear + " did nothing";
                }
            return null;
        });

        Check("every spell costs its magic", () =>
        {
            foreach (var spell in new Dictionary<Do, double> { { Do.Fire, Fight.CostFire }, { Do.Ice, Fight.CostIce }, { Do.Bolt, Fight.CostBolt },
                { Do.Blink, Fight.CostBlink }, { Do.Wall, Fight.CostWall }, { Do.Meteor, Fight.CostMeteor }, { Do.Gust, Fight.CostGust }, { Do.Heal, Fight.CostHeal } })
            {
                Fight f = Scene(60);
                f.Crabs[0].Hp = 5;
                f.Crabs[0].Mana = spell.Value + 0.5;
                f.Step(0, 0, spell.Key, 0, 0, Do.Nothing, true);
                if (f.Crabs[0].Mana > 1.5) return spell.Key + " was free";
                f = Scene(60);
                f.Crabs[0].Hp = 5;
                f.Crabs[0].Mana = spell.Value - 5;
                f.Step(0, 0, spell.Key, 0, 0, Do.Nothing, true);
                if (f.Crabs[0].Act != Act.Free || Math.Abs(f.Crabs[0].X - 120) > 1) return spell.Key + " worked without enough";
            }
            return null;
        });
        Check("fire, ice, lightning and meteor strike; only ice freezes", () =>
        {
            foreach (Do what in new[] { Do.Fire, Do.Ice, Do.Bolt, Do.Meteor })
            {
                Fight f = Scene(40, 30);
                bool wasFrozen = false;
                for (int t = 0; t < 55; t++)
                {
                    f.Step(0, 0, what, 0, 0, Do.Nothing, t == 0);
                    wasFrozen |= f.Crabs[1].Act == Act.Frozen;
                }
                if (Lost(f, 1) <= 0) return what + " did nothing";
                if (wasFrozen != (what == Do.Ice)) return what + (wasFrozen ? " froze" : " did not freeze");
            }
            return null;
        });
        Check("a crab cannot be frozen over and over", () =>
        {
            Fight f = Scene(40);
            int times = 0;
            for (int t = 0; t < 160; t++)
            {
                f.Crabs[0].Mana = 100;
                bool was = f.Crabs[1].Act == Act.Frozen;
                f.Step(0, 0, t % 40 < 20 ? Do.Ice : Do.Light, 0, 0, Do.Nothing, t % 3 == 0);
                if (!was && f.Crabs[1].Act == Act.Frozen) times++;
            }
            return times == 1 ? null : "frozen " + times + " times in five seconds";
        });
        Check("an ice wall stops shots and crabs, and breaks", () =>
        {
            Fight f = Scene(70);
            Run(f, 14, Do.Wall, Do.Nothing);
            if (f.WallBetween(120, 80, 190, 80) < 0) return "no wall went up";
            f.Crabs[1].Gear = Gear.Gun;
            f.Crabs[1].Uses = 9;
            for (int t = 0; t < 30; t++) f.Step(0, 0, Do.Nothing, 0, 0, Do.Heavy, t == 0);
            if (Lost(f, 0) > 0) return "a shot went through";
            for (int t = 0; t < 25; t++) f.Step(0, 0, Do.Nothing, 1, 0, Do.Nothing, true);
            if (f.WallBetween(120, 80, 190, 80) >= 0 && f.Crabs[1].X < 144) return "a crab walked through";
            for (int t = 0; t < Fight.WallLife + 5; t++) f.Step(0, 0, Do.Nothing, 0, 0, Do.Nothing, false);
            return f.Walls.All(w => w.Hp <= 0) ? null : "it never melted";
        });
        Check("a gust blows a shot back at whoever sent it", () =>
        {
            Fight f = Scene(80);
            f.Spawn(Kind.Bullet, 165, 80, 5, -5, 0, 0, 1, 1);
            Run(f, 40, Do.Gust, Do.Nothing);
            return Lost(f, 0) == 0 && Lost(f, 1) > 0 ? null : "lost " + Lost(f, 0) + " and " + Lost(f, 1);
        });
        Check("a heal takes five seconds, and gives back its due", () =>
        {
            Fight f = Scene(150);
            f.Crabs[0].Hp = 5;
            int ticks = 0;
            f.Step(0, 0, Do.Heal, 0, 0, Do.Nothing, true);
            while (f.Crabs[0].Act == Act.Heal && ticks < 999) { f.Step(1, 0, Do.Light, 0, 0, Do.Nothing, true); ticks++; }
            if (ticks != 150) return "took " + ticks / 30.0 + " seconds";
            return Near(f.Crabs[0].Hp, 5 + Fight.HealAll);
        });
        Check("a hit ends a heal", () =>
        {
            Fight f = Scene(60);
            f.Crabs[0].Hp = 5;
            Run(f, 50, Do.Heal, Do.Nothing);
            f.Hurt(0, 1, -1, 0, false, Move.Slash);
            double then = f.Crabs[0].Hp;
            Run(f, 60, Do.Nothing, Do.Nothing);
            return f.Crabs[0].Hp <= then && then < 9 ? null : "it went on healing";
        });
        Check("a blink lands behind the other", () =>
        {
            Fight f = Scene(50, 50);
            f.Step(1, 0, Do.Blink, 0, 0, Do.Nothing, true);
            Crab a = f.Crabs[0], b = f.Crabs[1];
            return a.X > b.X && a.Y > b.Y && a.Face == -1 ? null : "at " + a.X + "," + a.Y;
        });
        Check("the same move again is weaker", () =>
        {
            var c = new Crab();
            c.Reset(0, 0, 0, 1);
            c.Attack(Act.Thrust, Move.Thrust);
            double first = c.Force;
            c.Attack(Act.Thrust, Move.Thrust);
            return first == 1 && c.Force < 0.7 ? null : first + " then " + c.Force;
        });
        Check("a hard landing hurts only who stands close", () =>
        {
            foreach (double gap in new[] { 15.0, 60.0 })
            {
                Fight f = Scene(0, gap);
                f.Crabs[0].Z = 30;
                f.Crabs[0].Vz = -3;
                Run(f, 20, Do.Nothing, Do.Nothing);
                if (Lost(f, 1) > 0 != gap < 20) return "wrong at " + gap;
            }
            return null;
        });

        Check("no round goes on for ever, nor leaves the screen", () =>
        {
            var mind = new Mind();
            for (int seed = 1; seed <= 150; seed++)
            {
                Fight f = mind.Bout(null, null, seed, 4200, 0.25, null);
                if (f.Winner < 0) return "round " + seed + " had no end";
                if (f.Crabs.Any(c => c.X < 7 || c.X > f.W - 7 || c.Y < 2 || c.Y > f.H - 15 || double.IsNaN(c.X + c.Y + c.Z))) return "round " + seed + " lost a crab";
            }
            return null;
        });
        Check("the show plays round after round, and heavy blows leave marks", () =>
        {
            var school = new School(null, 4);
            var show = new Show(320, 180, i => school.Stars[i], 6);
            var kinds = new HashSet<MarkKind>();
            for (int k = 0; k < 60 * 100 * 6 && show.Round < 7; k++) // no round lasts 100 seconds
            {
                show.Advance(1 / 60.0);
                foreach (Mark m in show.Marks) kinds.Add(m.Kind);
            }
            if (show.Round != 7 || show.Wins.Sum() != 6) return "round " + show.Round + ", wins " + show.Wins.Sum();
            foreach (MarkKind kind in new[] { MarkKind.Crack, MarkKind.Crater, MarkKind.Scorch, MarkKind.Dent, MarkKind.Frost })
                if (!kinds.Contains(kind)) return "never left a " + kind;
            return null;
        });

        Check("practice makes better, from nothing", () =>
        {
            var school = new School(null, 2);
            double before = School.WinRate(school.Brains[0], null, 300, 50, 6);
            for (int k = 0; k < 14; k++) school.Lesson(0, 40, 12, 6, 0.02);
            double after = School.WinRate(school.Brains[0], null, 300, 50, 6), self = School.WinRate(school.Brains[0], school.First[0], 300, 60, 6);
            Console.WriteLine("      against the script {0:0%} -> {1:0%}; against its first self {2:0%}", before, after, self);
            return after > before && self > 0.6 ? null : "it did not improve";
        });
        Check("only a brain that proves better goes on screen", () =>
        {
            var school = new School(null, 3);
            float[] star = school.Stars[0];
            for (int k = 0; k < Brain.Size; k++) school.Brains[0][k] = 0; // a pupil that has forgotten everything
            for (int k = 0; k < 4; k++) if (school.Trial(0, 200, 6) && School.WinRate(school.Stars[0], star, 600, 77, 6) < 0.5) return "a worse brain was let through";
            return null;
        });
        Check("the trainer's answer is held within bounds", () =>
        {
            Lessons plan = Trainer.Read("{\"note\":\"Use <b>bombs</b>, then run away! And never ever stop\",\"haste\":99,\"weights\":{\"slash\":-4,\"meteor\":7,\"bomb\":0,\"ice\":2.5}}");
            if (plan.Haste != 2 || plan.Worth[(int)Move.Slash] != 0 || plan.Worth[(int)Move.Meteor] != 3 || plan.Worth[(int)Move.Ice] != 2.5) return "a number got through";
            if (plan.Worth[(int)Move.Bomb] != 1 || plan.Worth[(int)Move.Gun] != 1) return "it put bombs or guns aside";
            return plan.Note.Length <= 44 && plan.Note.All(k => k == ' ' || char.IsLetterOrDigit(k)) ? null : plan.Note;
        });
        Check("with no trainer chosen, none is asked", () =>
        {
            var trainer = new Trainer("");
            return trainer.Plan(0, new Report()) == null && trainer.Trouble.StartsWith("none") ? null : trainer.Trouble;
        });
        Check("a crab does more of what its trainer asks for", () =>
        {
            var used = new double[2];
            for (int n = 0; n < 2; n++)
            {
                var school = new School(null, 2);
                var plan = new Lessons();
                plan.Worth[(int)Move.Gust] = n == 0 ? 0 : 30;
                for (int k = 0; k < 12; k++) school.Lesson(0, 40, 12, 6, 0.02, plan);
                school.Stars[0] = school.Brains[0];
                used[n] = Report.Of(school, 0, 200, 6).Used[(int)Move.Gust];
            }
            Console.WriteLine("      gusts in {0:0%} of rounds when ignored, {1:0%} when asked for", used[0], used[1]);
            return used[1] > used[0] + 0.1 ? null : "it paid no heed";
        });
        Check("a crab far behind studies the winner", () =>
        {
            var school = new School(null, 6);
            for (int k = 0; k < 14; k++) school.Lesson(1, 40, 12, 6, 0.02);
            school.Stars[1] = school.Brains[1];
            double before = School.WinRate(school.Stars[0], school.Stars[1], 400, 9, 6);
            school.Follow(0);
            double after = School.WinRate(school.Stars[0], school.Stars[1], 400, 9, 6);
            return before < 0.4 && after > 0.42 && after < 0.58 && school.Stars[0] != school.Stars[1] ? null : before + " then " + after;
        });
        Check("what was learned is kept", () =>
        {
            string path = Path.Combine(Path.GetTempPath(), "crab-test-" + Guid.NewGuid().ToString("N") + ".dat");
            try
            {
                var school = new School(path, 8);
                school.Lesson(0, 4, 2, 1, 0.02);
                school.Levels[1] = 7;
                school.Save();
                school.Save();
                var again = new School(path, 99);
                return again.Taught == 1 && again.Levels[1] == 7 && again.Brains[0].SequenceEqual(school.Brains[0])
                    && again.Stars[0].SequenceEqual(school.Stars[0]) ? null : "not the same";
            }
            finally { File.Delete(path); }
        });

        Console.WriteLine(failed == 0 ? "all passed" : failed + " failed");
        return failed;
    }
}
