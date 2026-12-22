// The rules of the fight. The app and the trainer both run this file, so what
// a brain learns in practice is exactly what happens on screen.
//
// The whole screen is the floor: X runs right and Y runs up it, and a crab
// walks as freely one way as the other. Z is height above the floor. Lengths
// are art pixels; time is ticks, 30 a second.
using System;
using System.Collections.Generic;

namespace CrabFight
{
    // From Enter on a crab takes no orders and no damage; from Daze on, only
    // the app's cutscenes use it.
    public enum Act
    {
        Free, Rise, Fall, Thrust, Guard, Dash, Hurt, Shoot, Smash, Bow, Lob,
        Fire, Ice, Bolt, Wall, Meteor, Gust, Gravity, Clones, Chronos, Prism,
        Heal, Frozen, Shock, Land, Enter, Ko, Daze, Leap, Dive, Cheer, Exit
    }

    // A crab with no weapon picked up fights with its spear.
    public enum Gear { Spear, Gun, Shield, Hammer, Bow, Bomb }

    // Things in flight. Mark and Meteor are places about to be struck from above.
    public enum Kind { None, Bullet, Arrow, Bomb, Fireball, Icicle, Decoy, ChainBolt, Mark, Meteor }

    // What a brain can choose to do, besides which way to move.
    public enum Do
    {
        Nothing, Jump, Guard, Light, Heavy, Dash, Fire, Ice, Bolt, Blink, Wall, Meteor, Gust, Heal,
        Gravity, Clones, Chronos, Prism
    }

    // The kinds of blow, and the other things that make a fight worth watching.
    public enum Move
    {
        Slash, Thrust, Stomp, Gun, Smash, Bow, Bomb, Fire, Ice, Bolt, Meteor, Gust, Block, Grab, Blink, Wall, Heal,
        Gravity, Clones, Chronos, Prism
    }

    public enum Ev
    {
        Hit, Block, Slash, Slam, Jump, Dash, Shot, Explode, Bolt, Blink, Freeze, Grab, Clash, Break, Cast, Fizzle, Landed,
        Wall, WallHit, WallGone, Gust, Healed,
        VoidWell, VoidBoom, ChainArc, Shock, CloneSpawn, ClonePop, Chronos, Reflect, Backstab, Burn
    }

    public enum ZoneKind { None, Gravity, Burn, Chronos }

    public struct Zone
    {
        public ZoneKind Kind;
        public double X, Y, Radius, Force;
        public int Owner, Age, Life;
    }

    public struct Decoy
    {
        public bool Alive;
        public double X, Y, Z, Vx, Vy;
        public int Owner, Age, Life, Face, ShootWait;
    }

    public struct Event
    {
        public Ev Kind;
        public double X, Y, Z, A, B, C;
        public int Who;
    }

    public struct Shot
    {
        public Kind Kind;
        public double X, Y, Z, Vx, Vy, Vz, Force; // Force: 1, or less for a move that has gone stale
        public int Owner, Age;
    }

    // A wall of ice, from one end to the other.
    public struct IceWall
    {
        public double X0, Y0, X1, Y1, Hp;
        public int Age;
    }

    public sealed class Crab
    {
        public double X, Y, Z, Vx, Vy, Vz, Hp, Mana, Force, SwarmForce;
        public double Ax, Ay; // which way it is aiming, a step one long
        public int Face, T, Uses, DashWait, GuardWait, CastWait, HealWait, Safe, Hits, IceSafe, ShockSafe, PrismTicks, PrismFlash, SwarmTicks, SwarmLeft, SlowPhase;
        public Act Act;
        public Gear Gear;
        public bool Chain, Slowed;
        public int Flair; // a bit for every kind of Move it has pulled off this round
        public int LastMove, PrevMove, Streak, Repeats, Attacks;
        public readonly double[] Fresh = new double[Fight.MoveCount], Dealt = new double[Fight.MoveCount]; // for each Move: how rested it is, and the harm it has done
        public readonly int[] SpellWait = new int[Fight.MoveCount]; // per-spell cooldown ticks remaining

        public bool Down { get { return Z <= 0; } }

        public void Begin(Act act) { Act = act; T = 0; Chain = false; }

        public void NoteMove(Move move)
        {
            int m = (int)move;
            if (Attacks > 0 && LastMove == m) { Repeats++; Streak++; }
            else Streak = 1;
            PrevMove = LastMove;
            LastMove = m;
            Attacks++;
        }

        // The same move over and over grows weak, until it has had a rest.
        public void Attack(Act act, Move move)
        {
            Begin(act);
            NoteMove(move);
            Force = 0.3 + 0.7 * Fresh[(int)move];
            Fresh[(int)move] *= 0.45;
        }

        public void Show(Move move) { Flair |= 1 << (int)move; }

        public void Reset(double x, double y, double z, int face)
        {
            X = x; Y = y; Z = z; Face = face; Ax = face; Ay = 0;
            Vx = Vy = Vz = 0;
            Hp = Fight.HpMax; Mana = 50; Force = 1; SwarmForce = 1;
            T = Uses = DashWait = GuardWait = CastWait = HealWait = Safe = Hits = IceSafe = ShockSafe = PrismTicks = PrismFlash = SwarmTicks = SwarmLeft = SlowPhase = Flair = 0;
            LastMove = PrevMove = -1;
            Streak = Repeats = Attacks = 0;
            Act = Act.Enter; Gear = Gear.Spear; Chain = Slowed = false;
            for (int k = 0; k < Fresh.Length; k++) { Fresh[k] = 1; Dealt[k] = 0; SpellWait[k] = 0; }
        }

        public void UseUp() { if (--Uses <= 0) Gear = Gear.Spear; }
    }

    public sealed class Fight
    {
        public const int MoveCount = 21;
        public const double HpMax = 24, ManaMax = 100, SoakShield = 0.99, SoakWeapon = 0.60, Gravity = 0.22;
        public const double CostFire = 24, CostIce = 22, CostBolt = 32, CostBlink = 38, CostWall = 24, CostMeteor = 48, CostGust = 16, CostHeal = 20;
        public const double CostGravity = 38, CostClones = 38, CostChronos = 44, CostPrism = 40;
        public const int HealTicks = 150;     // five seconds, if nobody interrupts
        public const double HealAll = 9;      // health a whole heal gives back
        public const int SuddenDeath = 1800;  // from here on both bleed until one falls
        public const int ThinkEvery = 3;      // ticks between decisions
        public const int WallLife = 240;
        public const int GravityLife = 105, BurnLife = 120, ChronosLife = 105, CloneLife = 120, PrismLife = 60, ShockTicks = 24;

        // Individual spell cooldowns (30 ticks = 1s): higher tactical advantage -> longer cooldown.
        public static int CooldownOf(Move move)
        {
            switch (move)
            {
                case Move.Gust: return 75;       // 2.5s - light utility push/deflect
                case Move.Ice: return 90;        // 3.0s - fast ranged + freeze
                case Move.Fire: return 120;      // 4.0s - medium offensive fireball
                case Move.Wall: return 180;      // 6.0s - tactical ice cover
                case Move.Bolt: return 180;      // 6.0s - chain lightning + shock + detonation
                case Move.Gravity: return 270;   // 9.0s - 3.5s void pull + implosion
                case Move.Clones: return 270;    // 9.0s - 2 decoys for 4s
                case Move.Blink: return 270;     // 9.0s - instant teleport + invuln + backstab
                case Move.Prism: return 330;     // 11.0s - 2s 1.35x projectile/bomb reflect
                case Move.Chronos: return 360;   // 12.0s - 3.5s 50% enemy slow dome
                case Move.Meteor: return 390;    // 13.0s - 6-meteor swarm + burning craters
                case Move.Heal: return 540;      // 18.0s - full heal channel
                default: return 0;
            }
        }
        const double WallThick = 7, WallHalf = 18;
        static readonly int[] UsesOf = { 0, 9, 8, 3, 5, 3 };
        // What drops, guns, bombs and hammers twice as often as the rest.
        static readonly Gear[] Drops = { Gear.Gun, Gear.Gun, Gear.Bomb, Gear.Bomb, Gear.Shield, Gear.Hammer, Gear.Hammer, Gear.Bow };

