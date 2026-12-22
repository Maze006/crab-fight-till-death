// The crabs' brains, and how they learn.
//
// Each crab has its own small neural network. It learns by evolution
// strategies: many slightly changed copies of a brain fight simulated rounds,
// and the brain moves toward the changes that won. Its rivals are the other
// crab's brain as it is now, older versions of it, and a plain scripted
// fighter. All of it runs on this computer; nothing is sent anywhere.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace CrabFight
{
    // What a crab means to do until it thinks again: move on toward the other
    // (or away), around it one way or the other, and one thing besides.
    public struct Plan
    {
        public int On, Side;
        public Do What;
        public Plan(int on, int side, Do what) { On = on; Side = side; What = what; }
    }

    public static class Brain
    {
        public const int Inputs = 84, Hidden = 48, Ways = 3, Dos = 18, Outputs = 2 * Ways + Dos;
        public const int Size = Inputs * Hidden + Hidden * Outputs + Outputs;

        static float Lim(double v) { return (float)Math.Max(-1, Math.Min(1, v)); }
        static float Is(bool v) { return v ? 1 : 0; }

        // The room between a crab and the edge of the screen, one way.
        static double Room(Fight f, Crab c, double ax, double ay)
        {
            double x = ax > 0.01 ? (f.W - c.X) / ax : ax < -0.01 ? c.X / -ax : 999;
            double y = ay > 0.01 ? (f.H - c.Y) / ay : ay < -0.01 ? c.Y / -ay : 999;
            return Math.Min(1, Math.Min(x, y) / 100);
        }

        // What crab i knows, all of it told as seen from where it stands facing
        // the other: how far on toward it, and how far to the side.
        public static void See(Fight f, int i, float[] o)
        {
            Array.Clear(o, 0, Inputs);
            Crab me = f.Crabs[i], foe = f.Crabs[1 - i];
            double dx = foe.X - me.X, dy = foe.Y - me.Y, far = Math.Max(0.5, Fight.Far(dx, dy)), ax = dx / far, ay = dy / far;
            int n = 0;
            o[n++] = 1;
            o[n++] = (float)(me.Hp / Fight.HpMax);
            o[n++] = (float)(foe.Hp / Fight.HpMax);
            o[n++] = (float)(me.Mana / 100);
            o[n++] = (float)(foe.Mana / 100);
            o[n++] = (float)(far / 150);
            o[n++] = Is(far < 23);
            o[n++] = Is(far < 29);
            o[n++] = (float)Math.Max(0, 1 - far / 60);
            o[n++] = Is(Math.Abs(foe.Z - me.Z) < 10);
            o[n++] = Is(me.Down);
            o[n++] = Is(foe.Down);
            o[n++] = (float)(me.Vz / 3);
            o[n++] = (float)(foe.Vz / 3);
            o[n++] = (float)((foe.Vx * ax + foe.Vy * ay) / 3);
            o[n++] = (float)((foe.Vy * ax - foe.Vx * ay) / 3);
            o[n++] = (float)Room(f, me, -ax, -ay);
            o[n++] = (float)Room(f, me, -ay, ax);
            o[n++] = (float)Room(f, me, ay, -ax);
            o[n++] = me.DashWait / 45f;
            o[n++] = me.GuardWait / 24f;
            o[n++] = me.CastWait / 30f;
            o[n++] = Is(me.HealWait <= 0 && me.Hp <= Fight.HpMax - 3 && me.Mana >= Fight.CostHeal);
            o[n++] = Is(foe.Safe > 0);
            o[n++] = Is(me.Chain);
            Act act = foe.Act;
            o[n++] = Is(act >= Act.Rise && act <= Act.Thrust);
            o[n++] = Is(act == Act.Guard);
            o[n++] = Is(act == Act.Hurt || act == Act.Land);
            o[n++] = Is(act == Act.Frozen || act == Act.Shock);
            o[n++] = Is(act == Act.Shoot || act == Act.Bow || act == Act.Lob);
            o[n++] = Is(act == Act.Smash);
            o[n++] = Is(act >= Act.Fire && act <= Act.Prism);
            o[n++] = Is(act == Act.Heal);
            o[n++] = Is(me.Act == Act.Guard);
            o[n + (int)me.Gear] = 1;
            n += 6;
            o[n + (int)foe.Gear] = 1;
            n += 6;
            if (f.Item != Gear.Spear)
            {
                double ix = f.ItemX - me.X, iy = f.ItemY - me.Y, way = Math.Max(1, Fight.Far(ix, iy));
                o[n] = 1;
                o[n + 1] = (float)((ix * ax + iy * ay) / way);
                o[n + 2] = (float)((iy * ax - ix * ay) / way);
                o[n + 3] = Lim(way / 100);
                o[n + 4] = Is(way < Fight.Far(f.ItemX - foe.X, f.ItemY - foe.Y));
            }
            n += 5;
            // The nearest thing flying at it, the nearest bomb, and what is about to fall on it.
            double near = 90, bomb = 45;
            foreach (Shot k in f.Shots)
            {
                if (k.Kind == Kind.None) continue;
                double rx = k.X - me.X, ry = k.Y - me.Y, gap = Fight.Far(rx, ry), on = rx * ax + ry * ay, side = ry * ax - rx * ay;
                if (k.Kind == Kind.Bomb)
                {
                    if (gap >= bomb) continue;
                    bomb = gap;
                    o[n + 5] = (float)(1 - gap / 45);
                    o[n + 6] = (float)(on / 45);
                    o[n + 7] = (float)(side / 45);
                    o[n + 8] = k.Age / 40f;
                }
                else if (k.Owner == i) continue;
                else if (k.Kind >= Kind.Mark)
                {
                    if (gap >= 34) continue;
                    o[n + 9] = 1;
                    o[n + 10] = (float)(on / 34);
                    o[n + 11] = (float)(side / 34);
                    o[n + 12] = k.Age / 28f;
                }
                else if (gap < near && rx * k.Vx + ry * k.Vy < 0)
                {
                    near = gap;
                    double speed = Math.Max(0.01, Fight.Far(k.Vx, k.Vy));
                    o[n] = 1;
                    o[n + 1] = (float)(1 - gap / 90);
                    o[n + 2] = Lim((rx * k.Vy - ry * k.Vx) / speed / 15); // to which side it will pass
                    o[n + 3] = Is(k.Kind == Kind.Icicle);
                    o[n + 4] = Is(k.Kind == Kind.Bullet);
                }
            }
            n += 13;
            o[n++] = Is(f.WallBetween(me.X, me.Y, foe.X, foe.Y) >= 0);
            o[n++] = Is(f.Tick > Fight.SuddenDeath);
            o[n++] = (float)me.Fresh[(int)Move.Slash];
            o[n++] = (float)me.Fresh[(int)HeavyOf(me)];
            o[n++] = (float)me.Fresh[(int)Move.Fire];
            o[n++] = (float)me.Fresh[(int)Move.Ice];
            o[n++] = (float)me.Fresh[(int)Move.Bolt];
            o[n++] = (float)me.Fresh[(int)Move.Meteor];
            o[n++] = (float)me.Fresh[(int)Move.Gust];
            o[n++] = Is(me.IceSafe > 0);
            // Magic awareness: Prism, Chronos, Gravity Well, Burning craters, Mirror Clones, and spell cooldowns.
            bool inGravity = false, inBurn = false, foeClones = false;
            foreach (Zone z in f.Zones)
            {
                if (z.Kind == ZoneKind.Gravity && z.Owner != i && Fight.Far(me.X - z.X, me.Y - z.Y) < z.Radius) inGravity = true;
                else if (z.Kind == ZoneKind.Burn && Fight.Far(me.X - z.X, me.Y - z.Y) < z.Radius + 6) inBurn = true;
            }
            foreach (Decoy d in f.Decoys) if (d.Alive && d.Owner != i) { foeClones = true; break; }
            o[n++] = Is(me.PrismTicks > 0);
            o[n++] = Is(foe.PrismTicks > 0);
            o[n++] = Is(me.Slowed);
            o[n++] = Is(foe.Slowed);
            o[n++] = Is(inGravity);
            o[n++] = Is(inBurn);
            o[n++] = Is(foeClones);
            o[n++] = Is(me.SpellWait[(int)Move.Blink] <= 0 && me.Mana >= Fight.CostBlink);
            o[n++] = Is(me.SpellWait[(int)Move.Prism] <= 0 && me.Mana >= Fight.CostPrism);
            o[n++] = Is((me.SpellWait[(int)Move.Gravity] <= 0 && me.Mana >= Fight.CostGravity)
                || (me.SpellWait[(int)Move.Chronos] <= 0 && me.Mana >= Fight.CostChronos)
                || (me.SpellWait[(int)Move.Meteor] <= 0 && me.Mana >= Fight.CostMeteor));
            if (n != Inputs) throw new InvalidOperationException("the crabs know " + n + " things, not " + Inputs);
        }

        static Move HeavyOf(Crab c)
        {
            return c.Gear == Gear.Gun ? Move.Gun : c.Gear == Gear.Hammer ? Move.Smash : c.Gear == Gear.Bow ? Move.Bow
                : c.Gear == Gear.Bomb ? Move.Bomb : Move.Thrust;
        }

        // Maps an attack or spell choice to its Move, or -1 for movement/defense/heal.
        public static int MoveOfDo(Crab c, Do what)
        {
            switch (what)
            {
                case Do.Light: return (int)Move.Slash;
                case Do.Heavy: return (int)HeavyOf(c);
                case Do.Fire: return (int)Move.Fire;
                case Do.Ice: return (int)Move.Ice;
                case Do.Bolt: return (int)Move.Bolt;
                case Do.Blink: return (int)Move.Blink;
                case Do.Wall: return (int)Move.Wall;
                case Do.Meteor: return (int)Move.Meteor;
                case Do.Gust: return (int)Move.Gust;
                case Do.Gravity: return (int)Move.Gravity;
                case Do.Clones: return (int)Move.Clones;
                case Do.Chronos: return (int)Move.Chronos;
                case Do.Prism: return (int)Move.Prism;
                default: return -1;
            }
        }

        // True when crab i can actually use this attack or spell right now.
        public static bool CanDo(Fight f, int i, Do what)
        {
            Crab me = f.Crabs[i], foe = f.Crabs[1 - i];
            double far = Fight.Far(foe.X - me.X, foe.Y - me.Y);
            switch (what)
            {
                case Do.Light: return far < 32;
                case Do.Heavy:
                    if (me.Gear == Gear.Gun || me.Gear == Gear.Bow) return far > 14 && far < 200;
                    if (me.Gear == Gear.Bomb) return far > 20 && far < 140;
                    return far < 34;
                case Do.Fire: return me.CastWait <= 0 && me.SpellWait[(int)Move.Fire] <= 0 && me.Mana >= Fight.CostFire && far > 14 && far < 150;
                case Do.Ice: return me.CastWait <= 0 && me.SpellWait[(int)Move.Ice] <= 0 && me.Mana >= Fight.CostIce && far > 14 && far < 140;
                case Do.Bolt: return me.CastWait <= 0 && me.SpellWait[(int)Move.Bolt] <= 0 && me.Mana >= Fight.CostBolt;
                case Do.Blink: return me.CastWait <= 0 && me.SpellWait[(int)Move.Blink] <= 0 && me.Mana >= Fight.CostBlink && far > 22;
                case Do.Wall: return me.CastWait <= 0 && me.SpellWait[(int)Move.Wall] <= 0 && me.Mana >= Fight.CostWall && far > 30;
                case Do.Meteor: return me.CastWait <= 0 && me.SpellWait[(int)Move.Meteor] <= 0 && me.Mana >= Fight.CostMeteor;
                case Do.Gust: return me.CastWait <= 0 && me.SpellWait[(int)Move.Gust] <= 0 && me.Mana >= Fight.CostGust && far < 65;
                case Do.Gravity: return me.CastWait <= 0 && me.SpellWait[(int)Move.Gravity] <= 0 && me.Mana >= Fight.CostGravity && far < 160;
                case Do.Clones: return me.CastWait <= 0 && me.SpellWait[(int)Move.Clones] <= 0 && me.Mana >= Fight.CostClones;
                case Do.Chronos: return me.CastWait <= 0 && me.SpellWait[(int)Move.Chronos] <= 0 && me.Mana >= Fight.CostChronos && far < 120;
                case Do.Prism: return me.CastWait <= 0 && me.SpellWait[(int)Move.Prism] <= 0 && me.Mana >= Fight.CostPrism && me.PrismTicks <= 0;
                default: return false;
            }
        }

        // One choice out of o[lo..hi); `heat` is how readily it strays from the best.
        static int Pick(float[] o, int lo, int hi, double heat, Fight f)
        {
            int best = lo;
            double top = double.MinValue;
            for (int k = lo; k < hi; k++)
            {
                double v = o[k] - heat * Math.Log(-Math.Log(f.Rnd() * 0.999998 + 1e-6));
                if (v > top) { top = v; best = k; }
            }
            return best - lo;
        }

        // The network: 74 facts in, 32 neurons, where to go and what to do out.
        public static Plan Think(float[] w, Mind m, Fight f, int i, double heat)
        {
            int at = 0;
            for (int j = 0; j < Hidden; j++)
            {
                float total = 0;
                for (int k = 0; k < Inputs; k++) total += w[at++] * m.See[k];
                m.Hidden[j] = (float)Math.Tanh(total);
            }
            for (int j = 0; j < Outputs; j++)
            {
                float total = 0;
                for (int k = 0; k < Hidden; k++) total += w[at++] * m.Hidden[k];
                m.Out[j] = total;
            }
            for (int j = 0; j < Outputs; j++) m.Out[j] += w[at++];
            Crab me = f.Crabs[i];
            if (me.Act == Act.Free)
            {
                // Block spamming (3+ repeats), while allowing a tactical 2nd use when clearly best.
                // Also steer away from spells currently on cooldown so think ticks aren't wasted.
                for (int d = 0; d < Dos; d++)
                {
                    int mv = MoveOfDo(me, (Do)d);
                    if (mv < 0) continue;
                    if (me.SpellWait[mv] > 0) m.Out[2 * Ways + d] -= 4.5f;
                    if (mv == me.LastMove) m.Out[2 * Ways + d] -= me.Streak >= 2 ? 3.4f + 1.5f * me.Streak : 1.0f;
                    else if (mv == me.PrevMove) m.Out[2 * Ways + d] -= 0.4f;
                }
            }
            return new Plan(Pick(m.Out, 0, Ways, heat, f) - 1, Pick(m.Out, Ways, 2 * Ways, heat, f) - 1,
                (Do)Pick(m.Out, 2 * Ways, Outputs, heat, f));
        }

        static Do TryItch(Crab me, Do current, Do candidate)
        {
            int mv = MoveOfDo(me, candidate);
            if (mv >= 0 && (mv == me.LastMove || me.SpellWait[mv] > 0)) return current;
            return candidate;
        }

        // Itchy claws. Both crabs share the full 7-magic arsenal plus weapons,
        // while keeping distinct combat leanings: orange favors fire, meteor swarm,
        // gravity well, phantom blink, guns & bombs; blue favors chronos bubble,
        // reflector prism, chain lightning, mirror clones, ice, walls & gust.
        public static Plan Itch(Fight f, int i, Plan plan)
        {
            Crab me = f.Crabs[i], foe = f.Crabs[1 - i];
            if (me.Act != Act.Free || foe.Act >= Act.Enter) return plan;
            double dx = foe.X - me.X, dy = foe.Y - me.Y, far = Math.Max(0.5, Fight.Far(dx, dy)), r = f.Rnd();
            if (f.Item != Gear.Spear && me.Gear == Gear.Spear && far > 26 && f.Rnd() < 0.7)
            {
                // A weapon lying about is hard to walk past.
                double ix = f.ItemX - me.X, iy = f.ItemY - me.Y, on = (ix * dx + iy * dy) / far, side = (iy * dx - ix * dy) / far;
                if (Fight.Far(ix, iy) < 140)
                {
                    plan.On = on > 4 ? 1 : on < -4 ? -1 : 0;
                    plan.Side = side > 4 ? 1 : side < -4 ? -1 : 0;
                }
            }
            bool isClear = f.WallBetween(me.X, me.Y, foe.X, foe.Y) < 0;
            bool isInReach = me.Gear == Gear.Hammer ? far < 26 : me.Gear == Gear.Bomb ? far > 22 && far < 130 : far > 18 && far < 190 && isClear;
            if (i == 0)
            {
                if (me.Gear != Gear.Spear && me.Gear != Gear.Shield && isInReach && r < 0.14) plan.What = TryItch(me, plan.What, Do.Heavy);
                else if (r >= 0.14 && r < 0.170 && isClear && far > 16 && far < 130 && me.Mana >= Fight.CostFire) plan.What = TryItch(me, plan.What, Do.Fire);
                else if (r >= 0.170 && r < 0.195 && me.Mana >= Fight.CostMeteor) plan.What = TryItch(me, plan.What, Do.Meteor);
                else if (r >= 0.195 && r < 0.220 && far < 150 && me.Mana >= Fight.CostGravity) plan.What = TryItch(me, plan.What, Do.Gravity);
                else if (r >= 0.220 && r < 0.244 && far > 28 && me.Mana >= Fight.CostBlink) plan.What = TryItch(me, plan.What, Do.Blink);
                else if (r >= 0.244 && r < 0.262 && isClear && far > 14 && far < 120 && me.Mana >= Fight.CostIce) plan.What = TryItch(me, plan.What, Do.Ice);
                else if (r >= 0.262 && r < 0.276 && me.Mana >= Fight.CostClones) plan.What = TryItch(me, plan.What, Do.Clones);
                else if (r >= 0.276 && r < 0.288 && me.Mana >= Fight.CostBolt) plan.What = TryItch(me, plan.What, Do.Bolt);
                else if (r >= 0.288 && r < 0.298 && me.PrismTicks <= 0 && me.Mana >= Fight.CostPrism) plan.What = TryItch(me, plan.What, Do.Prism);
                else if (r >= 0.298 && r < 0.308 && far < 110 && me.Mana >= Fight.CostChronos) plan.What = TryItch(me, plan.What, Do.Chronos);
                else if (r >= 0.308 && r < 0.316) plan.What = Do.Jump;
            }
            else
            {
                if (me.Gear != Gear.Spear && me.Gear != Gear.Shield && isInReach && r < 0.12) plan.What = TryItch(me, plan.What, Do.Heavy);
                else if (r >= 0.12 && r < 0.146 && isClear && far > 14 && far < 120 && me.Mana >= Fight.CostIce) plan.What = TryItch(me, plan.What, Do.Ice);
                else if (r >= 0.146 && r < 0.174 && me.Mana >= Fight.CostBolt) plan.What = TryItch(me, plan.What, Do.Bolt);
                else if (r >= 0.174 && r < 0.200 && far < 110 && me.Mana >= Fight.CostChronos) plan.What = TryItch(me, plan.What, Do.Chronos);
                else if (r >= 0.200 && r < 0.224 && me.PrismTicks <= 0 && me.Mana >= Fight.CostPrism) plan.What = TryItch(me, plan.What, Do.Prism);
                else if (r >= 0.224 && r < 0.246 && me.Mana >= Fight.CostClones) plan.What = TryItch(me, plan.What, Do.Clones);
                else if (r >= 0.246 && r < 0.262 && far > 35 && isClear && me.Mana >= Fight.CostWall) plan.What = TryItch(me, plan.What, Do.Wall);
                else if (r >= 0.262 && r < 0.278 && far < 55 && isClear && me.Mana >= Fight.CostGust) plan.What = TryItch(me, plan.What, Do.Gust);
                else if (r >= 0.278 && r < 0.292 && far < 150 && me.Mana >= Fight.CostGravity) plan.What = TryItch(me, plan.What, Do.Gravity);
                else if (r >= 0.292 && r < 0.304 && me.Mana >= Fight.CostMeteor) plan.What = TryItch(me, plan.What, Do.Meteor);
                else if (r >= 0.304 && r < 0.314 && far > 28 && me.Mana >= Fight.CostBlink) plan.What = TryItch(me, plan.What, Do.Blink);
                else if (r >= 0.314 && r < 0.322) plan.What = Do.Jump;
            }
            if (me.Hp > 11 || me.HealWait > 0) return plan;
            // Badly hurt: get clear, put a wall between them, and heal behind it.
            double want = f.Rnd();
            if ((!isClear || far > 70) && me.Mana >= Fight.CostHeal) { if (want < 0.6) plan.What = Do.Heal; }
            else if (far > 32 && me.Mana >= Fight.CostWall + Fight.CostHeal) { if (want < 0.4) plan.What = Do.Wall; }
            else if (want < 0.5)
            {
                plan.On = -1;
                if (want < 0.12 && me.DashWait <= 0) plan.What = Do.Dash;
            }
            return plan;
        }

        // A plain hand-written fighter: something steady to learn from and be measured by.
        public static Plan Script(Fight f, int i)
        {
            Crab me = f.Crabs[i], foe = f.Crabs[1 - i];
            double dx = foe.X - me.X, dy = foe.Y - me.Y, far = Math.Max(0.5, Fight.Far(dx, dy)), r = f.Rnd();
            int round = f.Tick / 40 % 2 == 0 ? 1 : -1;
            bool isSwung = (foe.Act >= Act.Rise && foe.Act <= Act.Thrust && far < 30) || (foe.Act == Act.Smash && far < 34);
            if (isSwung && r < (me.Gear == Gear.Shield ? 0.7 : 0.35)) return new Plan(0, 0, Do.Guard);
            foreach (Shot k in f.Shots)
            {
                if (k.Kind == Kind.None || (k.Owner == i && k.Kind != Kind.Bomb)) continue;
                double rx = k.X - me.X, ry = k.Y - me.Y, gap = Fight.Far(rx, ry);
                if ((k.Kind >= Kind.Mark || k.Kind == Kind.Bomb) && gap < 28) return new Plan(-1, round, r < 0.2 ? Do.Dash : Do.Nothing);
                if (gap < 40 && rx * k.Vx + ry * k.Vy < 0 && r < 0.5) return new Plan(0, round, r < 0.12 ? Do.Guard : r < 0.2 ? Do.Gust : r < 0.3 ? Do.Jump : Do.Nothing);
            }
            if (f.Item != Gear.Spear && me.Gear == Gear.Spear && far > 24)
            {
                double ix = f.ItemX - me.X, iy = f.ItemY - me.Y, on = (ix * dx + iy * dy) / far, side = (iy * dx - ix * dy) / far;
                if (Fight.Far(ix, iy) < 130) return new Plan(on > 4 ? 1 : on < -4 ? -1 : 0, side > 4 ? 1 : side < -4 ? -1 : 0, Do.Nothing);
            }
            if (me.Hp < 7 && far > 80 && r < 0.3) return new Plan(0, 0, Do.Heal);
            if (far < 23) return r < 0.45 ? new Plan(1, 0, Do.Light) : r < 0.6 ? new Plan(0, 0, Do.Heavy) : new Plan(r < 0.7 ? -1 : 0, round, Do.Nothing);
            if (me.Gear != Gear.Spear && me.Gear != Gear.Shield && me.Gear != Gear.Hammer && r < 0.25) return new Plan(0, round, Do.Heavy);
            if (me.Mana > 60 && r < 0.12) return new Plan(0, 0, r < 0.03 ? Do.Fire : r < 0.06 ? Do.Ice : r < 0.09 ? Do.Bolt : Do.Meteor);
            return new Plan(1, r < 0.5 ? round : 0, far > 60 && r > 0.9 ? Do.Dash : Do.Nothing);
        }
    }

    // Room to think in, one for each thread.
    public sealed class Mind
    {
        public readonly float[] See = new float[Brain.Inputs], Hidden = new float[Brain.Hidden], Out = new float[Brain.Outputs];
        public readonly Fight Fight = new Fight(false);

        // One decision; a null brain is the scripted fighter.
        public Plan Decide(Fight f, int i, float[] brain, double heat)
        {
            if (brain == null) return Brain.Script(f, i);
            Brain.See(f, i, See);
            Plan plan = Brain.Itch(f, i, Brain.Think(brain, this, f, i, heat));
            Crab me = f.Crabs[i], foe = f.Crabs[1 - i];
            if (me.Act == Act.Free)
            {
                int mv = Brain.MoveOfDo(me, plan.What);
                bool foeOpen = foe.Hp <= 7 || foe.Act == Act.Frozen || foe.Act == Act.Shock;
                bool blockSpam = mv >= 0 && mv == me.LastMove && (me.Streak >= 2 || (!foeOpen && f.Rnd() < 0.40));
                if (blockSpam)
                {
                    Do alt = plan.What;
                    float best = float.MinValue;
                    for (int d = 0; d < Brain.Dos; d++)
                    {
                        Do cand = (Do)d;
                        int cmv = Brain.MoveOfDo(me, cand);
                        if (cmv < 0 || cmv == me.LastMove || !Brain.CanDo(f, i, cand)) continue;
                        float score = Out[2 * Brain.Ways + d];
                        if (score > best) { best = score; alt = cand; }
                    }
                    plan.What = alt;
                }
            }
            return plan;
        }

        // One whole simulated round, on a floor of some size or other.
        public Fight Bout(float[] a, float[] b, int seed, int limit, double heat, long[,] used)
        {
            Fight f = Fight;
            f.Reset(seed, 230 + seed * 37L % 160, 130 + seed * 53L % 90);
            var p = new Plan();
            var q = new Plan();
            for (int t = 0; t < limit && f.Winner < 0; t++)
            {
                bool isFresh = t % Fight.ThinkEvery == 0;
                if (isFresh)
                {
                    p = Decide(f, 0, a, heat);
                    q = Decide(f, 1, b, heat);
                }
                f.Step(p.On, p.Side, p.What, q.On, q.Side, q.What, isFresh);
                if (used == null) continue;
                for (int i = 0; i < 2; i++) if (f.Crabs[i].T == 0) used[i, (int)f.Crabs[i].Act]++;
            }
            return f;
        }
    }

    // Both brains, their past selves, and the lessons.
    public sealed class School
    {
        const int Magic = 0x43524235; // v5: 84 inputs, 48 hidden, 24 outputs
        const int MagicV4 = 0x43524234, InV4 = 74, HidV4 = 32, OutV4 = 24, SizeV4 = InV4 * HidV4 + HidV4 * OutV4 + OutV4;
        const int MagicV3 = 0x43524233, InV3 = 74, HidV3 = 32, OutV3 = 20, SizeV3 = InV3 * HidV3 + HidV3 * OutV3 + OutV3;
        const int PracticeTicks = 1100, PastKept = 24;
        // What it is worth to pull off each kind of Move in a round, besides
        // winning it. Each crab has its own style, while both share all 7 magics
        // and still prize guns, bombs and ice. In the order of Move (21 moves).
        static readonly double[][] Style =
        {
            new[] { .05, .04, .04, .16, .14, .06, .18, .12, .10, .06, .14, .04, .04, .10, .10, .03, .08, .12, .06, .06, .06 },
            new[] { .04, .05, .03, .11, .07, .14, .12, .04, .15, .14, .06, .10, .06, .10, .06, .09, .08, .07, .11, .13, .13 }
        };
        public const double Heat = 0.25;

        public readonly float[][] Brains = new float[2][], First = new float[2][];
        public readonly List<float[]>[] Past = { new List<float[]>(), new List<float[]>() };
        public int Taught; // lessons given so far
        // The brains that fight on screen: each the last one to have proved itself better.
        public readonly float[][] Stars = new float[2][];
        public readonly int[] Levels = { 1, 1 };
        readonly int[] fails = new int[2];
        readonly float[][] mean = new float[2][], power = new float[2][]; // Adam's running averages
        readonly string path;
        readonly Random rng;

        public School(string path, int seed)
        {
            this.path = path;
            rng = new Random(seed);
            for (int i = 0; i < 2; i++)
            {
                Brains[i] = new float[Brain.Size];
                for (int k = 0; k < Brain.Size; k++) Brains[i][k] = (float)(0.08 * Normal());
                First[i] = (float[])Brains[i].Clone();
                mean[i] = new float[Brain.Size];
                power[i] = new float[Brain.Size];
            }
            Load();
            for (int i = 0; i < 2; i++) if (Stars[i] == null) Stars[i] = (float[])Brains[i].Clone();
        }

        double Normal()
        {
            return Math.Sqrt(-2 * Math.Log(1 - rng.NextDouble())) * Math.Cos(2 * Math.PI * rng.NextDouble());
        }

        static void Write(BinaryWriter w, float[] v) { foreach (float x in v) w.Write(x); }
        static void Read(BinaryReader r, float[] v) { for (int k = 0; k < v.Length; k++) v[k] = r.ReadSingle(); }

        // Losslessly upgrades a v3 (74x32x20) or v4 (74x32x24) brain into v5 (84x48x24).
        // Existing connections are preserved verbatim and new hidden->output weights start at 0,
        // so an upgraded v4 brain produces bit-for-bit identical logits on frame 0 with zero skill loss.
        void ReadUpgraded(BinaryReader r, float[] v, int oldIn, int oldHid, int oldOut, bool initNew)
        {
            Array.Clear(v, 0, v.Length);
            // 1. Input -> Hidden (Hidden rows of length Inputs)
            for (int j = 0; j < oldHid; j++)
                for (int k = 0; k < oldIn; k++) v[j * Brain.Inputs + k] = r.ReadSingle();
            if (initNew)
                for (int j = oldHid; j < Brain.Hidden; j++)
                    for (int k = 0; k < Brain.Inputs; k++) v[j * Brain.Inputs + k] = (float)(0.05 * Normal());
            // 2. Hidden -> Output (Outputs rows of length Hidden)
            int hoAt = Brain.Inputs * Brain.Hidden;
            for (int j = 0; j < oldOut; j++)
                for (int k = 0; k < oldHid; k++) v[hoAt + j * Brain.Hidden + k] = r.ReadSingle();
            if (initNew)
                for (int j = oldOut; j < Brain.Outputs; j++)
                    for (int k = 0; k < Brain.Hidden; k++) v[hoAt + j * Brain.Hidden + k] = (float)(0.04 * Normal());
            // 3. Output biases (length Outputs)
            int bAt = hoAt + Brain.Hidden * Brain.Outputs;
            for (int j = 0; j < oldOut; j++) v[bAt + j] = r.ReadSingle();
        }

        void Load()
        {
            if (path == null || !File.Exists(path)) return;
            byte[] data = File.ReadAllBytes(path);
            if (data.Length < 16) return;
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                int magic = r.ReadInt32(), size = r.ReadInt32();
                bool isCurrent = magic == Magic && size == Brain.Size;
                bool isV4 = magic == MagicV4 && size == SizeV4;
                bool isV3 = magic == MagicV3 && size == SizeV3;
                if (!isCurrent && !isV4 && !isV3) return; // made for other rules: start again
                int oldIn = isV3 ? InV3 : InV4, oldHid = isV3 ? HidV3 : HidV4, oldOut = isV3 ? OutV3 : OutV4;
                Taught = r.ReadInt32();
                for (int i = 0; i < 2; i++)
                {
                    if (isCurrent) { Read(r, Brains[i]); Read(r, First[i]); Read(r, mean[i]); Read(r, power[i]); }
                    else
                    {
                        ReadUpgraded(r, Brains[i], oldIn, oldHid, oldOut, true);
                        ReadUpgraded(r, First[i], oldIn, oldHid, oldOut, true);
                        ReadUpgraded(r, mean[i], oldIn, oldHid, oldOut, false);
                        ReadUpgraded(r, power[i], oldIn, oldHid, oldOut, false);
                    }
                    int count = r.ReadInt32();
                    for (int k = 0; k < count; k++)
                    {
                        var old = new float[Brain.Size];
                        if (isCurrent) Read(r, old); else ReadUpgraded(r, old, oldIn, oldHid, oldOut, true);
                        Past[i].Add(old);
                    }
                }
                if (r.BaseStream.Position >= data.Length) return;
                for (int i = 0; i < 2; i++)
                {
                    Levels[i] = r.ReadInt32();
                    Stars[i] = new float[Brain.Size];
                    if (isCurrent) Read(r, Stars[i]); else ReadUpgraded(r, Stars[i], oldIn, oldHid, oldOut, true);
                }
            }
        }

        public void Save()
        {
            if (path == null) return;
            string aside = path + ".new";
            using (var w = new BinaryWriter(File.Create(aside)))
            {
                w.Write(Magic); w.Write(Brain.Size); w.Write(Taught);
                for (int i = 0; i < 2; i++)
                {
                    Write(w, Brains[i]); Write(w, First[i]); Write(w, mean[i]); Write(w, power[i]);
                    w.Write(Past[i].Count);
                    foreach (float[] old in Past[i]) Write(w, old);
                }
                for (int i = 0; i < 2; i++) { w.Write(Levels[i]); Write(w, Stars[i]); }
            }
            // Swapped in whole, so a crash never leaves half a file.
            if (File.Exists(path)) File.Replace(aside, path, null); else File.Move(aside, path);
        }

        // Runs job(0..count-1) on a few threads of its own, out of the way of everything else.
        public static void Spread(int count, int threads, Action<int, Mind> job)
        {
            int next = -1;
            Exception broken = null;
            var team = new Thread[threads];
            for (int t = 0; t < threads; t++)
            {
                team[t] = new Thread(delegate()
                {
                    try
                    {
                        var mind = new Mind();
                        for (int n = Interlocked.Increment(ref next); n < count; n = Interlocked.Increment(ref next)) job(n, mind);
                    }
                    catch (Exception e) { broken = e; }
                });
                team[t].IsBackground = true;
                team[t].Priority = ThreadPriority.Lowest;
                team[t].Start();
            }
            foreach (Thread t in team) t.Join();
            if (broken != null) throw new InvalidOperationException("practice failed", broken);
        }

        // One lesson for one crab: `pairs` changes, each tried both ways over the same rounds.
        public double Lesson(int side, int pairs, int rounds, int threads, double rate, Lessons plan = null)
        {
            const double reach = 0.06;
            plan = plan ?? new Lessons();
            // The trainer moves a fixed budget about, so style never outweighs winning.
            double[] style = Style[side];
            double usual = 0, asked = 0;
            for (int m = 0; m < style.Length; m++) { usual += style[m]; asked += style[m] * plan.Worth[m]; }
            double share = asked > 0 ? Math.Min(3, usual / asked) : 0;
            List<float[]> others = Past[1 - side];
            var rivals = new List<float[]> { Brains[1 - side] };
            for (int k = 0; k < 2 && others.Count > 0; k++) rivals.Add(others[rng.Next(others.Count)]);
            rivals.Add(null); // the scripted fighter

            var noise = new float[pairs][];
            for (int p = 0; p < pairs; p++)
            {
                noise[p] = new float[Brain.Size];
                for (int k = 0; k < Brain.Size; k++) noise[p][k] = (float)Normal();
            }
            var seeds = new int[rounds];
            for (int k = 0; k < rounds; k++) seeds[k] = rng.Next(1, 1 << 30);

            var scores = new double[2 * pairs];
            Spread(2 * pairs, threads, delegate(int n, Mind mind)
            {
                var pupil = new float[Brain.Size];
                float way = (float)(n < pairs ? reach : -reach);
                for (int k = 0; k < Brain.Size; k++) pupil[k] = Brains[side][k] + way * noise[n % pairs][k];
                double total = 0;
                for (int r = 0; r < rounds; r++)
                {
                    float[] rival = rivals[r % rivals.Count];
                    Fight f = mind.Bout(side == 0 ? pupil : rival, side == 0 ? rival : pupil, seeds[r], PracticeTicks, Heat, null);
                    total += 1.0 * (f.Crabs[side].Hp - f.Crabs[1 - side].Hp) / Fight.HpMax;
                    total += f.Winner < 0 ? 0 : f.Winner == side ? 2.2 : -2.2;
                    total -= 0.35 * plan.Haste * f.Tick / PracticeTicks; // winning comes first; mild nudge against stalling
                    for (int m = 0; m < style.Length; m++) if ((f.Crabs[side].Flair >> m & 1) == 1) total += 0.55 * style[m] * plan.Worth[m] * share;
                    if (f.Crabs[side].Attacks > 1)
                    {
                        double rep = (double)f.Crabs[side].Repeats / (f.Crabs[side].Attacks - 1);
                        if (rep > 0.15) total -= 0.4 * (rep - 0.15);
                    }
                }
                scores[n] = total / rounds;
            });

            // Ranks, not raw scores, so that one lucky round cannot swing it.
            var order = new int[2 * pairs];
            for (int n = 0; n < order.Length; n++) order[n] = n;
            Array.Sort((double[])scores.Clone(), order);
            var rank = new double[2 * pairs];
            for (int n = 0; n < order.Length; n++) rank[order[n]] = n / (order.Length - 1.0) - 0.5;

            int turn = Taught / 2 + 1;
            var next = new float[Brain.Size];
            for (int k = 0; k < Brain.Size; k++)
            {
                double slope = 0;
                for (int p = 0; p < pairs; p++) slope += (rank[p] - rank[p + pairs]) * noise[p][k];
                slope = slope / (pairs * reach) - 0.002 * Brains[side][k];
                mean[side][k] += (float)(0.1 * (slope - mean[side][k]));
                power[side][k] += (float)(0.01 * (slope * slope - power[side][k]));
                double m = mean[side][k] / (1 - Math.Pow(0.9, turn)), v = power[side][k] / (1 - Math.Pow(0.99, turn));
                next[k] = (float)(Brains[side][k] + rate * m / (Math.Sqrt(v) + 1e-8));
            }
            Brains[side] = next; // a new array, so a fight going on keeps the brain it began with
            Taught++;
            if (Taught % 40 < 2)
            {
                Past[side].Add((float[])next.Clone());
                if (Past[side].Count > PastKept) Past[side].RemoveAt(0);
            }
            double sum = 0;
            foreach (double score in scores) sum += score;
            return sum / scores.Length;
        }

        // One that has fallen far behind studies the winner: it blends the winner's
        // skill into its own brain with a nudge toward its own style, rather than
        // copying the winner whole.
        public void Follow(int side)
        {
            float[] from = Stars[1 - side], own = Stars[side];
            var blended = new float[Brain.Size];
            for (int k = 0; k < Brain.Size; k++)
                blended[k] = (float)(0.85 * from[k] + 0.15 * own[k] + 0.02 * Normal());
            int biasAt = Brain.Inputs * Brain.Hidden + Brain.Hidden * Brain.Outputs + 2 * Brain.Ways;
            if (side == 0)
            {
                blended[biasAt + (int)Do.Fire] += 0.16f;
                blended[biasAt + (int)Do.Meteor] += 0.14f;
                blended[biasAt + (int)Do.Gravity] += 0.16f;
                blended[biasAt + (int)Do.Blink] += 0.14f;
                blended[biasAt + (int)Do.Wall] -= 0.10f;
            }
            else
            {
                blended[biasAt + (int)Do.Ice] += 0.14f;
                blended[biasAt + (int)Do.Bolt] += 0.16f;
                blended[biasAt + (int)Do.Chronos] += 0.16f;
                blended[biasAt + (int)Do.Prism] += 0.16f;
                blended[biasAt + (int)Do.Clones] += 0.14f;
                blended[biasAt + (int)Do.Fire] -= 0.10f;
            }
            Brains[side] = blended;
            Stars[side] = (float[])blended.Clone();
            Array.Clear(mean[side], 0, Brain.Size);
            Levels[side]++;
            fails[side] = 0;
        }

        // The test a pupil must pass to go on screen: it must genuinely win more
        // against its old self or its rival without regressing into move spam.
        public bool Trial(int side, int rounds, int threads)
        {
            float[] pupil = Brains[side], star = Stars[side], rival = Stars[1 - side];
            int seed = rng.Next(1, 1 << 30);
            double pupilRep, pupilFlair, starRep, starFlair, vsStarRep, vsStarFlair;
            double vsStar = Eval(pupil, star, rounds, seed, threads, out vsStarRep, out vsStarFlair);
            double vsRival = Eval(pupil, rival, rounds, seed, threads, out pupilRep, out pupilFlair);
            double starVsRival = Eval(star, rival, rounds, seed, threads, out starRep, out starFlair);
            bool beatsSelf = vsStar >= 0.54 && vsRival >= starVsRival - 0.02 && pupilRep <= starRep + 0.06;
            bool beatsRivalMore = vsStar >= 0.515 && vsRival >= starVsRival + 0.02 && pupilRep <= starRep + 0.04;
            bool isBetter = beatsSelf || beatsRivalMore;
            if (isBetter)
            {
                Stars[side] = (float[])pupil.Clone();
                Levels[side]++;
                fails[side] = 0;
            }
            else if (++fails[side] >= 4)
            {
                Brains[side] = (float[])star.Clone();
                Array.Clear(mean[side], 0, Brain.Size);
                fails[side] = 0;
            }
            return isBetter;
        }

        static int BitCount(int mask)
        {
            int n = 0;
            while (mask != 0) { n += mask & 1; mask >>= 1; }
            return n;
        }

        static double Eval(float[] a, float[] b, int rounds, int seed, int threads, out double repeatRate, out double flairCount)
        {
            int won = 0, lost = 0;
            long repeats = 0, pairs = 0, flairs = 0;
            object gate = new object();
            Spread(rounds, threads, delegate(int n, Mind mind)
            {
                bool isFlipped = n % 2 == 1;
                Fight f = mind.Bout(isFlipped ? b : a, isFlipped ? a : b, seed + n / 2, 2700, Heat, null);
                int who = isFlipped ? 1 : 0;
                Crab me = f.Crabs[who];
                int fl = BitCount(me.Flair);
                lock (gate)
                {
                    if (f.Winner >= 0) { if (f.Winner == who) won++; else lost++; }
                    if (me.Attacks > 1) { repeats += me.Repeats; pairs += me.Attacks - 1; }
                    flairs += fl;
                }
            });
            repeatRate = pairs > 0 ? (double)repeats / pairs : 0;
            flairCount = (double)flairs / Math.Max(1, rounds);
            return won / Math.Max(1.0, won + lost);
        }

        // The share of rounds `a` wins against `b`, each fighting from both corners.
        public static double WinRate(float[] a, float[] b, int rounds, int seed, int threads)
        {
            int won = 0, lost = 0;
            Spread(rounds, threads, delegate(int n, Mind mind)
            {
                bool isFlipped = n % 2 == 1;
                int winner = mind.Bout(isFlipped ? b : a, isFlipped ? a : b, seed + n / 2, 2700, Heat, null).Winner;
                if (winner < 0) return;
                if (winner == (isFlipped ? 1 : 0)) Interlocked.Increment(ref won); else Interlocked.Increment(ref lost);
            });
            return won / Math.Max(1.0, won + lost);
        }
    }
}
