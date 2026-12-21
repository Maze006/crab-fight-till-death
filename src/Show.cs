// What turns the bare fight into a show: rounds one after another, slow motion
// and freezes, sparks and smoke, the marks left on the floor, and the finisher
// that ends every round.
using System;
using System.Collections.Generic;

namespace CrabFight
{
    public enum FxKind { Burst, Cut, Arc, Puff, Shock, Wave, Blast, Lightning, Rune, Swirl, Gust, Text }

    public sealed class Fx
    {
        public FxKind Kind;
        public double X, Y, Z, Size, Turn, T, Life; // Turn: which way it points, in radians
        public int Way = 1;
        public uint Color;
        public string Words;
    }

    public sealed class Drop
    {
        public double X, Y, Z, Vx, Vy, Vz, Life, Pull = 0.22;
        public uint Color;
        public bool IsInk;
    }

    public enum MarkKind { Ink, Crack, Crater, Scorch, Frost, Dent, Arrow }

    // Something the fight has done to the floor.
    public sealed class Mark
    {
        public MarkKind Kind;
        public double X, Y, Size, Turn, Until; // Until: the time it is gone by
        public int Seed;
        public uint Color;
    }

    public sealed class Ghost { public double X, Y, Z, T; public int Who; public bool IsFlipped; }

    public sealed class Show
    {
        public static readonly uint[] Body = { 0xffd97757, 0xff5b9bd5 };
        public static readonly string[] Names = { "ORANGE", "BLUE" };
        const uint Red = 0xffd8322a, Stone = 0xff8b8d86, Spark = 0xffffe28a, Snow = 0xffbfe6ff, Violet = 0xffb98cff, Leaf = 0xff7be38b;
        const double MarkLife = 45; // seconds a heavy blow stays on the floor

        public readonly Fight Fight = new Fight(true);
        public readonly List<Fx> Fxs = new List<Fx>();
        public readonly List<Drop> Drops = new List<Drop>();
        public readonly List<Mark> Marks = new List<Mark>();
        public readonly List<Ghost> Ghosts = new List<Ghost>();
        public readonly double[] OldX = new double[2], OldY = new double[2], OldZ = new double[2];
        public readonly int[] Wins = new int[2];
        public int Round, MarksChanged; // MarksChanged counts up whenever the floor needs repainting
        public double Shake, Clock, Title, Part; // Part: how far between two ticks the picture is
        readonly float[][] brains = new float[2][];
        readonly Mind mind = new Mind();
        readonly Random rng;
        readonly Func<int, float[]> brainOf;
        double freeze, slow, owed;
        int sceneTick, finish = -1, leapAt; // finish: ticks since the winning blow, or -1
        double fromX, fromY, dirX, dirY;
        Plan planA, planB;

        public Show(double w, double h, Func<int, float[]> brainOf, int seed)
        {
            this.brainOf = brainOf;
            rng = new Random(seed);
            NewRound(w, h);
        }

        public bool IsFinishing { get { return finish >= 0; } }

        public void NewRound(double w, double h)
        {
            Fight.Reset(rng.Next(1, 1 << 30), w, h);
            for (int i = 0; i < 2; i++) brains[i] = brainOf(i); // whatever it has learned by now
            KeepPlaces();
            Round++;
            sceneTick = 0;
            finish = -1;
            Title = 0;
        }

        void KeepPlaces()
        {
            for (int i = 0; i < 2; i++) { OldX[i] = Fight.Crabs[i].X; OldY[i] = Fight.Crabs[i].Y; OldZ[i] = Fight.Crabs[i].Z; }
        }

        // Moves the picture on by some real time.
        public void Advance(double seconds)
        {
            seconds = Math.Min(seconds, 0.1);
            Clock += seconds;
            Shake = Shake > 0.2 ? Shake * Math.Pow(0.004, seconds) : 0;
            if (Title > 0) Title += seconds * 30;
            if (freeze > 0) { freeze -= seconds; return; }
            double pace = slow > 0 ? 0.35 : 1;
            slow -= seconds;
            double ticks = seconds * 30 * pace;
            Drift(ticks);
            for (owed += ticks; owed >= 1 && freeze <= 0; owed--) Tick();
            Part = Math.Min(1, owed);
        }