        public readonly Crab[] Crabs = { new Crab(), new Crab() };
        public readonly Shot[] Shots = new Shot[32];
        public readonly IceWall[] Walls = new IceWall[6];
        public readonly Zone[] Zones = new Zone[14];
        public readonly Decoy[] Decoys = new Decoy[6];
        public readonly List<Event> Events; // null in practice, where nobody looks
        public double W, H, ItemX, ItemY, ItemZ;
        public Gear Item;
        public int ItemT, NextDrop, Tick, Winner;
        readonly bool[] slammed = new bool[2];
        long seed = 1;

        public Fight(bool isSeen) { if (isSeen) Events = new List<Event>(); }

        public double Rnd()
        {
            seed = seed * 16807 % 2147483647;
            return seed / 2147483647.0;
        }

        // A fresh round: full health, no weapons, both dropping in at once.
        public void Reset(int newSeed, double w, double h)
        {
            seed = 1 + ((long)newSeed * 48271 + 11) % 2147483645;
            for (int i = 0; i < 3; i++) Rnd();
            W = w; H = h;
            Crabs[0].Reset(w * 0.3, h * 0.45, h * 0.6, 1);
            Crabs[1].Reset(w * 0.7, h * 0.45, h * 0.6, -1);
            Array.Clear(Shots, 0, Shots.Length);
            Array.Clear(Walls, 0, Walls.Length);
            Array.Clear(Zones, 0, Zones.Length);
            Array.Clear(Decoys, 0, Decoys.Length);
            Item = Gear.Spear;
            ItemT = Tick = 0;
            NextDrop = 70;
            Winner = -1;
            if (Events != null) Events.Clear();
        }

        void Emit(Ev kind, double x, double y, double z, double a, double b, double c, int who)
        {
            if (Events != null) Events.Add(new Event { Kind = kind, X = x, Y = y, Z = z, A = a, B = b, C = c, Who = who });
        }

        public double ClampX(double x) { return Math.Min(W - 8, Math.Max(8, x)); }
        public double ClampY(double y) { return Math.Min(H - 16, Math.Max(3, y)); }

        public static double Far(double dx, double dy) { return Math.Sqrt(dx * dx + dy * dy); }

        // Turns a crab to face and aim at the other.
        static void Aim(Crab me, Crab foe)
        {
            double dx = foe.X - me.X, dy = foe.Y - me.Y, far = Far(dx, dy);
            if (far > 0.5) { me.Ax = dx / far; me.Ay = dy / far; }
            if (Math.Abs(dx) > 0.5) me.Face = dx > 0 ? 1 : -1;
        }

        public void Spawn(Kind kind, double x, double y, double z, double vx, double vy, double vz, int owner, double force)
        {
            for (int k = 0; k < Shots.Length; k++)
            {
                if (Shots[k].Kind != Kind.None) continue;
                Shots[k] = new Shot { Kind = kind, X = x, Y = y, Z = z, Vx = vx, Vy = vy, Vz = vz, Owner = owner, Force = force };
                return;
            }
        }

        public void SpawnZone(ZoneKind kind, double x, double y, double radius, int life, int owner, double force)
        {
            int spot = 0;
            for (int k = 0; k < Zones.Length; k++)
            {
                if (Zones[k].Kind == ZoneKind.None) { spot = k; break; }
                if (Zones[k].Age > Zones[spot].Age) spot = k;
            }
            Zones[spot] = new Zone { Kind = kind, X = ClampX(x), Y = ClampY(y), Radius = radius, Life = life, Owner = owner, Force = force };
        }

        void SpawnClones(int i)
        {
            Crab me = Crabs[i];
            int placed = 0;
            for (int k = 0; k < Decoys.Length && placed < 2; k++)
            {
                if (Decoys[k].Alive && Decoys[k].Owner != i) continue;
                double ang = (placed == 0 ? 1.2 : -1.2) + Math.Atan2(me.Ay, me.Ax);
                double nx = ClampX(me.X + Math.Cos(ang) * 18), ny = ClampY(me.Y + Math.Sin(ang) * 14);
                Decoys[k] = new Decoy
                {
                    Alive = true, Owner = i, Life = CloneLife, Face = me.Face, ShootWait = 24 + placed * 18,
                    X = nx, Y = ny, Z = me.Z, Vx = Math.Cos(ang) * 2.2, Vy = Math.Sin(ang) * 2.2
                };
                placed++;
            }
            Emit(Ev.CloneSpawn, me.X, me.Y, me.Z + 4, 0, 0, 0, i);
            me.Show(Move.Clones);
        }

        void PopDecoy(int k)
        {
            Decoy d = Decoys[k];
            if (!d.Alive) return;
            Decoys[k].Alive = false;
            Emit(Ev.ClonePop, d.X, d.Y, d.Z + 4, 0, 0, 0, d.Owner);
        }

        bool InsideChronos(double x, double y, int victimOwner)
        {
            for (int k = 0; k < Zones.Length; k++)
            {
                Zone z = Zones[k];
                if (z.Kind != ZoneKind.Chronos || z.Owner == victimOwner) continue;
                if (Far(x - z.X, y - z.Y) < z.Radius) return true;
            }
            return false;
        }

        // Light burn DoT without launching the victim into full hitstun.
        void BurnTick(int i, double power, int owner)
        {
            Crab v = Crabs[i];
            if (v.Safe > 0 || v.Act >= Act.Enter || v.Hp <= 0) return;
            double loss = Math.Min(v.Hp, power);
            v.Hp -= loss;
            if (owner != i) Crabs[owner].Dealt[(int)Move.Meteor] += loss;
            Emit(Ev.Burn, v.X, v.Y, v.Z + 4, loss, 0, 0, i);
            if (v.Hp <= 0 && Winner < 0)
            {
                v.Hp = 0;
                v.Begin(Act.Ko);
                Winner = 1 - i;
            }
        }

        // ---- walls ----------------------------------------------------------

        // How far along the wall (0 to 1) and how far off to its side a point is.
        static void Beside(ref IceWall w, double x, double y, out double along, out double off, out double nx, out double ny)
        {
            double lx = w.X1 - w.X0, ly = w.Y1 - w.Y0, len = Math.Max(0.01, Far(lx, ly));
            nx = -ly / len;
            ny = lx / len;
            along = ((x - w.X0) * lx + (y - w.Y0) * ly) / (len * len);
            off = (x - w.X0) * nx + (y - w.Y0) * ny;
        }

        // The first wall crossed on the way from one point to another, or -1.
        public int WallBetween(double x0, double y0, double x1, double y1)
        {
            for (int k = 0; k < Walls.Length; k++)
            {
                if (Walls[k].Hp <= 0) continue;
                double a0, o0, a1, o1, nx, ny;
                Beside(ref Walls[k], x0, y0, out a0, out o0, out nx, out ny);
                Beside(ref Walls[k], x1, y1, out a1, out o1, out nx, out ny);
                if (o0 * o1 > 0) continue;
                double at = a0 + (a1 - a0) * (o0 == o1 ? 0 : o0 / (o0 - o1));
                if (at >= -0.05 && at <= 1.05) return k;
            }
            return -1;
        }

        void HitWall(int k, double power)
        {
            double x = (Walls[k].X0 + Walls[k].X1) / 2, y = (Walls[k].Y0 + Walls[k].Y1) / 2;
            Walls[k].Hp -= power;
            Emit(Walls[k].Hp > 0 ? Ev.WallHit : Ev.WallGone, x, y, 4, Walls[k].X0 - x, Walls[k].Y0 - y, 0, -1);
        }

        void Raise(int i)
        {
            Crab me = Crabs[i];
            double x = ClampX(me.X + me.Ax * 24), y = ClampY(me.Y + me.Ay * 24);
            int spot = 0;
            for (int k = 0; k < Walls.Length; k++)
            {
                if (Walls[k].Hp <= 0) { spot = k; break; }
                if (Walls[k].Age > Walls[spot].Age) spot = k;
            }
            Walls[spot] = new IceWall
            {
                X0 = x - me.Ay * WallHalf, Y0 = y + me.Ax * WallHalf, X1 = x + me.Ay * WallHalf, Y1 = y - me.Ax * WallHalf, Hp = 4
            };
            Emit(Ev.Wall, x, y, 0, me.Ay * WallHalf, -me.Ax * WallHalf, 0, i);
            me.Show(Move.Wall);
        }

        // ---- blows ----------------------------------------------------------

        // A blow lands on crab i, pushing it along (ax, ay). True if it was felt in full.
        public bool Hurt(int i, double power, double ax, double ay, bool isFromAbove, Move move)
        {
            Crab v = Crabs[i];
            if (v.Safe > 0 || v.Act >= Act.Enter) return false;
            bool isUp = v.Act == Act.Guard && (isFromAbove || v.Ax * ax + v.Ay * ay < -0.2);
            bool hasShield = isUp && v.Gear == Gear.Shield;
            double loss = Math.Min(v.Hp, power * (1 - (hasShield ? SoakShield : isUp ? SoakWeapon : 0)));
            v.Hp -= loss;
            Crabs[1 - i].Dealt[(int)move] += loss;
            if (isUp)
            {
                v.Show(Move.Block);
                v.Mana = Math.Min(ManaMax, v.Mana + 6);
                if (move <= Move.Stomp)
                {
                    // A swing that meets a guard leaves its owner reeling, and open.
                    Crab open = Crabs[1 - i];
                    open.Begin(Act.Land);
                    open.T = -9;
                    open.Vx = -ax * 1.2;
                    open.Vy = -ay * 1.2;
                }
                Emit(Ev.Block, v.X + v.Ax * 8, v.Y + v.Ay * 8, v.Z + 5, hasShield ? 1 : 0, ax, ay, i);
                v.Vx = ax * (hasShield ? 0.8 : 1.6);
                v.Vy = ay * (hasShield ? 0.8 : 1.6);
                if (hasShield)
                {
                    v.Uses -= power >= 3 ? 4 : 1;
                    if (v.Uses <= 0)
                    {
                        v.Gear = Gear.Spear;
                        Emit(Ev.Break, v.X + v.Ax * 8, v.Y + v.Ay * 8, 5, 0, 0, 0, i);
                    }
                }
                else if (power >= 3) v.Begin(Act.Hurt);
            }
            else
            {
                Emit(Ev.Hit, v.X, v.Y, v.Z + 4, power, ax, ay, i);
                Crabs[1 - i].Show(move);
                v.Begin(Act.Hurt);
                v.Vx = ax * (0.9 + 0.5 * power);
                v.Vy = ay * (0.9 + 0.5 * power);
                v.Vz = 0.8 + 0.5 * power;
                v.Z = Math.Max(v.Z, 0.01);
                if (++v.Hits >= 5) { v.Hits = 0; v.Safe = 24; } // nobody is juggled for ever
            }
            if (v.Hp <= 0 && Winner < 0)
            {
                v.Hp = 0;
                v.Begin(Act.Ko);
                Winner = 1 - i;
            }
            return !isUp;
        }

        void Explode(double x, double y, double z, double radius, double power, int owner, Move move)
        {
            Emit(Ev.Explode, x, y, z, radius, power, (int)move, owner);
            for (int k = 0; k < Walls.Length; k++)
            {
                if (Walls[k].Hp <= 0) continue;
                if (Far((Walls[k].X0 + Walls[k].X1) / 2 - x, (Walls[k].Y0 + Walls[k].Y1) / 2 - y) < radius + 8) HitWall(k, power);
            }
            for (int i = 0; i < 2; i++)
            {
                double dx = Crabs[i].X - x, dy = Crabs[i].Y - y, far = Far(dx, dy);
                if (far >= radius + 5 || Crabs[i].Z > z + radius) continue;
                double part = (far < radius * 0.6 ? 1 : 0.6) * (i == owner ? 0.35 : 1);
                if (far < 0.5) { dx = Crabs[i].Face; dy = 0; far = 1; }
                Hurt(i, power * part, dx / far, dy / far, false, move);
            }
        }

        void Melee(int i, double reach, double power, Move move)
        {
            Crab me = Crabs[i], foe = Crabs[1 - i];
            // Melee swings shatter enemy mirror clones in reach.
            for (int k = 0; k < Decoys.Length; k++)
                if (Decoys[k].Alive && Decoys[k].Owner != i && Far(Decoys[k].X - me.X, Decoys[k].Y - me.Y) < reach + 4)
                    PopDecoy(k);
            double dx = foe.X - me.X, dy = foe.Y - me.Y, far = Far(dx, dy), blade = Math.Min(reach, far);
            int wall = WallBetween(me.X, me.Y, me.X + me.Ax * blade, me.Y + me.Ay * blade);
            if (wall >= 0) { HitWall(wall, power * 1.4); return; }
            if (far >= reach || Math.Abs(foe.Z - me.Z) >= 13 || (far > 6 && (dx * me.Ax + dy * me.Ay) / far < 0.5)) return;
            bool isSwinging = foe.Act >= Act.Rise && foe.Act <= Act.Thrust && foe.Ax * me.Ax + foe.Ay * me.Ay < 0;
            if (isSwinging && Rnd() < 0.35)
            {
                // Blade on blade: both are thrown back.
                Emit(Ev.Clash, (me.X + foe.X) / 2, (me.Y + foe.Y) / 2, 6, 0, 0, 0, i);
                foreach (Crab c in Crabs)
                {
                    c.Begin(Act.Land);
                    c.Vx = -c.Ax * 2.2;
                    c.Vy = -c.Ay * 2.2;
                }
                return;
            }
            if (Hurt(1 - i, power * me.Force, me.Ax, me.Ay, false, move)) me.Chain = true;
        }

        // Chain lightning arcs to nearby bombs (detonating them), walls, and decoys.
        void ChainArcFrom(double x, double y, int owner, double force)
        {
            const double reach = 58;
            for (int k = 0; k < Shots.Length; k++)
            {
                Shot s = Shots[k];
                if (s.Kind != Kind.Bomb) continue;
                if (Far(s.X - x, s.Y - y) > reach) continue;
                Emit(Ev.ChainArc, x, y, 5, s.X, s.Y, s.Z + 3, owner);
                Shots[k].Kind = Kind.None;
                Explode(s.X, s.Y, s.Z, 26, 4.5 * Math.Max(0.7, force), owner, Move.Bolt);
            }
            for (int k = 0; k < Decoys.Length; k++)
            {
                if (!Decoys[k].Alive || Decoys[k].Owner == owner) continue;
                if (Far(Decoys[k].X - x, Decoys[k].Y - y) > reach) continue;
                Emit(Ev.ChainArc, x, y, 5, Decoys[k].X, Decoys[k].Y, Decoys[k].Z + 4, owner);
                PopDecoy(k);
            }
            for (int k = 0; k < Walls.Length; k++)
            {
                if (Walls[k].Hp <= 0) continue;
                double wx = (Walls[k].X0 + Walls[k].X1) / 2, wy = (Walls[k].Y0 + Walls[k].Y1) / 2;
                if (Far(wx - x, wy - y) > reach) continue;
                Emit(Ev.ChainArc, x, y, 5, wx, wy, 6, owner);
                HitWall(k, 2.2);
            }
        }

        // ---- choices --------------------------------------------------------