        void Tick()
        {
            Fight f = Fight;
            KeepPlaces();
            f.Events.Clear();
            if (finish >= 0) Finish();
            else
            {
                bool isFresh = sceneTick++ % Fight.ThinkEvery == 0;
                if (isFresh)
                {
                    planA = mind.Decide(f, 0, brains[0], School.Heat);
                    planB = mind.Decide(f, 1, brains[1], School.Heat);
                }
                f.Step(planA.On, planA.Side, planA.What, planB.On, planB.Side, planB.What, isFresh);
                if (f.Winner >= 0)
                {
                    finish = 0;
                    leapAt = -1;
                    freeze = Math.Max(freeze, 0.2);
                    Array.Clear(f.Shots, 0, f.Shots.Length);
                }
            }
            foreach (Event e in f.Events) React(e);
            for (int i = 0; i < 2; i++) Trail(f.Crabs[i], i);
            foreach (Shot s in f.Shots)
            {
                if (s.Kind == Kind.Fireball)
                    for (int k = 0; k < 2; k++) Fly(s.X, s.Y, s.Z + Rand(3), -s.Vx * 0.1 + Rand(1), -s.Vy * 0.1 + Rand(1), Rand(0.6), 12, k == 0 ? 0xffff7a2a : 0xffffc65c, 0);
                else if (s.Kind == Kind.Icicle) Fly(s.X, s.Y, s.Z + Rand(2), Rand(0.6), Rand(0.6), 0, 12, Snow, 0.03);
                else if (s.Kind == Kind.Bomb) Fly(s.X + 2, s.Y, s.Z + 6, Rand(0.8), Rand(0.4), 0.6, 7, Spark, 0.1);
                else if (s.Kind == Kind.Meteor && s.Age > 8)
                {
                    double z = (28 - s.Age) * 8;
                    for (int k = 0; k < 3; k++) Fly(s.X + z * 0.5 + Rand(6), s.Y, z + Rand(6), Rand(1), 0, 0.6, 14, k == 0 ? 0xff8f8a84 : 0xffff8a30, 0);
                }
            }
        }

        void Trail(Crab c, int i)
        {
            bool isFast = c.Act == Act.Dash || c.Act == Act.Leap || c.Act == Act.Dive || c.Vz < -3 || Fight.Far(c.Vx, c.Vy) > 2.8;
            if (isFast) Ghosts.Add(new Ghost { X = c.X, Y = c.Y, Z = c.Z, Who = i, IsFlipped = IsFlipped(c) });
            if (c.Act >= Act.Fire && c.Act <= Act.Gust && c.T < 10)
            {
                // Magic drawn in toward the caster's claw.
                double turn = rng.NextDouble() * Math.PI * 2;
                Fly(c.X + c.Face * 8 + Math.Cos(turn) * 14, c.Y, c.Z + 6 + Math.Sin(turn) * 14, -Math.Cos(turn) * 1.3, 0, -Math.Sin(turn) * 1.3, 10, ColorOf(c.Act), 0);
            }
            if (c.Act == Act.Heal && c.T % 3 == 0) Fly(c.X + Rand(18), c.Y + Rand(6), 0, 0, 0, 0.5 + rng.NextDouble() * 0.4, 24, Leaf, 0);
        }

        static uint ColorOf(Act spell)
        {
            return spell == Act.Fire || spell == Act.Meteor ? 0xffff9d3c : spell == Act.Ice || spell == Act.Wall ? Snow
                : spell == Act.Bolt ? 0xfffff27a : 0xffd8f0e4;
        }

        public static bool IsFlipped(Crab c)
        {
            return (c.Act == Act.Ko && c.T > 5) || (c.Act == Act.Leap && c.T / 4 % 2 == 1) || (c.Act == Act.Cheer && !c.Down && c.T / 4 % 2 == 1);
        }