        // A free crab acts on what its brain chose: `on` is toward the other (or
        // away), `side` is around it, one way or the other.
        void Choose(int i, int on, int side, Do what, bool isFresh)
        {
            Crab me = Crabs[i], foe = Crabs[1 - i];
            Aim(me, foe);
            double wx = me.Ax * on - me.Ay * side, wy = me.Ay * on + me.Ax * side, size = Math.Max(1, Far(wx, wy));
            wx /= size;
            wy /= size;
            double pace = on > 0 ? 2.3 : 1.9;
            if (me.Down) { me.Vx = wx * pace; me.Vy = wy * pace; }
            else
            {
                me.Vx = me.Vx * 0.94 + wx * 0.15;
                me.Vy = me.Vy * 0.94 + wy * 0.15;
            }
            if (!isFresh) return;
            switch (what)
            {
                case Do.Jump:
                    if (!me.Down) break;
                    me.Vz = 3.3;
                    me.Z = 0.01;
                    Emit(Ev.Jump, me.X, me.Y, 0, 0, 0, 0, i);
                    break;
                case Do.Guard:
                    if (me.GuardWait <= 0) me.Begin(Act.Guard);
                    break;
                case Do.Light:
                    me.Attack(Act.Rise, Move.Slash);
                    break;
                case Do.Heavy:
                    if (me.Gear == Gear.Gun) me.Attack(Act.Shoot, Move.Gun);
                    else if (me.Gear == Gear.Hammer) me.Attack(Act.Smash, Move.Smash);
                    else if (me.Gear == Gear.Bow) me.Attack(Act.Bow, Move.Bow);
                    else if (me.Gear == Gear.Bomb) me.Attack(Act.Lob, Move.Bomb);
                    else me.Attack(Act.Thrust, Move.Thrust);
                    break;
                case Do.Dash:
                    if (me.DashWait > 0) break;
                    me.Begin(Act.Dash);
                    me.DashWait = 45;
                    if (on == 0 && side == 0) { wx = me.Ax; wy = me.Ay; }
                    me.Vx = wx * 6;
                    me.Vy = wy * 6;
                    Emit(Ev.Dash, me.X, me.Y, 0, me.Vx, me.Vy, 0, i);
                    break;
                case Do.Fire: Cast(me, Act.Fire, Move.Fire, CostFire); break;
                case Do.Ice: Cast(me, Act.Ice, Move.Ice, CostIce); break;
                case Do.Bolt: Cast(me, Act.Bolt, Move.Bolt, CostBolt); break;
                case Do.Wall: Cast(me, Act.Wall, Move.Wall, CostWall); break;
                case Do.Meteor: Cast(me, Act.Meteor, Move.Meteor, CostMeteor); break;
                case Do.Gust: Cast(me, Act.Gust, Move.Gust, CostGust); break;
                case Do.Gravity: Cast(me, Act.Gravity, Move.Gravity, CostGravity); break;
                case Do.Clones: Cast(me, Act.Clones, Move.Clones, CostClones); break;
                case Do.Chronos: Cast(me, Act.Chronos, Move.Chronos, CostChronos); break;
                case Do.Prism: Cast(me, Act.Prism, Move.Prism, CostPrism); break;
                case Do.Heal:
                    if (me.HealWait > 0 || !me.Down || me.Hp > HpMax - 3 || me.Mana < CostHeal) break;
                    me.HealWait = 540;
                    me.Mana -= CostHeal;
                    me.NoteMove(Move.Heal);
                    me.Begin(Act.Heal);
                    break;
                case Do.Blink:
                    if (me.CastWait > 0 || me.SpellWait[(int)Move.Blink] > 0 || me.Mana < CostBlink) break;
                    me.Mana -= CostBlink;
                    me.CastWait = 32;
                    me.SpellWait[(int)Move.Blink] = CooldownOf(Move.Blink);
                    double blinkForce = 0.3 + 0.7 * me.Fresh[(int)Move.Blink];
                    me.Fresh[(int)Move.Blink] *= 0.45;
                    me.NoteMove(Move.Blink);
                    me.Show(Move.Blink);
                    me.Safe = Math.Max(me.Safe, 9); // 0.3s invulnerability during phantom blink
                    Emit(Ev.Blink, me.X, me.Y, me.Z, 0, 0, 0, i);
                    double dist = Far(foe.X - me.X, foe.Y - me.Y), maxJump = W * 0.5;
                    double jump = on >= 0 ? Math.Min(maxJump, dist + 17) : -Math.Min(maxJump, 75);
                    me.X = ClampX(me.X + me.Ax * jump);
                    me.Y = ClampY(me.Y + me.Ay * jump);
                    me.Z = me.Vx = me.Vy = me.Vz = 0;
                    Aim(me, foe);
                    Emit(Ev.Blink, me.X, me.Y, 0, 1, 0, 0, i);
                    // Phantom Blink ambush: instant backstab slash with high knockback if behind the foe.
                    if (on >= 0 && Far(foe.X - me.X, foe.Y - me.Y) < 30 && Math.Abs(foe.Z - me.Z) < 16)
                    {
                        Emit(Ev.Backstab, foe.X, foe.Y, foe.Z + 5, me.Ax, me.Ay, 0, i);
                        if (Hurt(1 - i, 1.9 * blinkForce, me.Ax, me.Ay, false, Move.Blink))
                        {
                            foe.Vx = me.Ax * 4.4;
                            foe.Vy = me.Ay * 4.4;
                            foe.Vz = Math.Max(foe.Vz, 2.2);
                        }
                    }
                    me.Begin(Act.Land);
                    break;
            }
        }

        static void Cast(Crab me, Act spell, Move move, double cost)
        {
            if (me.CastWait > 0 || me.SpellWait[(int)move] > 0 || me.Mana < cost) return;
            me.Mana -= cost;
            me.SpellWait[(int)move] = CooldownOf(move);
            me.Attack(spell, move);
        }

        static void Slow(Crab c, double part) { c.Vx *= part; c.Vy *= part; }