        // The end of every round: the loser sways, the winner leaps, and dives.
        void Finish()
        {
            Fight f = Fight;
            Crab hero = f.Crabs[f.Winner], foe = f.Crabs[1 - f.Winner];
            finish++;
            hero.T++;
            foe.T++;
            if (leapAt < 0)
            {
                if (hero.Act != Act.Cheer) hero.Begin(Act.Cheer);
                if (foe.Act != Act.Daze) foe.Begin(Act.Daze);
                hero.Vx *= 0.7; hero.Vy *= 0.7;
                foe.Vx *= 0.8; foe.Vy *= 0.8;
                f.MoveBody(f.Winner);
                f.MoveBody(1 - f.Winner);
                double dx = foe.X - hero.X, dy = foe.Y - hero.Y, far = Math.Max(1, Fight.Far(dx, dy));
                hero.Face = dx >= 0 ? 1 : -1;
                if (!(finish > 16 && hero.Down && foe.Down) && finish < 90) return;
                leapAt = finish;
                dirX = far > 3 ? dx / far : hero.Face;
                dirY = far > 3 ? dy / far : 0;
                fromX = hero.X;
                fromY = hero.Y;
                hero.Begin(Act.Leap);
                Dust(hero.X, hero.Y, 7);
                Leave(MarkKind.Crack, hero.X, hero.Y, 9, 0);
                return;
            }
            int t = finish - leapAt;
            const double top = 62;
            if (t <= 28)
            {
                double u = t / 28.0;
                hero.X = fromX + (foe.X - dirX * 8 - fromX) * u;
                hero.Y = fromY + (foe.Y - dirY * 8 - fromY) * u;
                hero.Z = top * Math.Sin(u * Math.PI / 2);
                if (t > 19) slow = 0.1;
            }
            else if (t <= 33)
            {
                if (hero.Act != Act.Dive) hero.Begin(Act.Dive);
                double u = (t - 28) / 5.0;
                hero.X = foe.X - dirX * 8 * (1 - u);
                hero.Y = foe.Y - dirY * 8 * (1 - u);
                hero.Z = top + (9 - top) * u;
            }
            else if (t == 34) Land(hero, foe);
            else
            {
                f.MoveBody(1 - f.Winner);
                if (t < 114)
                {
                    f.MoveBody(f.Winner);
                    if (hero.Down) hero.Vx = hero.Vy = 0;
                }
                else
                {
                    if (hero.Act != Act.Exit) { hero.Begin(Act.Exit); Dust(hero.X, hero.Y, 8); Shake = 2; }
                    hero.Z += 9;
                }
                if (hero.Y + hero.Z < f.H + 20 && t < 165) return;
                Dust(foe.X, foe.Y, 9);
                NewRound(f.W, f.H);
            }
        }

        void Land(Crab hero, Crab foe)
        {
            double x = foe.X, y = foe.Y, turn = Math.Atan2(dirY, dirX);
            int loser = 1 - Fight.Winner;
            Add(FxKind.Blast, x, y, 4, 36, 16);
            Add(FxKind.Cut, x, y, 12, 46, 14, dirX >= 0 ? -1.1 : -2.05);
            Add(FxKind.Shock, x, y, 0, 46, 22);
            Add(FxKind.Wave, x, y, 0, 64, 16);
            Leave(MarkKind.Crater, x, y, 24, turn);
            Leave(MarkKind.Crack, x, y, 40, turn);
            Spray(x, y, 5, dirX, dirY, 34, Red, true);
            Spray(x, y, 5, -dirX, -dirY, 16, Red, true);
            Spray(x, y, 5, 0, 0, 18, Body[loser], true);
            Dust(x, y, 14);
            foe.Begin(Act.Ko);
            foe.Vx = dirX * 2.2;
            foe.Vy = dirY * 2.2;
            foe.Vz = 3;
            foe.Z = 0.01;
            hero.Begin(Act.Cheer);
            hero.Vx = -dirX * 1.7;
            hero.Vy = -dirY * 1.7;
            hero.Vz = 3.2;
            freeze = 0.32;
            slow = 1.3;
            Shake = 7;
            Title = 1;
            Wins[Fight.Winner]++;
        }

        double Rand(double wide) { return (rng.NextDouble() - 0.5) * wide; }

        public Fx Add(FxKind kind, double x, double y, double z, double size, double life, double turn = 0, int way = 1, uint color = 0)
        {
            var fx = new Fx { Kind = kind, X = x, Y = y, Z = z, Size = size, Life = life, Turn = turn, Way = way, Color = color };
            Fxs.Add(fx);
            if (Fxs.Count > 80) Fxs.RemoveAt(0);
            return fx;
        }

        void Fly(double x, double y, double z, double vx, double vy, double vz, double life, uint color, double pull)
        {
            Drops.Add(new Drop { X = x, Y = y, Z = z, Vx = vx, Vy = vy, Vz = vz, Life = life, Color = color, Pull = pull });
        }

        void Spray(double x, double y, double z, double ax, double ay, int count, uint color, bool isInk)
        {
            for (int k = 0; k < count; k++)
            {
                double speed = 0.4 + rng.NextDouble() * 3;
                Drops.Add(new Drop
                {
                    X = x, Y = y, Z = z, Color = color, IsInk = isInk, Life = 26 + rng.NextDouble() * 20,
                    Vx = ax * speed + Rand(2.2), Vy = ay * speed + Rand(1.8), Vz = 0.5 + rng.NextDouble() * 2.6
                });
            }
        }

        void Dust(double x, double y, int count)
        {
            for (int k = 0; k < count; k++) Add(FxKind.Puff, x + Rand(18), y + Rand(8), 1, 2 + rng.NextDouble() * 2.5, 13 + rng.NextDouble() * 10);
        }

        void Say(double x, double y, double z, string words, uint color)
        {
            Add(FxKind.Text, x, y, z, 1, 26, 0, 1, color).Words = words;
        }

        void Leave(MarkKind kind, double x, double y, double size, double turn, uint color = 0, double life = MarkLife)
        {
            Marks.Add(new Mark { Kind = kind, X = x, Y = y, Size = size, Turn = turn, Until = Clock + life, Seed = rng.Next(), Color = color });
            MarksChanged++;
        }

        void Jolt(double shake, double hold)
        {
            Shake = Math.Max(Shake, shake);
            freeze = Math.Max(freeze, hold);
        }