        // A crab in the middle of a move carries it on.
        void Carry(int i, Do what)
        {
            Crab me = Crabs[i], foe = Crabs[1 - i];
            Act act = me.Act;
            int t = me.T;
            double gap = Far(foe.X - me.X, foe.Y - me.Y), push;
            switch (act)
            {
                case Act.Rise:
                case Act.Fall:
                case Act.Thrust:
                    int hitAt = act == Act.Rise ? 7 : act == Act.Fall ? 6 : 8;
                    int length = act == Act.Rise ? 13 : act == Act.Fall ? 12 : 22;
                    if (t < hitAt - 2) Aim(me, foe);
                    if (me.Down)
                    {
                        push = t > 3 && t <= hitAt && gap > 13 ? (act == Act.Thrust ? 2.8 : 2) : 0;
                        me.Vx = me.Ax * push;
                        me.Vy = me.Ay * push;
                    }
                    if (t == hitAt - 1 && act != Act.Thrust) Emit(Ev.Slash, me.X, me.Y, me.Z + 4, act == Act.Rise ? 1 : -1, me.Ax, me.Ay, i);
                    if (t == hitAt)
                    {
                        // Spear: fast slash (1.1), slower thrust (1.9).
                        if (act == Act.Thrust) Melee(i, 29, 1.9, Move.Thrust); else Melee(i, 23, 1.1, Move.Slash);
                        if (me.Act != act) return;
                    }
                    if (me.Chain && t >= hitAt + 3 && what == Do.Light && act != Act.Thrust)
                        me.Begin(act == Act.Rise ? Act.Fall : Act.Thrust); // a combo keeps its force
                    else if (t > length) me.Begin(Act.Free);
                    break;
                case Act.Guard:
                    // Nothing can be swung, fired or cast until it comes down.
                    Aim(me, foe);
                    Slow(me, 0.8);
                    if (me.Gear == Gear.Shield && me.Down && gap > 24) { me.Vx += me.Ax * 0.14; me.Vy += me.Ay * 0.14; }
                    if (t > 45 || (t > 8 && what != Do.Guard))
                    {
                        me.GuardWait = 24; // so that no one can hide behind a guard all day
                        me.Begin(Act.Free);
                    }
                    break;
                case Act.Dash:
                    if (t > 9) { Slow(me, 0.3); me.Begin(Act.Free); }
                    break;
                case Act.Hurt:
                    if (me.Down) Slow(me, 0.8);
                    if (t > 11 && me.Down) { me.Hits = Math.Max(0, me.Hits - 1); me.Begin(Act.Free); }
                    break;
                case Act.Frozen:
                    me.Vx = me.Vy = 0;
                    if (t > 30)
                    {
                        Emit(Ev.Break, me.X, me.Y, 4, 1, 0, 0, i);
                        me.Begin(Act.Free);
                    }
                    break;
                case Act.Shock:
                    me.Vx *= 0.6; me.Vy *= 0.6;
                    if (t > ShockTicks) me.Begin(Act.Free);
                    break;
                case Act.Land:
                    if (me.Down) Slow(me, 0.6);
                    if (t > 5 && me.Down) me.Begin(Act.Free);
                    break;
                case Act.Shoot:
                    Aim(me, foe);
                    Slow(me, 0.7);
                    if ((t == 5 || t == 9 || t == 13) && me.Gear == Gear.Gun)
                    {
                        Spawn(Kind.Bullet, me.X + me.Ax * 12, me.Y + me.Ay * 12, me.Z + 5, me.Ax * 8.5, me.Ay * 8.5, 0, i, me.Force);
                        Emit(Ev.Shot, me.X + me.Ax * 16, me.Y + me.Ay * 16, me.Z + 5, 0, me.Ax, me.Ay, i);
                        me.Vx = -me.Ax * 0.9;
                        me.Vy = -me.Ay * 0.9;
                        me.UseUp();
                    }
                    if (t > 17) me.Begin(Act.Free);
                    break;
                case Act.Smash:
                    if (t < 10) Aim(me, foe);
                    push = me.Down && t > 6 && t < 12 && gap > 15 ? 2.4 : 0;
                    me.Vx = me.Ax * push;
                    me.Vy = me.Ay * push;
                    if (t == 12)
                    {
                        Emit(Ev.Slam, me.X + me.Ax * 14, me.Y + me.Ay * 14, 0, 2, 0, 0, i);
                        // Slow heavy hammer slam: highest melee burst (4.2).
                        Melee(i, 27, 4.2, Move.Smash);
                        me.UseUp();
                        if (me.Act != act) return;
                    }
                    if (t > 24) me.Begin(Act.Free);
                    break;
                case Act.Bow:
                    Aim(me, foe);
                    Slow(me, 0.7);
                    if (t == 13)
                    {
                        double time = Math.Max(2, gap / 8);
                        Spawn(Kind.Arrow, me.X + me.Ax * 9, me.Y + me.Ay * 9, me.Z + 5, me.Ax * 8, me.Ay * 8, (foe.Z - me.Z) / time + 0.03 * time, i, me.Force);
                        Emit(Ev.Shot, me.X, me.Y, me.Z + 5, 1, me.Ax, me.Ay, i);
                        me.UseUp();
                    }
                    if (t > 19) me.Begin(Act.Free);
                    break;
                case Act.Lob:
                    Aim(me, foe);
                    Slow(me, 0.7);
                    if (t == 8)
                    {
                        // Thrown to come down where the other will be.
                        double time = Math.Min(24, Math.Max(9, gap / 5));
                        double tx = foe.X + foe.Vx * time * 0.5 - me.X, ty = foe.Y + foe.Vy * time * 0.5 - me.Y;
                        Spawn(Kind.Bomb, me.X, me.Y, me.Z + 9, tx / time, ty / time, 0.08 * time - 6 / time, i, me.Force);
                        me.UseUp();
                    }
                    if (t > 14) me.Begin(Act.Free);
                    break;
                case Act.Fire:
                case Act.Ice:
                case Act.Bolt:
                case Act.Wall:
                case Act.Meteor:
                case Act.Gust:
                case Act.Gravity:
                case Act.Clones:
                case Act.Chronos:
                case Act.Prism:
                    Aim(me, foe);
                    if (me.Down) Slow(me, 0.7);
                    int castAt = act == Act.Gust ? 6 : act == Act.Prism ? 7 : act == Act.Clones ? 8
                        : act == Act.Gravity ? 12 : act == Act.Meteor ? 14 : 10;
                    int castEnd = act == Act.Prism ? 14 : act == Act.Clones ? 15 : act == Act.Gravity ? 20
                        : act == Act.Meteor ? 22 : 17;
                    if (t == 1) Emit(Ev.Cast, me.X, me.Y, me.Z, (int)act, 0, 0, i);
                    if (t == castAt) Release(i, act);
                    if (t > castEnd) me.Begin(Act.Free);
                    break;
                case Act.Heal:
                    // Slow, and lost to the first blow that lands.
                    me.Vx = me.Vy = 0;
                    me.Hp = Math.Min(HpMax, me.Hp + HealAll / HealTicks);
                    if (t == HealTicks / 2) me.Show(Move.Heal);
                    if (t < HealTicks) break;
                    Emit(Ev.Healed, me.X, me.Y, 0, 0, 0, 0, i);
                    me.Begin(Act.Free);
                    break;
            }
        }

        void Release(int i, Act spell)
        {
            Crab me = Crabs[i], foe = Crabs[1 - i];
            me.CastWait = 25;
            switch (spell)
            {
                case Act.Fire:
                    Spawn(Kind.Fireball, me.X + me.Ax * 9, me.Y + me.Ay * 9, me.Z + 5, me.Ax * 5.5, me.Ay * 5.5, 0, i, me.Force);
                    break;
                case Act.Ice:
                    // Three shards in a fan.
                    for (int k = -1; k <= 1; k++)
                    {
                        double cos = Math.Cos(k * 0.2), sin = Math.Sin(k * 0.2);
                        double ax = me.Ax * cos - me.Ay * sin, ay = me.Ay * cos + me.Ax * sin;
                        Spawn(Kind.Icicle, me.X + ax * 9, me.Y + ay * 9, me.Z + 5, ax * 7, ay * 7, 0, i, me.Force);
                    }
                    break;
                case Act.Bolt:
                    // Chain Lightning: fast semi-homing storm bolt.
                    Spawn(Kind.ChainBolt, me.X + me.Ax * 10, me.Y + me.Ay * 10, me.Z + 5, me.Ax * 7.8, me.Ay * 7.8, 0, i, me.Force);
                    Emit(Ev.ChainArc, me.X + me.Ax * 10, me.Y + me.Ay * 10, me.Z + 5, me.X + me.Ax * 26, me.Y + me.Ay * 26, me.Z + 5, i);
                    break;
                case Act.Meteor:
                    // Meteor Swarm: 1st meteor right away, then 5 more over 3 seconds (90 ticks).
                    Spawn(Kind.Meteor, ClampX(foe.X + foe.Vx * 6), ClampY(foe.Y + foe.Vy * 6), 0, 0, 0, 0, i, me.Force);
                    me.SwarmLeft = 5;
                    me.SwarmTicks = 15;
                    me.SwarmForce = me.Force;
                    break;
                case Act.Wall:
                    Raise(i);
                    break;
                case Act.Gravity:
                    // Gravity Well: localized black hole lasting 3.5s, pulling enemy, shots & crates, then imploding.
                    double gx = ClampX(foe.X * 0.75 + me.X * 0.25), gy = ClampY(foe.Y * 0.75 + me.Y * 0.25);
                    SpawnZone(ZoneKind.Gravity, gx, gy, 68, GravityLife, i, me.Force);
                    Emit(Ev.VoidWell, gx, gy, 0, 68, 0, 0, i);
                    me.Show(Move.Gravity);
                    break;
                case Act.Clones:
                    SpawnClones(i);
                    break;
                case Act.Chronos:
                    // Chronos Bubble: 4s time-slow dome slowing opponent & their shots by 60%.
                    double cx = ClampX(me.X + me.Ax * 28), cy = ClampY(me.Y + me.Ay * 28);
                    SpawnZone(ZoneKind.Chronos, cx, cy, 56, ChronosLife, i, me.Force);
                    Emit(Ev.Chronos, cx, cy, 0, 56, 0, 0, i);
                    me.Show(Move.Chronos);
                    break;
                case Act.Prism:
                    // Reflector Prism: 2s geometric shield reflecting enemy projectiles & bombs at 1.5x speed & dmg.
                    me.PrismTicks = PrismLife;
                    me.PrismFlash = 6;
                    Emit(Ev.Reflect, me.X, me.Y, me.Z + 5, 0, 0, 0, i);
                    me.Show(Move.Prism);
                    break;
                case Act.Gust:
                    Emit(Ev.Gust, me.X, me.Y, me.Z + 4, me.Ax, me.Ay, 0, i);
                    // Shots are blown back at whoever sent them.
                    for (int k = 0; k < Shots.Length; k++)
                    {
                        Shot s = Shots[k];
                        if (s.Kind == Kind.None || s.Kind >= Kind.Mark || s.Owner == i || Far(s.X - me.X, s.Y - me.Y) > 55) continue;
                        Shots[k].Owner = i;
                        Shots[k].Vx = -s.Vx;
                        Shots[k].Vy = -s.Vy;
                        Shots[k].Age = 0;
                    }
                    if (Far(foe.X - me.X, foe.Y - me.Y) > 50 || WallBetween(me.X, me.Y, foe.X, foe.Y) >= 0) break;
                    if (!Hurt(1 - i, 0.5 * me.Force, me.Ax, me.Ay, false, Move.Gust)) break;
                    foe.Vx = me.Ax * 5;
                    foe.Vy = me.Ay * 5;
                    break;
            }
        }