        void React(Event e)
        {
            double turn = Math.Atan2(e.C, e.B);
            switch (e.Kind)
            {
                case Ev.Hit:
                    bool isBig = e.A >= 1.7;
                    Add(FxKind.Burst, e.X - e.B * 2, e.Y - e.C * 2, e.Z, 6 + e.A * 2.5, 9);
                    Add(FxKind.Cut, e.X, e.Y, e.Z, 10 + e.A * 5, 10, turn + (isBig ? 0 : Rand(1.6)));
                    Spray(e.X, e.Y, e.Z, e.B, e.C, 6 + (int)(e.A * 5), Red, true);
                    Spray(e.X, e.Y, e.Z, e.B, e.C, 4, Body[e.Who], true);
                    // A heavy blow gouges the floor behind whoever took it.
                    if (isBig) Leave(MarkKind.Dent, e.X + e.B * 9, e.Y + e.C * 9, 7 + e.A * 3, turn);
                    Jolt(1.2 + e.A, isBig ? 0.12 : 0.05);
                    break;
                case Ev.Block:
                    Add(FxKind.Burst, e.X, e.Y, e.Z, 6, 8);
                    Spray(e.X, e.Y, e.Z, -e.B, -e.C, 9, Spark, false);
                    Say(e.X, e.Y, e.Z + 14, e.A > 0 ? "99%" : "60%", e.A > 0 ? 0xffbfe0ff : 0xffffe28a);
                    Jolt(1.3, 0.06);
                    break;
                case Ev.Slash: Add(FxKind.Arc, e.X, e.Y, e.Z, 16, 10, turn, (int)e.A); break;
                case Ev.Slam:
                    bool isHammer = e.A > 1;
                    Add(FxKind.Shock, e.X, e.Y, 0, isHammer ? 32 : 24, 18);
                    Add(FxKind.Wave, e.X, e.Y, 0, isHammer ? 38 : 28, 11);
                    Dust(e.X, e.Y, 7);
                    Spray(e.X, e.Y, 1, 0, 0, 12, Stone, true);
                    if (isHammer) Leave(MarkKind.Crater, e.X, e.Y, 11, 0);
                    Leave(MarkKind.Crack, e.X, e.Y, isHammer ? 24 : e.B > 4 ? 17 : 11, 0, 0, isHammer ? MarkLife : 25);
                    Jolt(isHammer ? 4.5 : 2.4, isHammer ? 0.09 : 0.02);
                    break;
                case Ev.Jump: Dust(e.X, e.Y, 3); break;
                case Ev.Dash: Dust(e.X, e.Y, 6); break;
                case Ev.Shot:
                    if (e.A > 0) break;
                    Add(FxKind.Burst, e.X, e.Y, e.Z, 5, 4);
                    Fly(e.X - e.B * 8, e.Y - e.C * 8, e.Z + 1, -e.B * 0.8, -e.C * 0.8, 1.6, 26, 0xffe8b63a, 0.2);
                    Jolt(1, 0);
                    break;
                case Ev.Explode: Boom(e); break;
                case Ev.Bolt:
                    Add(FxKind.Lightning, e.X, e.Y, 0, 1, 12, rng.Next(1000));
                    Add(FxKind.Burst, e.X, e.Y, 2, 15, 10);
                    Add(FxKind.Wave, e.X, e.Y, 0, 28, 10);
                    Leave(MarkKind.Scorch, e.X, e.Y, 9, 0);
                    Leave(MarkKind.Crack, e.X, e.Y, 15, 0);
                    Spray(e.X, e.Y, 2, 0, 0, 16, 0xfffff27a, false);
                    Jolt(4, 0.08);
                    break;
                case Ev.Blink:
                    for (int k = 0; k < 16; k++) Fly(e.X + Rand(12), e.Y, e.Z + rng.NextDouble() * 9, Rand(2), Rand(2), Rand(1), 14, Violet, 0);
                    Add(FxKind.Swirl, e.X, e.Y, e.Z + 4, 11, 10, 0, e.A > 0 ? 1 : -1, Violet);
                    break;
                case Ev.Freeze:
                    Leave(MarkKind.Frost, e.X, e.Y, 12, 0, 0, 12);
                    Spray(e.X, e.Y, e.Z + 4, 0, 0, 14, Snow, false);
                    Say(e.X, e.Y, e.Z + 18, "FROZEN", Snow);
                    break;
                case Ev.Grab:
                    Add(FxKind.Burst, e.X, e.Y, e.Z, 8, 8);
                    Say(e.X, e.Y, e.Z + 14, ((Gear)(int)e.A).ToString().ToUpperInvariant(), 0xffffe28a);
                    break;
                case Ev.Clash:
                    Add(FxKind.Burst, e.X, e.Y, e.Z, 10, 9);
                    Spray(e.X, e.Y, e.Z, 0, 0, 18, Spark, false);
                    Jolt(2.4, 0.12);
                    break;
                case Ev.Break: Spray(e.X, e.Y, e.Z, 0, 0, 20, e.A > 0 ? Snow : 0xff9fc3e6, false); break;
                case Ev.Cast: Add(FxKind.Rune, e.X, e.Y, e.Z, 13, 16, 0, 1, ColorOf((Act)(int)e.A)); break;
                case Ev.Fizzle:
                    if ((Kind)(int)e.A == Kind.Arrow && e.Z <= 0) Leave(MarkKind.Arrow, e.X, e.Y, 7, turn, 0, 20);
                    else Dust(e.X, e.Y, 1);
                    break;
                case Ev.Landed: Dust(e.X, e.Y, 4); break;
                case Ev.Wall:
                    for (int k = -4; k <= 4; k++) Spray(e.X + e.A * k / 4, e.Y + e.B * k / 4, 2, 0, 0, 3, Snow, false);
                    Leave(MarkKind.Frost, e.X, e.Y, 18, 0, 0, 14);
                    Jolt(1.6, 0.02);
                    break;
                case Ev.WallHit:
                    Spray(e.X, e.Y, 6, 0, 0, 10, Snow, false);
                    Jolt(1, 0);
                    break;
                case Ev.WallGone:
                    for (int k = -4; k <= 4; k++) Spray(e.X + e.A * k / 4, e.Y + e.B * k / 4, 6, 0, 0, 5, k % 2 == 0 ? Snow : 0xff8fd0ff, false);
                    Jolt(1.4, 0);
                    break;
                case Ev.Gust:
                    Add(FxKind.Gust, e.X, e.Y, e.Z, 52, 12, Math.Atan2(e.B, e.A));
                    for (int k = 0; k < 14; k++) Fly(e.X, e.Y, e.Z + Rand(8), e.A * (3 + rng.NextDouble() * 3) + Rand(2), e.B * (3 + rng.NextDouble() * 3) + Rand(2), 0, 12, 0xffd8f0e4, 0);
                    break;
                case Ev.Healed:
                    for (int k = 0; k < 24; k++) Fly(e.X + Rand(14), e.Y, rng.NextDouble() * 10, Rand(1.5), Rand(1), 0.4 + rng.NextDouble(), 26, Leaf, 0);
                    Add(FxKind.Wave, e.X, e.Y, 0, 24, 12, 0, 1, Leaf);
                    Say(e.X, e.Y, 16, "HEALED", Leaf);
                    break;
            }
        }