        // ---- what moves by itself -------------------------------------------

        void MoveZones()
        {
            for (int k = 0; k < Zones.Length; k++)
            {
                Zone z = Zones[k];
                if (z.Kind == ZoneKind.None) continue;
                z.Age++;
                if (z.Kind == ZoneKind.Gravity)
                {
                    // Pull opponent toward vortex center.
                    Crab foe = Crabs[1 - z.Owner];
                    if (foe.Act < Act.Enter)
                    {
                        double dx = z.X - foe.X, dy = z.Y - foe.Y, far = Far(dx, dy);
                        if (far > 4 && far < z.Radius)
                        {
                            double pull = (1 - far / z.Radius) * (foe.Act == Act.Dash ? 0.5 : 1.55);
                            foe.X = ClampX(foe.X + dx / far * pull);
                            foe.Y = ClampY(foe.Y + dy / far * pull);
                            if (foe.Z > 0) foe.Vz -= 0.14;
                        }
                    }
                    // Pull nearby projectiles & bombs into the gravity well.
                    for (int s = 0; s < Shots.Length; s++)
                    {
                        if (Shots[s].Kind == Kind.None || Shots[s].Kind >= Kind.Mark) continue;
                        double dx = z.X - Shots[s].X, dy = z.Y - Shots[s].Y, far = Far(dx, dy);
                        if (far > 3 && far < z.Radius)
                        {
                            double pull = 0.65 * (1 - far / z.Radius);
                            Shots[s].Vx += dx / far * pull;
                            Shots[s].Vy += dy / far * pull;
                        }
                    }
                    // Pull parachute weapon drop toward the well!
                    if (Item != Gear.Spear)
                    {
                        double dx = z.X - ItemX, dy = z.Y - ItemY, far = Far(dx, dy);
                        if (far > 3 && far < z.Radius * 1.15)
                        {
                            double pull = 1.1 * (1 - far / (z.Radius * 1.15));
                            ItemX = ClampX(ItemX + dx / far * pull);
                            ItemY = ClampY(ItemY + dy / far * pull);
                        }
                    }
                    if (z.Age >= z.Life)
                    {
                        z.Kind = ZoneKind.None;
                        Zones[k] = z;
                        Emit(Ev.VoidBoom, z.X, z.Y, 0, 30, z.Force, 0, z.Owner);
                        Explode(z.X, z.Y, 0, 30, 3.0 * z.Force, z.Owner, Move.Gravity);
                        continue;
                    }
                }
                else if (z.Kind == ZoneKind.Burn)
                {
                    if (z.Age % 15 == 0)
                    {
                        for (int i = 0; i < 2; i++)
                        {
                            Crab c = Crabs[i];
                            if (c.Z < 10 && Far(c.X - z.X, c.Y - z.Y) < z.Radius)
                                BurnTick(i, i == z.Owner ? 0.12 : 0.35, z.Owner);
                        }
                    }
                    if (z.Age >= z.Life) { z.Kind = ZoneKind.None; Zones[k] = z; continue; }
                }
                else if (z.Kind == ZoneKind.Chronos)
                {
                    if (z.Age >= z.Life) { z.Kind = ZoneKind.None; Zones[k] = z; continue; }
                }
                Zones[k] = z;
            }
        }

        void MoveDecoys()
        {
            for (int k = 0; k < Decoys.Length; k++)
            {
                Decoy d = Decoys[k];
                if (!d.Alive) continue;
                d.Age++;
                if (d.Age >= d.Life) { PopDecoy(k); continue; }
                Crab foe = Crabs[1 - d.Owner];
                double dx = foe.X - d.X, dy = foe.Y - d.Y, far = Math.Max(1, Far(dx, dy));
                if (d.Age % 18 == 0)
                {
                    // Erratic flight orbiting around the fight.
                    double ang = Math.Atan2(dy, dx) + (Rnd() - 0.5) * 2.4;
                    d.Vx = Math.Cos(ang) * 2.6;
                    d.Vy = Math.Sin(ang) * 2.2;
                }
                d.X = ClampX(d.X + d.Vx);
                d.Y = ClampY(d.Y + d.Vy);
                if (d.X <= 9 || d.X >= W - 9) d.Vx = -d.Vx;
                if (d.Y <= 4 || d.Y >= H - 17) d.Vy = -d.Vy;
                d.Face = dx >= 0 ? 1 : -1;
                if (--d.ShootWait <= 0 && far < 170)
                {
                    d.ShootWait = 34 + (int)(Rnd() * 18);
                    Spawn(Kind.Decoy, d.X + dx / far * 8, d.Y + dy / far * 8, d.Z + 5, dx / far * 6.5, dy / far * 6.5, 0, d.Owner, 1);
                }
                Decoys[k] = d;
            }
        }