        void Boom(Event e)
        {
            var move = (Move)(int)e.C;
            Add(FxKind.Blast, e.X, e.Y, e.Z, e.A * 1.1, 14);
            Spray(e.X, e.Y, e.Z, 0, 0, (int)(e.A * 0.8), 0xffff9d3c, false);
            if (move == Move.Fire)
            {
                Leave(MarkKind.Scorch, e.X, e.Y, 8, 0, 0, 25);
                Jolt(2, 0.04);
                return;
            }
            bool isMeteor = move == Move.Meteor;
            Add(FxKind.Shock, e.X, e.Y, 0, isMeteor ? 44 : 34, 20);
            Add(FxKind.Wave, e.X, e.Y, 0, isMeteor ? 54 : 40, 14);
            Leave(MarkKind.Scorch, e.X, e.Y, isMeteor ? 26 : 20, 0);
            Leave(MarkKind.Crater, e.X, e.Y, isMeteor ? 20 : 14, 0);
            if (isMeteor) Leave(MarkKind.Crack, e.X, e.Y, 36, 0);
            Spray(e.X, e.Y, 1, 0, 0, 14, Stone, true);
            Dust(e.X, e.Y, 12);
            Jolt(isMeteor ? 6 : 5, 0.12);
        }

        // Everything that only looks good: it never touches the fight.
        void Drift(double dt)
        {
            for (int k = Fxs.Count - 1; k >= 0; k--) if ((Fxs[k].T += dt) >= Fxs[k].Life) Fxs.RemoveAt(k);
            for (int k = Ghosts.Count - 1; k >= 0; k--) if ((Ghosts[k].T += dt) >= 8) Ghosts.RemoveAt(k);
            for (int k = Drops.Count - 1; k >= 0; k--)
            {
                Drop d = Drops[k];
                d.X += d.Vx * dt;
                d.Y += d.Vy * dt;
                d.Z += d.Vz * dt;
                d.Vz -= d.Pull * dt;
                d.Life -= dt;
                bool hasLanded = d.Z <= 0 && d.Vz < 0;
                if (hasLanded && d.IsInk) Leave(MarkKind.Ink, d.X, d.Y, 1 + rng.Next(3), 0, d.Color, 9 + rng.NextDouble() * 6);
                if (hasLanded || d.Life <= 0) Drops.RemoveAt(k);
            }
            if (Drops.Count > 280) Drops.RemoveRange(0, Drops.Count - 280);
            int before = Marks.Count;
            Marks.RemoveAll(m => m.Until <= Clock);
            if (Marks.Count > 260) Marks.RemoveRange(0, Marks.Count - 260);
            if (Marks.Count != before) MarksChanged++;
        }
    }
}