        void MoveShots()
        {
            for (int k = 0; k < Shots.Length; k++)
            {
                Shot s = Shots[k];
                if (s.Kind == Kind.None) continue;
                s.Age++;
                int i = 1 - s.Owner;
                Crab foe = Crabs[i];
                bool canHit = foe.Act < Act.Enter && foe.Act != Act.Dash && foe.Safe <= 0;
                if (s.Kind >= Kind.Mark)
                {
                    bool isBolt = s.Kind == Kind.Mark, isNow = s.Age == (isBolt ? 19 : 28);
                    if (isNow) s.Kind = Kind.None;
                    Shots[k] = s;
                    if (!isNow) continue;
                    if (!isBolt)
                    {
                        Explode(s.X, s.Y, 0, 24, 3.2 * s.Force, s.Owner, Move.Meteor);
                        SpawnZone(ZoneKind.Burn, s.X, s.Y, 18, BurnLife, s.Owner, s.Force);
                        continue;
                    }
                    Emit(Ev.Bolt, s.X, s.Y, 0, 0, 0, 0, s.Owner);
                    double dx = foe.X - s.X, dy = foe.Y - s.Y, far = Far(dx, dy);
                    if (far < 13) Hurt(i, 2.4 * s.Force, far > 0.5 ? dx / far : 1, far > 0.5 ? dy / far : 0, true, Move.Bolt);
                    continue;
                }
                // Semi-homing steering for Chain Lightning.
                if (s.Kind == Kind.ChainBolt && foe.Act < Act.Enter)
                {
                    double tx = foe.X - s.X, ty = foe.Y - s.Y, tf = Math.Max(1, Far(tx, ty));
                    double sp = Math.Max(4, Far(s.Vx, s.Vy));
                    s.Vx = s.Vx * 0.86 + (tx / tf) * sp * 0.14;
                    s.Vy = s.Vy * 0.86 + (ty / tf) * sp * 0.14;
                }
                // Chronos Bubble slows enemy projectiles by 50%.
                double timeScale = InsideChronos(s.X, s.Y, s.Owner) ? 0.5 : 1.0;
                double oldX = s.X, oldY = s.Y;
                s.X += s.Vx * timeScale;
                s.Y += s.Vy * timeScale;
                if (s.Kind == Kind.Arrow) s.Vz -= 0.06 * timeScale;
                if (s.Kind == Kind.Bomb) s.Vz -= 0.16 * timeScale;
                s.Z += s.Vz * timeScale;

                // Reflector Prism: reflects enemy projectiles & bombs back at 1.35x speed and damage!
                if (foe.PrismTicks > 0 && foe.Act < Act.Enter && Far(s.X - foe.X, s.Y - foe.Y) < 15 && Math.Abs(s.Z - foe.Z - 4) < 13)
                {
                    Crab caster = Crabs[s.Owner];
                    double rdx = caster.X - s.X, rdy = caster.Y - s.Y, rfar = Math.Max(1, Far(rdx, rdy));
                    double sp = Math.Max(5.5, Far(s.Vx, s.Vy)) * 1.35;
                    s.Owner = i;
                    s.Vx = rdx / rfar * sp;
                    s.Vy = rdy / rfar * sp;
                    if (s.Kind == Kind.Bomb) s.Vz = Math.Max(1.6, Math.Abs(s.Vz));
                    s.Force = Math.Min(2.7, s.Force * 1.35);
                    s.Age = 0;
                    foe.PrismFlash = 10;
                    foe.Show(Move.Prism);
                    Emit(Ev.Reflect, foe.X, foe.Y, foe.Z + 5, s.Vx, s.Vy, 0, i);
                    Shots[k] = s;
                    continue;
                }

                // Decoys intercept enemy non-bomb shots and shatter in 1 hit!
                if (s.Kind != Kind.Bomb)
                {
                    bool hitDecoy = false;
                    for (int d = 0; d < Decoys.Length; d++)
                    {
                        if (!Decoys[d].Alive || Decoys[d].Owner == s.Owner) continue;
                        if (Far(s.X - Decoys[d].X, s.Y - Decoys[d].Y) < 9 && Math.Abs(s.Z - Decoys[d].Z - 4) < 9)
                        {
                            PopDecoy(d);
                            if (s.Kind == Kind.ChainBolt) ChainArcFrom(s.X, s.Y, s.Owner, s.Force);
                            hitDecoy = true;
                            break;
                        }
                    }
                    if (hitDecoy) { s.Kind = Kind.None; Shots[k] = s; continue; }
                }

                bool isOut = s.X < 1 || s.X > W - 1 || s.Y < 1 || s.Y > H - 1;
                int wall = s.Z < 13 ? WallBetween(oldX, oldY, s.X, s.Y) : -1;
                if (s.Kind == Kind.Bomb)
                {
                    if (s.Z < 1)
                    {
                        s.Z = 1;
                        s.Vz = Math.Abs(s.Vz) > 0.8 ? Math.Abs(s.Vz) * 0.4 : 0;
                        s.Vx *= 0.45;
                        s.Vy *= 0.45;
                    }
                    if (isOut || wall >= 0) { s.X = oldX; s.Y = oldY; s.Vx *= -0.4; s.Vy *= -0.4; }
                    // It goes off when its fuse runs out, or on whoever it hits.
                    bool isNow = s.Age > 40 || (s.Age > 3 && canHit && Far(s.X - foe.X, s.Y - foe.Y) < 10 && Math.Abs(s.Z - foe.Z - 4) < 10);
                    if (isNow) s.Kind = Kind.None;
                    Shots[k] = s;
                    // Delayed explosive bomb: highest weapon burst (4.5).
                    if (isNow) Explode(s.X, s.Y, s.Z, 25, 4.5 * s.Force, s.Owner, Move.Bomb);
                    continue;
                }
                // Three looks a tick, so that nothing fast skips over a crab.
                bool isHit = false;
                for (int look = 1; look <= 3 && !isHit && canHit; look++)
                {
                    double x = oldX + (s.X - oldX) * look / 3, y = oldY + (s.Y - oldY) * look / 3;
                    isHit = Math.Abs(x - foe.X) < 7 && Math.Abs(y - foe.Y) < 6 && Math.Abs(s.Z - foe.Z - 4) < 7;
                }
                Kind kind = s.Kind;
                bool isSpent = isHit || isOut || wall >= 0 || s.Z <= 0 || s.Age > 70;
                if (isSpent) s.Kind = Kind.None;
                Shots[k] = s;
                if (!isSpent) continue;
                double speed = Math.Max(0.01, Far(s.Vx, s.Vy)), px = s.Vx / speed, py = s.Vy / speed;
                if (kind == Kind.Fireball) Explode(s.X, s.Y, s.Z, 14, 2.3 * s.Force, s.Owner, Move.Fire);
                else if (kind == Kind.ChainBolt)
                {
                    if (isHit)
                    {
                        Emit(Ev.ChainArc, Crabs[s.Owner].X, Crabs[s.Owner].Y, 5, foe.X, foe.Y, foe.Z + 5, s.Owner);
                        bool hitFull = Hurt(i, 2.4 * s.Force, px, py, false, Move.Bolt);
                        ChainArcFrom(foe.X, foe.Y, s.Owner, s.Force);
                        if (hitFull && foe.Hp > 0 && foe.Act == Act.Hurt && foe.ShockSafe <= 0)
                        {
                            foe.Begin(Act.Shock);
                            foe.ShockSafe = 120;
                            Emit(Ev.Shock, foe.X, foe.Y, foe.Z + 4, 0, 0, 0, i);
                        }
                    }
                    else
                    {
                        if (wall >= 0) HitWall(wall, 1.8);
                        ChainArcFrom(s.X, s.Y, s.Owner, s.Force);
                    }
                }
                else if (wall >= 0) HitWall(wall, kind == Kind.Arrow ? 2 : 1);
                else if (!isHit) Emit(Ev.Fizzle, s.X, s.Y, Math.Max(0, s.Z), (int)kind, s.Vx, s.Vy, s.Owner);
                else if (kind == Kind.Bullet) Hurt(i, 0.85 * s.Force, px, py, false, Move.Gun);
                else if (kind == Kind.Arrow) Hurt(i, 2.5 * s.Force, px, py, false, Move.Bow);
                else if (kind == Kind.Decoy) Hurt(i, 0.35 * s.Force, px, py, false, Move.Clones);
                else if (Hurt(i, 0.9 * s.Force, px, py, false, Move.Ice) && foe.Act == Act.Hurt && foe.IceSafe <= 0)
                {
                    foe.Begin(Act.Frozen);
                    foe.IceSafe = 170; // set now, so that a blow that frees it leaves it safe as well
                    foe.Vx = foe.Vy = foe.Vz = 0;
                    Emit(Ev.Freeze, foe.X, foe.Y, foe.Z, 0, 0, 0, i);
                }
            }
        }

        void MoveItem()
        {
            if (Item == Gear.Spear)
            {
                if (--NextDrop > 0 || Winner >= 0) return;
                Item = Drops[(int)(Rnd() * Drops.Length)];
                ItemX = 25 + Rnd() * (W - 50);
                ItemY = 12 + Rnd() * (H - 40);
                ItemZ = 70;
                ItemT = 0;
                NextDrop = 60 + (int)(Rnd() * 90);
                return;
            }
            ItemT++;
            if (ItemZ > 0)
            {
                ItemZ = Math.Max(0, ItemZ - 1.3);
                if (ItemZ <= 0) { ItemT = 0; Emit(Ev.Landed, ItemX, ItemY, 0, 0, 0, 0, -1); }
            }
            else if (ItemT > 420) { Item = Gear.Spear; return; }
            // The first one there keeps it.
            int best = -1;
            double near = 11;
            for (int i = 0; i < 2; i++)
            {
                Crab c = Crabs[i];
                double far = Far(c.X - ItemX, c.Y - ItemY);
                bool canGrab = c.Act < Act.Enter && c.Act != Act.Hurt && c.Act != Act.Frozen && c.Act != Act.Shock && c.Act != Act.Heal;
                if (canGrab && far < near && Math.Abs(c.Z - ItemZ) < 11) { best = i; near = far; }
            }
            if (best < 0) return;
            Crabs[best].Gear = Item;
            Crabs[best].Uses = UsesOf[(int)Item];
            Crabs[best].Show(Move.Grab);
            Emit(Ev.Grab, ItemX, ItemY, 5, (int)Item, 0, 0, best);
            Item = Gear.Spear;
        }

        // Moves, falls and lands. Also used by the app's cutscenes.
        public void MoveBody(int i)
        {
            Crab me = Crabs[i];
            double oldX = me.X, oldY = me.Y;
            double speedScale = me.Slowed && me.Act < Act.Enter ? 0.5 : 1.0;
            if (me.Act == Act.Ko && me.Down) Slow(me, 0.85);
            me.X = ClampX(me.X + me.Vx * speedScale);
            me.Y = ClampY(me.Y + me.Vy * speedScale);
            if (me.Z < 11 && me.Act < Act.Enter) KeepOff(me, oldX, oldY);
            if (me.Down && me.Vz <= 0) { me.Z = me.Vz = 0; return; }
            me.Vz -= Gravity * speedScale;
            me.Z += me.Vz * speedScale;
            if (me.Z > 0) return;
            double speed = -me.Vz;
            me.Z = me.Vz = 0;
            if (me.Act != Act.Enter && (me.Act != Act.Free || speed < 3)) return;
            Emit(Ev.Slam, me.X, me.Y, 0, 1, speed, 0, i);
            slammed[i] = me.Act == Act.Free;
            me.Begin(Act.Land);
            me.Vx = me.Vy = 0;
        }

        // Ice walls turn a crab aside; they are never walked through.
        void KeepOff(Crab me, double oldX, double oldY)
        {
            for (int k = 0; k < Walls.Length; k++)
            {
                if (Walls[k].Hp <= 0) continue;
                double a0, o0, a1, o1, nx, ny;
                Beside(ref Walls[k], oldX, oldY, out a0, out o0, out nx, out ny);
                Beside(ref Walls[k], me.X, me.Y, out a1, out o1, out nx, out ny);
                if (a1 < -0.15 || a1 > 1.15 || (o0 * o1 > 0 && Math.Abs(o1) >= WallThick)) continue;
                double to = (o0 >= 0 ? 1 : -1) * WallThick;
                me.X = ClampX(me.X + nx * (to - o1));
                me.Y = ClampY(me.Y + ny * (to - o1));
            }
        }

        public void Step(int on0, int side0, Do do0, int on1, int side1, Do do1, bool isFresh)
        {
            Tick++;
            for (int i = 0; i < 2; i++)
            {
                Crab me = Crabs[i];
                me.Slowed = me.Act < Act.Enter && InsideChronos(me.X, me.Y, i);
                // Chronos Bubble slows opponent animation ticks by 50% (advances every other tick).
                bool advanceAnim = !me.Slowed || (++me.SlowPhase % 2 == 1);
                if (advanceAnim) me.T++;
                if (me.Act != Act.Heal) me.Mana = Math.Min(ManaMax, me.Mana + 0.34);
                if (me.DashWait > 0) me.DashWait--;
                if (me.GuardWait > 0) me.GuardWait--;
                if (me.CastWait > 0) me.CastWait--;
                if (me.HealWait > 0) me.HealWait--;
                if (me.Safe > 0) me.Safe--;
                if (me.IceSafe > 0) me.IceSafe--;
                if (me.ShockSafe > 0) me.ShockSafe--;
                if (me.PrismTicks > 0) me.PrismTicks--;
                if (me.PrismFlash > 0) me.PrismFlash--;
                // Meteor Swarm barrage: drops remaining 5 meteors across a wide area over 3 seconds.
                if (me.SwarmLeft > 0 && Winner < 0 && --me.SwarmTicks <= 0)
                {
                    Crab foe = Crabs[1 - i];
                    double mx = ClampX(foe.X + (Rnd() - 0.5) * 95), my = ClampY(foe.Y + (Rnd() - 0.5) * 65);
                    Spawn(Kind.Meteor, mx, my, 0, 0, 0, 0, i, me.SwarmForce);
                    me.SwarmLeft--;
                    me.SwarmTicks = 15;
                }
                for (int k = 0; k < me.Fresh.Length; k++)
                {
                    me.Fresh[k] = Math.Min(1, me.Fresh[k] + 0.006);
                    if (me.SpellWait[k] > 0) me.SpellWait[k]--;
                }
            }
            for (int k = 0; k < Walls.Length; k++)
                if (Walls[k].Hp > 0 && ++Walls[k].Age > WallLife) HitWall(k, 99);

            // Who goes first changes every tick, so neither side is favored.
            for (int k = 0; k < 2; k++)
            {
                int i = (Tick + k) % 2;
                if (Crabs[i].Act >= Act.Enter) continue;
                if (Crabs[i].Act != Act.Free)
                {
                    if (!Crabs[i].Slowed || Crabs[i].SlowPhase % 2 == 1)
                        Carry(i, i == 0 ? do0 : do1);
                }
                else if (i == 0) Choose(0, on0, side0, do0, isFresh);
                else Choose(1, on1, side1, do1, isFresh);
            }

            slammed[0] = slammed[1] = false;
            for (int i = 0; i < 2; i++) if (Crabs[i].Act <= Act.Ko) MoveBody(i);
            for (int i = 0; i < 2; i++)
            {
                // Feet first onto the ground, it shakes whoever stands close.
                double dx = Crabs[1 - i].X - Crabs[i].X, dy = Crabs[1 - i].Y - Crabs[i].Y, far = Far(dx, dy);
                if (!slammed[i] || far >= 19 || Crabs[1 - i].Z >= 5) continue;
                Hurt(1 - i, 1.2, far > 0.5 ? dx / far : 1, far > 0.5 ? dy / far : 0, false, Move.Stomp);
            }
            Part();
            MoveZones();
            MoveDecoys();
            MoveShots();
            MoveItem();
            if (Tick > SuddenDeath && Winner < 0) Bleed();
        }

        // Two crabs cannot stand in one place.
        void Part()
        {
            Crab a = Crabs[0], b = Crabs[1];
            if (a.Act >= Act.Enter || b.Act >= Act.Enter || a.Act == Act.Dash || b.Act == Act.Dash || Math.Abs(a.Z - b.Z) > 6) return;
            double dx = b.X - a.X, dy = b.Y - a.Y, far = Far(dx / 14, dy / 9);
            if (far >= 1) return;
            if (far < 0.05) { dx = 1; dy = 0; far = 0.07; }
            double more = (1 / far - 1) / 2;
            a.X = ClampX(a.X - dx * more);
            a.Y = ClampY(a.Y - dy * more);
            b.X = ClampX(b.X + dx * more);
            b.Y = ClampY(b.Y + dy * more);
        }

        void Bleed()
        {
            Crab a = Crabs[0], b = Crabs[1];
            a.Hp -= 0.03;
            b.Hp -= 0.03;
            if (Math.Min(a.Hp, b.Hp) > 0) return;
            int loser = a.Hp < b.Hp || (a.Hp == b.Hp && Rnd() < 0.5) ? 0 : 1;
            Crabs[loser].Hp = 0;
            Crabs[1 - loser].Hp = Math.Max(0.1, Crabs[1 - loser].Hp);
            Crabs[loser].Begin(Act.Ko);
            Winner = 1 - loser;
        }
    }
}
