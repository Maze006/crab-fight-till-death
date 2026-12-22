// Draws a moment of the show, all of it in art pixels. The screen is the floor
// seen from above at a slant: a thing at height z is drawn that much higher up,
// over a shadow at its feet, and what stands lower on the screen is nearer.
using System;
using System.Collections.Generic;

namespace CrabFight
{
    public sealed class Painter
    {
        static readonly uint[] Dark = { 0xffb85c3f, 0xff3f78ad };
        const uint Eye = 0xff1a1512, Wood = 0xffa08c6e, Steel = 0xffdfe6ec, White = 0xffffffff, Leaf = 0xff7be38b;
        const double Flat = 0.55; // how squashed a circle on the floor looks

        static readonly Dictionary<char, uint> Paint = new Dictionary<char, uint>
        {
            { 's', 0xffaab4bd }, { 'd', 0xff6d7780 }, { 'b', 0xff8a6240 }, { 'w', 0xfff4f6f8 }, { 'c', 0xff4f86c6 },
            { 'g', 0xffd9b24a }, { 'k', 0xff2b2f36 }, { 'l', 0xff59616c }, { 'y', 0xffffe28a }
        };
        static readonly string[][] Art =
        {
            null,
            new[] { "dsssssssss", "dssssssss.", ".bbds.....", ".bb......." },
            new[] { "ggggg", "gcwcg", "gcwcg", "gwwwg", "gcwcg", "gcwcg", "gcwcg", ".gcg.", "..g.." },
            new[] { "dssssd", "dssssd", "dssssd", "..bb..", "..bb..", "..bb..", "..bb..", "..bb.." },
            new[] { "bb...", "w.bb.", "w..bb", "w...b", "w...b", "w...b", "w..bb", "w.bb.", "bb..." },
            new[] { "....y", "...b.", ".kkk.", "klkkk", "kkkkk", "kkkkk", ".kkk." }
        };
        static readonly Dictionary<char, string> Font = new Dictionary<char, string>
        {
            { 'A', "25755" }, { 'B', "65656" }, { 'C', "34443" }, { 'D', "65556" }, { 'E', "74647" }, { 'F', "74644" }, { 'G', "34553" },
            { 'H', "55755" }, { 'I', "72227" }, { 'J', "11152" }, { 'K', "55655" }, { 'L', "44447" }, { 'M', "57755" }, { 'N', "65555" }, { 'O', "25552" },
            { 'P', "65644" }, { 'Q', "25563" }, { 'X', "55255" }, { 'Y', "55222" },
            { 'R', "65655" }, { 'S', "34216" }, { 'T', "72222" }, { 'U', "55557" }, { 'V', "55552" }, { 'W', "55775" }, { 'Z', "71247" },
            { '0', "75557" }, { '1', "26227" }, { '2', "61247" }, { '3', "61216" }, { '4', "55711" }, { '5', "74616" }, { '6', "34757" },
            { '7', "71122" }, { '8', "75757" }, { '9', "75716" }, { '%', "51245" }, { '.', "00002" }, { '-', "00700" }, { ' ', "00000" }
        };

        readonly Canvas c;
        readonly Show show;
        readonly List<KeyValuePair<double, Action>> standing = new List<KeyValuePair<double, Action>>();

        public Painter(Canvas canvas, Show show) { c = canvas; this.show = show; }

        static double Mix(double from, double to, double part) { return from + (to - from) * Math.Max(0, Math.Min(1, part)); }

        public static double Width(string words, double size) { return words.Length * 4 * size - size; }

        // Small block letters, `size` art pixels to a dot, with their left edge at x and foot at y.
        public void Write(string words, double x, double y, double size, uint color)
        {
            foreach (char letter in words)
            {
                string rows;
                if (Font.TryGetValue(letter, out rows))
                    for (int r = 0; r < 5; r++)
                        for (int k = 0; k < 3; k++)
                            if (((rows[r] - '0') >> (2 - k) & 1) == 1) c.Box(x + k * size, y + (4 - r) * size, size, size, color);
                x += 4 * size;
            }
        }

        void WriteShadowed(string words, double x, double y, double size, uint color, uint shadow)
        {
            Write(words, x + size * 0.45, y - size * 0.45, size, shadow);
            Write(words, x, y, size, color);
        }

        void Stamp(Gear gear, double x, double y, int face)
        {
            string[] art = Art[(int)gear];
            int wide = art[0].Length;
            x = Math.Round(x) - wide / 2;
            for (int r = 0; r < art.Length; r++)
                for (int k = 0; k < art[r].Length; k++)
                    if (art[r][k] != '.') c.Dot(x + (face == 1 ? k : wide - 1 - k), y + art.Length - 1 - r, Paint[art[r][k]]);
        }

        void Shadow(double x, double y, double z, double size)
        {
            double part = Math.Max(0.35, 1 - z / 110);
            c.Oval(x, y + 0.5, size * part, Math.Max(1, size * 0.3 * part), Canvas.Faint(0xff000000, 0.36 * part));
        }

        public void Draw()
        {
            Fight f = show.Fight;
            double jolt = show.Shake;
            c.ShakeX = jolt > 0 ? Math.Sin(show.Clock * 60) * jolt * 0.6 : 0;
            c.ShakeY = jolt > 0 ? Math.Cos(show.Clock * 77) * jolt * 0.35 : 0;

            foreach (Zone z in f.Zones) if (z.Kind != ZoneKind.None) DrawZone(z);
            foreach (Fx x in show.Fxs) if (IsOnFloor(x.Kind)) DrawFx(x);
            foreach (Ghost g in show.Ghosts)
                c.Box(g.X - 4.5, g.Y + g.Z + (g.IsFlipped ? 0 : 1.8), 9, 5.2, Canvas.Faint(Show.Body[g.Who], 0.4 * (1 - g.T / 8)));
            foreach (Shot s in f.Shots) if (s.Kind >= Kind.Mark) DrawTarget(s);

            // What stands on the floor, from the farthest to the nearest.
            standing.Clear();
            for (int i = 0; i < 2; i++) { int who = i; Stand(f.Crabs[i].Y, () => DrawCrab(f.Crabs[who], who)); }
            foreach (Decoy d in f.Decoys) if (d.Alive) { Decoy decoy = d; Stand(d.Y, () => DrawDecoy(decoy)); }
            foreach (Limb l in show.Limbs) { Limb limb = l; Stand(l.Y, () => DrawLimb(limb)); }
            if (f.Item != Gear.Spear) Stand(f.ItemY, () => DrawItem(f));
            foreach (IceWall w in f.Walls)
            {
                if (w.Hp <= 0) continue;
                for (int k = 0; k <= 8; k++)
                {
                    IceWall wall = w;
                    int at = k;
                    Stand(Mix(w.Y0, w.Y1, k / 8.0), () => DrawIce(wall, at));
                }
            }
            foreach (Shot s in f.Shots) if (s.Kind != Kind.None && s.Kind < Kind.Mark) { Shot shot = s; Stand(s.Y, () => DrawShot(shot)); }
            standing.Sort((a, b) => b.Key.CompareTo(a.Key));
            foreach (var one in standing) one.Value();

            foreach (Shot s in f.Shots) if (s.Kind == Kind.Meteor) DrawMeteor(s);
            foreach (Drop d in show.Drops)
            {
                c.Dot(d.X, d.Y + d.Z, Canvas.Faint(d.Color, Math.Min(1, d.Life / 6)));
                if (Math.Abs(d.Vx) > 1.6) c.Dot(d.X - Math.Sign(d.Vx), d.Y + d.Z, Canvas.Faint(d.Color, 0.7));
            }
            foreach (Fx x in show.Fxs) if (!IsOnFloor(x.Kind)) DrawFx(x);
            if (show.Title > 0) DrawTitle(f);
        }

        void Stand(double y, Action draw) { standing.Add(new KeyValuePair<double, Action>(y, draw)); }

        static bool IsOnFloor(FxKind k) { return k == FxKind.Puff || k == FxKind.Shock || k == FxKind.Wave || k == FxKind.Rune; }

        // ---- the marks on the floor -------------------------------------------

        // Painted on the picture beneath, which stays until the marks change.
        public static void DrawMarks(Canvas g, Show show)
        {
            // Scorched first, then dug, then cracked, with what was spilt on top.
            foreach (MarkKind kind in new[] { MarkKind.Scorch, MarkKind.Frost, MarkKind.Crater, MarkKind.Crack, MarkKind.VoidCrack, MarkKind.Dent, MarkKind.Ink, MarkKind.Arrow })
                foreach (Mark m in show.Marks) if (m.Kind == kind) DrawMark(g, m, Math.Min(1, (m.Until - show.Clock) / 4));
        }

        static void DrawMark(Canvas g, Mark m, double part)
        {
            if (part <= 0) return;
            var rng = new Random(m.Seed);
            const uint deep = 0xff15110e, edge = 0xffb3aca2;
            switch (m.Kind)
            {
                case MarkKind.Ink:
                    g.Box(Math.Round(m.X), Math.Round(m.Y), m.Size, 1, Canvas.Faint(m.Color, 0.85 * part));
                    break;
                case MarkKind.Scorch:
                    g.Oval(m.X, m.Y, m.Size, m.Size * Flat, Canvas.Faint(deep, 0.3 * part));
                    g.Oval(m.X, m.Y, m.Size * 0.7, m.Size * 0.7 * Flat, Canvas.Faint(deep, 0.4 * part));
                    for (int k = 0; k < m.Size * 1.5; k++)
                    {
                        double turn = rng.NextDouble() * Math.PI * 2, far = m.Size * (0.6 + rng.NextDouble() * 0.7);
                        g.Dot(m.X + Math.Cos(turn) * far, m.Y + Math.Sin(turn) * far * Flat, Canvas.Faint(k % 5 == 0 ? 0xffd9682c : deep, 0.6 * part));
                    }
                    break;
                case MarkKind.Frost:
                    g.Oval(m.X, m.Y, m.Size, m.Size * Flat, Canvas.Faint(0xffbfe6ff, 0.3 * part));
                    g.Oval(m.X, m.Y, m.Size * 0.6, m.Size * 0.6 * Flat, Canvas.Faint(0xffe6f6ff, 0.3 * part));
                    for (int k = 0; k < m.Size; k++)
                        g.Dot(m.X + (rng.NextDouble() - 0.5) * 2 * m.Size, m.Y + (rng.NextDouble() - 0.5) * 2 * m.Size * Flat, Canvas.Faint(White, 0.8 * part));
                    break;
                case MarkKind.Crater:
                    // A raised lip, a dark hollow, and light on its far wall.
                    g.Oval(m.X, m.Y, m.Size, m.Size * Flat, Canvas.Faint(0xff7d766c, 0.95 * part));
                    g.Oval(m.X, m.Y - 1, m.Size * 0.9, m.Size * 0.86 * Flat, Canvas.Faint(edge, 0.8 * part));
                    g.Oval(m.X, m.Y, m.Size * 0.8, m.Size * 0.78 * Flat, Canvas.Faint(0xff3a332c, part));
                    g.Oval(m.X, m.Y + 1, m.Size * 0.66, m.Size * 0.6 * Flat, Canvas.Faint(deep, part));
                    for (int k = 0; k < m.Size; k++)
                    {
                        double turn = rng.NextDouble() * Math.PI * 2, far = m.Size * (1 + rng.NextDouble() * 0.5);
                        double size = 1 + rng.Next(2);
                        g.Box(Math.Round(m.X + Math.Cos(turn) * far), Math.Round(m.Y + Math.Sin(turn) * far * Flat), size, size, Canvas.Faint(k % 2 == 0 ? 0xff8b8478 : 0xff5c554c, part));
                    }
                    break;
                case MarkKind.Crack:
                    int arms = 5 + rng.Next(4);
                    for (int arm = 0; arm < arms; arm++)
                    {
                        double turn = (arm + rng.NextDouble() * 0.7) * Math.PI * 2 / arms, x = m.X, y = m.Y, left = m.Size * (0.6 + rng.NextDouble() * 0.4);
                        while (left > 0)
                        {
                            double run = Math.Min(left, 3 + rng.Next(4)), tx = x + Math.Cos(turn) * run, ty = y + Math.Sin(turn) * run * Flat;
                            double at = Math.Atan2(ty - y, tx - x), far = Fight.Far(tx - x, ty - y);
                            g.Line(x, y - 1, at, 0, far, Canvas.Faint(edge, 0.5 * part));
                            g.Line(x, y, at, 0, far, Canvas.Faint(deep, 0.95 * part));
                            if (rng.Next(3) == 0) g.Line(tx, ty, at + (rng.Next(2) * 2 - 1) * 0.9, 0, 2 + rng.Next(4), Canvas.Faint(deep, 0.8 * part));
                            x = tx; y = ty;
                            left -= run;
                            turn += (rng.NextDouble() - 0.5) * 1.1;
                        }
                    }
                    break;
                case MarkKind.Dent:
                    // A gouge along the way the blow went.
                    for (int k = -1; k <= 1; k++)
                    {
                        double from = rng.NextDouble() * 3, to = m.Size * (k == 0 ? 1 : 0.6);
                        double x = m.X - Math.Sin(m.Turn) * k * 2, y = m.Y + Math.Cos(m.Turn) * k * 2 * Flat;
                        g.Line(x, y - 1, m.Turn, from - m.Size * 0.5, to - m.Size * 0.5, Canvas.Faint(edge, 0.45 * part));
                        g.Line(x, y, m.Turn, from - m.Size * 0.5, to - m.Size * 0.5, Canvas.Faint(deep, 0.9 * part));
                    }
                    break;
                case MarkKind.Arrow:
                    double lean = Math.PI / 2 + (Math.Cos(m.Turn) >= 0 ? 0.6 : -0.6);
                    g.Line(m.X, m.Y, lean, 0, m.Size, Canvas.Faint(Wood, part));
                    g.Line(m.X, m.Y, lean, m.Size, m.Size + 2, Canvas.Faint(0xffe05252, part));
                    break;
                case MarkKind.VoidCrack:
                    // Dark purple-black spiderweb crack left by Gravity Well.
                    g.Oval(m.X, m.Y, m.Size * 0.4, m.Size * 0.4 * Flat, Canvas.Faint(0xff10041c, 0.55 * part));
                    int spokes = 7;
                    for (int s = 0; s < spokes; s++)
                    {
                        double a0 = s * Math.PI * 2 / spokes + m.Seed % 7 * 0.1, a1 = (s + 1) * Math.PI * 2 / spokes + m.Seed % 7 * 0.1;
                        double x = m.X, y = m.Y;
                        for (int ring = 1; ring <= 3; ring++)
                        {
                            double r0 = m.Size * ring / 3.0;
                            double nx = m.X + Math.Cos(a0) * r0, ny = m.Y + Math.Sin(a0) * r0 * Flat;
                            double segAng = Math.Atan2(ny - y, nx - x), segLen = Fight.Far(nx - x, ny - y);
                            g.Line(x, y, segAng, 0, segLen, Canvas.Faint(0xff140520, 0.9 * part));
                            g.Line(x, y - 1, segAng, 0, segLen, Canvas.Faint(0xff6b2bbf, 0.45 * part));
                            // Spiderweb cross-strand connecting to the next spoke.
                            double wx = m.X + Math.Cos(a1) * r0 * 0.85, wy = m.Y + Math.Sin(a1) * r0 * 0.85 * Flat;
                            g.Line(nx, ny, Math.Atan2(wy - ny, wx - nx), 0, Fight.Far(wx - nx, wy - ny), Canvas.Faint(0xff2a0d45, 0.65 * part));
                            x = nx; y = ny;
                        }
                    }
                    break;
            }
        }

        // ---- the crabs --------------------------------------------------------

        void DrawCrab(Crab crab, int who)
        {
            double part = Fight.Far(crab.X - show.OldX[who], crab.Y - show.OldY[who]) > 16 ? 1 : show.Part; // a blink is not a slide
            double x = Mix(show.OldX[who], crab.X, part), foot = Mix(show.OldY[who], crab.Y, part), z = Mix(show.OldZ[who], crab.Z, part);
            Shadow(x, foot, z, 8);
            double y = foot + z;
            if (y > show.Fight.H + 12) return;
            if (crab.Act == Act.Heal) DrawAura(crab, x, foot);
            DrawHeld(crab, x, y, false);
            bool isFlash = crab.Act == Act.Hurt && crab.T < 3, isFlipped = Show.IsFlipped(crab);
            uint body = isFlash ? White : Show.Body[who], leg = isFlash ? White : Dark[who];
            int face = crab.Face;
            Action<double, double, double, double, uint> box = (px, py, w, h, color) =>
                c.Box(x - 6.5 + (face == 1 ? px : 13 - px - w), Math.Max(y, y + (isFlipped ? py : 7 - py - h)), w, h, color);

            if (crab.Act == Act.Land && crab.Down)
            {
                // Flat from the landing, then back up.
                double flat = crab.T < 3 ? 3 : 1.5;
                foreach (int at in new[] { 1, 4, 8, 11 }) box(at, 6, 1, 1, leg);
                box(-1, 3 + flat / 2, 2.2, 1.6, body);
                box(11.8, 3 + flat / 2, 2.2, 1.6, body);
                box(1, flat, 11, 6.2 - flat, body);
                box(4, flat + 1, 2, 0.8, Eye);
                box(8, flat + 1, 2, 0.8, Eye);
            }
            else
            {
                bool isLoser = show.IsFinishing && show.Fight.Winner >= 0 && who == 1 - show.Fight.Winner;
                int lost = isLoser ? show.LimbsLost : 0;
                bool isLow = crab.Act == Act.Daze || crab.Act == Act.Thrust || crab.Act == Act.Dash || crab.Act == Act.Guard || crab.Act == Act.Heal;
                double sink = isLow ? 1 : 0;
                bool isWalking = crab.Act == Act.Free && crab.Down && Fight.Far(crab.Vx, crab.Vy) > 0.5;
                int stride = isWalking ? (int)(show.Clock * 12) % 2 : -1;
                // Legs pop off one by one (lost = 1..4) while hanging on the spear.
                for (int k = 0; k < 4; k++) if (k >= lost) box(2 + k * 2 + (k > 1 ? 2 : 0), 5, 1, stride == k % 2 ? 1 : 2, leg);
                bool isArmUp = crab.Act == Act.Cheer || (crab.Act >= Act.Fire && crab.Act <= Act.Prism);
                // Claws pop off after the legs (lost = 5, 6).
                if (lost < 5) box(0, (crab.Act == Act.Cheer ? 0 : 2) + sink, 2.2, 2, body);
                if (lost < 6) box(10.8, (isArmUp ? 0 : 2) + sink, 2.2, 2, body);
                box(2, sink, 9, 5.2, body);
                bool isShut = crab.Act == Act.Hurt || crab.Act == Act.Ko || crab.Act == Act.Daze || crab.Act == Act.Heal;
                foreach (int at in new[] { 5, 9 })
                {
                    if (isShut) { box(at - 1, 2 + sink, 2, 0.7, Eye); continue; }
                    box(at, 1 + sink, 1, 2, Eye);
                    if (crab.Act != Act.Cheer) box(at == 5 ? 4 : 9, 0.7 + sink, 2, 0.6, Eye);
                }
                // Spear tip poking cleanly out the top of the impaled crab's shell!
                if (isLoser && show.IsImpaled)
                {
                    c.Line(x, y + 5, Math.PI / 2, 0, 5.5, Steel);
                    c.Dot(x - 1, y + 6.5, 0xffaeb8c0);
                    c.Dot(x + 1, y + 6.5, 0xffaeb8c0);
                    c.Dot(x, y + 5, 0xffd8322a);
                }
            }
            DrawHeld(crab, x, y, true);
            if (crab.Act == Act.Frozen)
            {
                c.Box(x - 8, y, 16, 11, 0x88a8dcff);
                c.Box(x - 7, y + 8, 5, 1, 0xccffffff);
                c.Box(x - 7, y + 5, 1, 3, 0xccffffff);
                c.Box(x + 5, y + 2, 1, 3, 0x99ffffff);
            }
            if (crab.Act == Act.Shock)
            {
                // Static-glitch yellow-white pixel bars flickering across the shocked crab.
                int phase = (int)(show.Clock * 35);
                for (int k = 0; k < 4; k++)
                {
                    double gx = x - 8 + ((phase * 7 + k * 5) % 9);
                    double gy = y + 1 + ((phase * 3 + k * 3) % 8);
                    c.Box(gx, gy, 5 + (k % 3), 1, k % 2 == 0 ? 0xffffffff : 0xfffff27a);
                }
            }
            if (crab.Slowed && crab.Act < Act.Enter)
            {
                c.Ring(x, foot + 1, 10, 5.5, 0x885ce6ff);
            }
            if (crab.PrismTicks > 0 && crab.Act < Act.Enter)
            {
                // Rotating geometric pixel shield; flashes bright white when reflecting a shot.
                bool flash = crab.PrismFlash > 0;
                uint col = flash ? White : 0xff9eeeff, rim = flash ? White : 0xffe4d4ff;
                double rot = show.Clock * 4.5, rx = 12, ry = 10;
                for (int k = 0; k < 6; k++)
                {
                    double a0 = rot + k * Math.PI / 3, a1 = rot + (k + 1) * Math.PI / 3;
                    double x0 = x + Math.Cos(a0) * rx, y0 = y + 4 + Math.Sin(a0) * ry;
                    double x1 = x + Math.Cos(a1) * rx, y1 = y + 4 + Math.Sin(a1) * ry;
                    c.Line(x0, y0, Math.Atan2(y1 - y0, x1 - x0), 0, Fight.Far(x1 - x0, y1 - y0), Canvas.Faint(k % 2 == 0 ? col : rim, flash ? 1.0 : 0.85));
                }
                if (flash) c.Disc(x, y + 4, 11, 0x55ffffff);
            }
            if (crab.Act == Act.Daze)
                for (int k = 0; k < 3; k++)
                    c.Dot(x + Math.Cos(show.Clock * 6 + k * 2.1) * 7, y + 11 + Math.Sin(show.Clock * 6 + k * 2.1) * 1.6, 0xffffe28a);
            if (crab.Act >= Act.Ko || show.IsFinishing) return;
            double hp = crab.Hp / Fight.HpMax;
            c.Box(x - 6, y + 11, 12, 1, 0x99303030);
            c.Box(x - 6, y + 11, 12 * hp, 1, hp > 0.5 ? 0xff6cc56c : hp > 0.25 ? 0xffe8b63a : 0xffe05252);
            c.Box(x - 6, y + 9.7, 12, 0.7, 0x77303030);
            c.Box(x - 6, y + 9.7, 12 * crab.Mana / 100, 0.7, 0xff9a7bff);
            if (crab.Act != Act.Heal) return;
            // The five seconds, filling up.
            c.Box(x - 6, y + 13, 12, 1.4, 0xaa14301a);
            c.Box(x - 6, y + 13, 12.0 * crab.T / Fight.HealTicks, 1.4, Leaf);
        }

        void DrawLimb(Limb l)
        {
            Shadow(l.X, l.Y, l.Z, l.IsClaw ? 3 : 2);
            double y = l.Y + l.Z;
            if (l.IsClaw)
            {
                c.Box(l.X - 1.2, y, 2.4, 2.0, Show.Body[l.Who]);
                c.Dot(l.X - 1.2, y, Dark[l.Who]);
            }
            else
            {
                c.Box(l.X - 1, y, 2.2, 1.1, Dark[l.Who]);
            }
        }

        void DrawDecoy(Decoy d)
        {
            double x = d.X, foot = d.Y, y = foot + d.Z;
            Shadow(x, foot, d.Z, 7);
            double shimmer = 0.72 + 0.18 * Math.Sin(show.Clock * 18 + d.Age);
            uint body = Canvas.Faint(Show.Body[d.Owner], shimmer), leg = Canvas.Faint(Dark[d.Owner], shimmer);
            int face = d.Face;
            Action<double, double, double, double, uint> box = (px, py, w, h, color) =>
                c.Box(x - 6.5 + (face == 1 ? px : 13 - px - w), Math.Max(y, y + (7 - py - h)), w, h, color);
            int stride = (int)(show.Clock * 14 + d.Age) % 2;
            for (int k = 0; k < 4; k++) box(2 + k * 2 + (k > 1 ? 2 : 0), 5, 1, stride == k % 2 ? 1 : 2, leg);
            box(0, 2, 2.2, 2, body);
            box(10.8, 2, 2.2, 2, body);
            box(2, 0, 9, 5.2, body);
            foreach (int at in new[] { 5, 9 }) box(at, 1, 1, 2, Eye);
        }

        void DrawZone(Zone z)
        {
            double fade = Math.Min(1, Math.Min(z.Age / 8.0, (z.Life - z.Age) / 12.0));
            if (fade <= 0) return;
            if (z.Kind == ZoneKind.Gravity)
            {
                // Swirling purple-and-black pixel vortex.
                double r = z.Radius * (0.85 + 0.15 * Math.Sin(show.Clock * 8));
                c.Oval(z.X, z.Y, r, r * Flat, Canvas.Faint(0xff2c0a4d, 0.22 * fade));
                c.Oval(z.X, z.Y, r * 0.55, r * 0.55 * Flat, Canvas.Faint(0xff140424, 0.45 * fade));
                c.Oval(z.X, z.Y, 9, 9 * Flat, Canvas.Faint(0xff080110, 0.92 * fade));
                c.Ring(z.X, z.Y, 10, 10 * Flat, Canvas.Faint(0xffb470ff, 0.85 * fade));
                c.Ring(z.X, z.Y, r, r * Flat, Canvas.Faint(0xff7a2ee6, 0.5 * fade));
                for (int arm = 0; arm < 4; arm++)
                {
                    for (int step = 1; step <= 10; step++)
                    {
                        double frac = step / 10.0;
                        double ang = arm * Math.PI / 2 - show.Clock * 5.5 + frac * 2.8;
                        double dist = 8 + frac * (r - 10);
                        c.Box(z.X + Math.Cos(ang) * dist - 1, z.Y + Math.Sin(ang) * dist * Flat, 2, 2,
                            Canvas.Faint(step % 2 == 0 ? 0xffa65eff : 0xff220638, (1 - frac * 0.5) * 0.85 * fade));
                    }
                }
            }
            else if (z.Kind == ZoneKind.Burn)
            {
                // Smoldering orange crater fire zone (4s DoT).
                c.Oval(z.X, z.Y, z.Radius, z.Radius * Flat, Canvas.Faint(0xffc93b12, 0.30 * fade));
                c.Oval(z.X, z.Y, z.Radius * 0.65, z.Radius * 0.65 * Flat, Canvas.Faint(0xffff7a2a, 0.38 * fade));
                int tick = (int)(show.Clock * 16);
                for (int k = 0; k < 6; k++)
                {
                    double ang = k * 1.05 + (tick % 3) * 0.15, dist = z.Radius * (0.25 + (k % 3) * 0.22);
                    double fx = z.X + Math.Cos(ang) * dist, fy = z.Y + Math.Sin(ang) * dist * Flat;
                    double tall = 2 + ((tick + k * 2) % 4);
                    c.Box(fx - 1, fy, 2, tall, Canvas.Faint(k % 2 == 0 ? 0xffff8a24 : 0xffffe066, 0.85 * fade));
                }
            }
            else if (z.Kind == ZoneKind.Chronos)
            {
                // Translucent cyan-and-silver pixel dome with rotating clock hands.
                double r = z.Radius;
                c.Oval(z.X, z.Y, r, r * Flat, Canvas.Faint(0xff38c8ff, 0.16 * fade));
                c.Ring(z.X, z.Y, r, r * Flat, Canvas.Faint(0xff7aefff, 0.78 * fade));
                c.Ring(z.X, z.Y, r - 2, (r - 2) * Flat, Canvas.Faint(0xffd8e6f0, 0.45 * fade));
                // 12 clock-face ticks around the rim.
                for (int k = 0; k < 12; k++)
                {
                    double ang = k * Math.PI / 6;
                    c.Box(z.X + Math.Cos(ang) * (r - 4) - 0.5, z.Y + Math.Sin(ang) * (r - 4) * Flat - 0.5, 1.5, 1.5, Canvas.Faint(0xffeaf4fa, 0.75 * fade));
                }
                // Minute & hour clock hands turning inside the dome.
                double minAng = -show.Clock * 2.2, hrAng = -show.Clock * 0.45;
                c.Line(z.X, z.Y, Math.Atan2(Math.Sin(minAng) * Flat, Math.Cos(minAng)), 0, r * 0.62, Canvas.Faint(0xff9cf4ff, 0.85 * fade));
                c.Line(z.X, z.Y, Math.Atan2(Math.Sin(hrAng) * Flat, Math.Cos(hrAng)), 0, r * 0.38, Canvas.Faint(0xffffffff, 0.9 * fade));
            }
        }

        void DrawAura(Crab crab, double x, double y)
        {
            double beat = 0.5 + 0.5 * Math.Sin(show.Clock * 7);
            c.Oval(x, y + 1, 13 + beat * 2, 7 + beat, Canvas.Faint(Leaf, 0.2));
            c.Ring(x, y + 1, 14 + beat * 2, 7.5 + beat, Canvas.Faint(Leaf, 0.7));
            for (int k = 0; k < 3; k++)
            {
                // Little crosses drifting up.
                double up = (show.Clock * 9 + k * 6) % 18, px = x + (k - 1) * 9;
                uint color = Canvas.Faint(0xffc9ffd2, 1 - up / 18);
                c.Box(px - 1, y + 5 + up, 3, 1, color);
                c.Box(px, y + 4 + up, 1, 3, color);
            }
        }

        // Where the spear points (0 at what it aims for) and how far it is pushed out.
        static void SpearPose(Crab a, out double angle, out double push)
        {
            double t = a.T;
            angle = 28 + Math.Sin(t / 8) * 3;
            push = 0;
            switch (a.Act)
            {
                case Act.Rise: angle = t < 5 ? Mix(35, -70, t / 4) : Mix(-70, 140, (t - 5) / 4); break;
                case Act.Fall: angle = Mix(145, -35, (t - 3) / 4); push = 1; break;
                case Act.Thrust: angle = 4; push = t < 7 ? Mix(0, -7, t / 5) : Mix(9, 0, (t - 12) / 8); break;
                case Act.Leap: angle = 60 - t * 40; break;
                case Act.Dash: angle = 172; break;
                case Act.Hurt: angle = 115; break;
                case Act.Land: angle = 10; break;
                case Act.Guard: angle = 96; push = -2; break;
                default: if (!a.Down) angle = a.Vz > 0 ? 70 : -40; break;
            }
        }

        void DrawSpear(Crab a, double x, double y)
        {
            if (a.Act == Act.Ko && a.T > 5)
            {
                c.Box(x - 9, a.Y, 15, 1, Wood); // dropped: it lies where its crab fell
                c.Box(x + 6, a.Y, 4, 1, Steel);
                return;
            }
            // Winner holding the impaled loser aloft on a tall vertical spear!
            bool isHoisting = show.IsImpaled && show.Fight.Winner >= 0 && a == show.Fight.Crabs[show.Fight.Winner];
            if (isHoisting)
            {
                double sx = x + a.Face * 4, top = 7 + show.SpearRaise * 18;
                c.Line(sx, y + 3, Math.PI / 2, -2, top, Wood);
                c.Line(sx, y + 3, Math.PI / 2, top, top + 4.5, Steel);
                return;
            }
            if (show.IsImpaled && a.Act == Act.Ko) return; // loser's spear is dropped/gone while skewered
            double turn, push;
            int face = a.Face;
            if (a.Act == Act.Dive) { turn = face == 1 ? -1.1 : -2.05; push = 5; }
            else if (a.Act >= Act.Daze || a.Act == Act.Heal || (a.Act >= Act.Fire && a.Act <= Act.Prism))
            {
                // Held upright, whichever way it faces; whirled round in the air.
                bool isWhirling = (a.Act == Act.Cheer && !a.Down) || a.Act == Act.Leap;
                turn = isWhirling ? a.T * 0.6 * -face : Math.PI / 2 + (a.Act >= Act.Daze ? 0 : face * 0.6);
                push = a.Act == Act.Cheer && a.Down ? 3 + Math.Sin(a.T / 4.0) * 2 : -1;
            }
            else
            {
                double angle;
                SpearPose(a, out angle, out push);
                turn = Math.Atan2(a.Ay, a.Ax) + face * angle * Math.PI / 180;
            }
            double reach = a.Act == Act.Guard ? 8 : 4;
            x += a.Act >= Act.Daze ? face * 4 : a.Ax * reach;
            y += 3.5 + (a.Act >= Act.Daze ? 0 : a.Ay * reach * 0.6);
            c.Line(x, y, turn, push - 7, push + 9, Wood);
            c.Line(x, y, turn, push + 9, push + 13, Steel);
            foreach (int way in new[] { -1, 1 })
                c.Dot(x + Math.Cos(turn) * (push + 9.5) - Math.Sin(turn) * way, y + Math.Sin(turn) * (push + 9.5) + Math.Cos(turn) * way, 0xffaeb8c0);
        }

        void DrawHammer(Crab a, double x, double y)
        {
            double t = a.T;
            double angle = a.Act == Act.Guard ? 84 : a.Act != Act.Smash ? 62 : t < 9 ? Mix(62, 150, t / 6) : Mix(150, -8, (t - 9) / 3);
            double turn = Math.Atan2(a.Ay, a.Ax) * (a.Act == Act.Smash ? 1 : 0) + (a.Act == Act.Smash || a.Face == 1 ? 0 : Math.PI) + a.Face * angle * Math.PI / 180;
            double cos = Math.Cos(turn), sin = Math.Sin(turn);
            x += a.Face * 4;
            y += 4;
            c.Line(x, y, turn, -3, 10, Paint['b']);
            for (double far = 9; far <= 13; far += 0.7)
                for (double side = -3.5; side <= 3.5; side += 0.7)
                    c.Dot(x + cos * far - sin * side, y + sin * far + cos * side, Math.Abs(side) > 2.6 ? Paint['d'] : Paint['s']);
        }

        // What the crab holds: the spear for spear moves, else what it picked up.
        void DrawHeld(Crab a, double x, double y, bool isFront)
        {
            bool isSpearMove = (a.Act >= Act.Rise && a.Act <= Act.Thrust) || a.Act >= Act.Ko;
            Gear held = isSpearMove ? Gear.Spear : a.Gear;
            if (a.Act == Act.Smash) held = Gear.Hammer;
            if (a.Act == Act.Shoot) held = Gear.Gun;
            if (a.Act == Act.Bow) held = Gear.Bow;
            bool isUp = a.Act == Act.Guard, isThrowing = a.Act == Act.Lob && a.T < 8;
            bool isNear = a.Ay < 0.4; // held on the side of the crab we can see
            if (held == Gear.Hammer) { if (isFront == (a.Act == Act.Smash || isUp)) DrawHammer(a, x, y); }
            else if (held == Gear.Gun) { if (isFront == isNear) Stamp(Gear.Gun, x + a.Face * (isUp ? 7 : 9), y + (isUp ? 4 : 2) + a.Ay * 3, a.Face); }
            else if (held == Gear.Bow) { if (isFront == isNear) DrawBow(a, x, y); }
            else if (held == Gear.Bomb) { if (isFront) Stamp(Gear.Bomb, x + a.Face * (isThrowing ? -3 : 8), y + (isThrowing ? 8 : 2), a.Face); }
            else if (held == Gear.Shield) { if (!isFront && !isUp) DrawSpear(a, x, y); }
            else if (isFront == (isUp && isNear)) DrawSpear(a, x, y);
            if (a.Gear != Gear.Shield || a.Act >= Act.Ko) return;
            if (!isUp) { if (!isFront) Stamp(Gear.Shield, x - a.Face * 6.5, y - 0.5, a.Face); return; } // lowered, slung on its back
            if (isFront != isNear) return;
            double sx = x + a.Ax * 8.5, sy = y + a.Ay * 5;
            Stamp(Gear.Shield, sx, sy, a.Face);
            for (int up = -1; up <= 9; up++)
                c.Dot(sx + a.Face * (4 - (up - 4) * (up - 4) / 9.0), sy + up, (a.T + up) % 6 == 0 ? 0xffe6f4ff : 0x73bfe0ff);
        }

        void DrawBow(Crab a, double x, double y)
        {
            double turn = Math.Atan2(a.Ay, a.Ax), cos = Math.Cos(turn), sin = Math.Sin(turn);
            double pull = a.Act == Act.Bow && a.T < 13 ? Math.Min(4, a.T / 2.5) : 0;
            x += cos * 9;
            y += 5 + sin * 6;
            for (int up = -5; up <= 5; up++)
            {
                double bend = 3 - up * up * 0.13, slack = -pull * (1 - Math.Abs(up) / 5.0);
                c.Dot(x + cos * bend - sin * up, y + sin * bend + cos * up, Paint['b']);
                c.Dot(x + cos * slack - sin * up, y + sin * slack + cos * up, 0xccf4f6f8);
            }
            if (a.Act != Act.Bow || a.T >= 13) return;
            c.Line(x, y, turn, -pull, 5, Wood);
            c.Line(x, y, turn, 5, 8, Steel);
        }

        // ---- things that stand, fall and fly ----------------------------------

        void DrawIce(IceWall w, int at)
        {
            double x = Mix(w.X0, w.X1, at / 8.0), y = Mix(w.Y0, w.Y1, at / 8.0);
            double tall = (11 + (at * 7 + 3) % 5) * Math.Min(1, w.Age / 6.0);
            if (w.Age > Fight.WallLife - 30 && w.Age % 6 < 3) return; // about to go
            c.Box(x - 3, y - 1, 6, 2, 0x55000000);
            c.Box(x - 2.5, y, 5, tall, 0xe08fd0ff);
            c.Box(x - 2.5, y, 1, tall, 0xff5a9ad6);
            c.Box(x + 0.5, y + tall * 0.35, 1, tall * 0.5, 0xffe6f6ff);
            c.Box(x - 1.5, y + tall, 3, 1.5, 0xffe6f6ff);
            if (w.Hp < 2.5) c.Line(x - 1, y + tall * 0.7, -1.1, 0, tall * 0.5, 0xff2f5f93);
        }

        void DrawItem(Fight f)
        {
            bool isFalling = f.ItemZ > 0;
            double x = f.ItemX + (isFalling ? Math.Sin(f.ItemT / 8.0) * 2 : 0), y = f.ItemY + f.ItemZ;
            Shadow(f.ItemX, f.ItemY, f.ItemZ, 7);
            if (isFalling)
            {
                double top = y + Art[(int)f.Item].Length;
                foreach (int way in new[] { -1, 1 }) c.Line(x + way * 1.5, top, Math.PI / 2 - way * 0.6, 0, 6, 0xffa0a09a);
                int[] half = { 7, 7, 6, 4 };
                for (int up = 0; up < 4; up++)
                    for (int dx = -half[up]; dx <= half[up]; dx++)
                        c.Dot(x + dx, top + 5 + up, (dx + 21) / 3 % 2 == 1 ? 0xffe2574c : 0xfff4efe6);
            }
            else
            {
                if (f.ItemT > 340 && (int)(show.Clock * 8) % 2 == 1) return; // about to go
                c.Ring(x, y + 1, 9, 5, Canvas.Faint(0xffffe28a, 0.55 + 0.35 * Math.Sin(show.Clock * 5)));
            }
            Stamp(f.Item, x, y, 1);
        }

        // Where lightning or a meteor is about to come down.
        void DrawTarget(Shot s)
        {
            bool isBolt = s.Kind == Kind.Mark;
            double part = s.Age / (isBolt ? 19.0 : 28.0), size = isBolt ? 13 : 26;
            uint color = isBolt ? 0xfffff27a : 0xffff6a3a;
            c.Oval(s.X, s.Y, size * part, size * part * Flat, Canvas.Faint(isBolt ? color : 0xff000000, 0.28));
            c.Ring(s.X, s.Y, size, size * Flat, Canvas.Faint(color, 0.4 + 0.5 * part));
            c.Ring(s.X, s.Y, size * (1 - part), size * Flat * (1 - part), Canvas.Faint(color, 0.7));
        }

        void DrawMeteor(Shot s)
        {
            double z = (28 - s.Age - show.Part + 1) * 8, x = s.X + z * 0.5, y = s.Y + z;
            c.Line(x, y, 1.1, 0, 26, 0x55ff7a2a);
            c.Line(x + 2, y, 1.1, 0, 20, 0x77ffb84d);
            c.Line(x - 2, y, 1.1, 0, 20, 0x77ff7a2a);
            c.Disc(x, y, 9, 0x66ff7a2a);
            c.Disc(x, y, 7, 0xff5a4a40);
            c.Disc(x - 1, y + 1, 5, 0xff7a675a);
            c.Dot(x - 3, y - 2, 0xffffc65c);
            c.Dot(x + 2, y + 2, 0xffff8a30);
            c.Dot(x + 1, y - 4, 0xffff8a30);
            c.Dot(x - 2, y + 3, 0xff3a2f28);
        }

        void DrawShot(Shot s)
        {
            double left = 1 - show.Part, x = s.X - s.Vx * left, foot = s.Y - s.Vy * left, y = foot + s.Z - s.Vz * left, turn = Math.Atan2(s.Vy + s.Vz, s.Vx);
            Shadow(x, foot, s.Z, 3);
            switch (s.Kind)
            {
                case Kind.Bullet:
                    c.Line(x, y, turn, -12, -4, 0x99ffb84d);
                    c.Line(x, y, turn, -4, 0, 0xfffff6d0);
                    break;
                case Kind.Arrow:
                    c.Line(x, y, turn, -9, -1, Wood);
                    c.Line(x, y, turn, -1, 2, Steel);
                    c.Line(x, y, turn, -17, -10, 0x44ffffff);
                    break;
                case Kind.Bomb:
                    Stamp(Gear.Bomb, x, y - 1, 1);
                    if (s.Age > 24 && s.Age % 4 < 2) c.Disc(x, y + 1, 3, 0xaaff4a3a);
                    break;
                case Kind.Fireball:
                    c.Disc(x, y, 6 + Math.Sin(show.Clock * 40), 0x44ff7a2a);
                    c.Disc(x, y, 3.6, 0xffff8a30);
                    c.Disc(x, y, 2, 0xffffe9a8);
                    break;
                case Kind.Icicle:
                    c.Disc(x, y, 3.5, 0x33a8dcff);
                    c.Line(x, y, turn, -5, 3, 0xff8fd0ff);
                    c.Line(x, y + 1, turn, -3, 1, 0xffe6f6ff);
                    break;
                case Kind.Decoy:
                    c.Disc(x, y, 2.6, Canvas.Faint(Show.Body[s.Owner], 0.55));
                    c.Dot(x, y, 0xddffffff);
                    break;
                case Kind.ChainBolt:
                    c.Disc(x, y, 5, 0x55fff27a);
                    c.Line(x, y, turn, -10, 3, 0xfffff27a);
                    c.Line(x, y + 1, turn + 0.25, -7, 2, White);
                    c.Disc(x, y, 2.2, White);
                    break;
            }
        }

        // ---- effects ----------------------------------------------------------

        void DrawFx(Fx f)
        {
            double age = f.T / f.Life, left = 1 - age, y = f.Y + f.Z;
            switch (f.Kind)
            {
                case FxKind.Puff:
                    c.Disc(f.X, y + age * 5, f.Size * (0.6 + age * 0.7), Canvas.Faint(0xff9a9a94, 0.42 * left));
                    break;
                case FxKind.Shock:
                    // Shards thrown up from the floor in a widening ring.
                    for (int k = 0; k < 18; k++)
                    {
                        double turn = k * Math.PI / 9 + f.Size, far = f.Size * (0.35 + 0.5 * age) * (k % 2 == 0 ? 1 : 0.65);
                        double tall = f.Size * 0.24 * Math.Sin(Math.PI * Math.Min(1, age * 1.15));
                        if (tall > 0.8) c.Line(f.X + Math.Cos(turn) * far, y + Math.Sin(turn) * far * Flat, Math.PI / 2 - Math.Cos(turn) * 0.5, 0, tall, k % 3 == 0 ? 0xffb3aca2 : 0xff8b8d86);
                    }
                    break;
                case FxKind.Wave:
                    // A ring racing out along the floor.
                    double reach = f.Size * Math.Sqrt(age);
                    for (int k = 0; k < 3; k++)
                        if (reach > k) c.Ring(f.X, y, reach - k, (reach - k) * Flat, Canvas.Faint(f.Color != 0 ? f.Color : 0xfffff6df, left * (0.9 - k * 0.28)));
                    break;
                case FxKind.Burst:
                    Rays(f, y, age, 10);
                    if (age >= 0.6) break;
                    c.Disc(f.X, y, f.Size * 0.42 * left, 0xffffc65c);
                    c.Disc(f.X, y, f.Size * 0.28 * left, 0xfffffdf0);
                    break;
                case FxKind.Blast:
                    // Fire first, then the smoke it leaves.
                    double grow = f.Size * Math.Sqrt(Math.Min(1, age * 2.4));
                    c.Disc(f.X, y + age * 8, grow * 0.8, Canvas.Faint(0xff55504a, 0.5 * left));
                    if (age < 0.62)
                    {
                        double heat = 1 - age / 0.62;
                        c.Disc(f.X, y, grow * 0.72 * Math.Sqrt(heat), Canvas.Faint(0xffff6a24, 0.9));
                        c.Disc(f.X, y, grow * 0.52 * heat, 0xffffc65c);
                        c.Disc(f.X, y, grow * 0.32 * heat, 0xfffffdf0);
                    }
                    Rays(f, y, age, 14);
                    c.Ring(f.X, y, grow, grow * 0.8, Canvas.Faint(0xffffe9a8, left));
                    break;
                case FxKind.Cut:
                    // A red streak through the body, white hot at first, thin at both ends.
                    double thick = f.Size > 18 ? 1.6 : 0.9;
                    for (double off = -thick; off <= thick; off += 0.8)
                    {
                        double along = f.Size * (1 - Math.Abs(off) / (thick + 0.8)) * (1 - age * 0.5);
                        uint color = age < 0.3 && Math.Abs(off) < 0.5 ? 0xfffff4ee : age > 0.7 ? 0xff8f1d18 : 0xffe23a30;
                        c.Line(f.X - Math.Sin(f.Turn) * off, y + Math.Cos(f.Turn) * off, f.Turn, -along * 0.8 + age * f.Size * 0.5, along, color);
                    }
                    break;
                case FxKind.Arc:
                    // The sweep of a slash: a crescent, its tail eaten away as it ages.
                    double start = f.Way > 0 ? -65 : 140, end = f.Way > 0 ? 135 : -40;
                    int face = Math.Cos(f.Turn) >= 0 ? 1 : -1;
                    for (int k = 0; k <= 46; k++)
                    {
                        double part = k / 46.0;
                        if (part < age * 1.1 - 0.15) continue;
                        double at = f.Turn + face * Mix(start, end, part) * Math.PI / 180;
                        double wide = 4.5 * Math.Sin(Math.PI * Math.Min(1, part * 0.9 + 0.08)) * (1 - age * 0.6);
                        for (int off = 0; off < wide; off++)
                            c.Dot(f.X + Math.Cos(at) * (f.Size - off), y + Math.Sin(at) * (f.Size - off), off < 2 ? White : 0x99b9c3cc);
                    }
                    break;
                case FxKind.Lightning:
                    Lightning(f, left);
                    break;
                case FxKind.Rune:
                    // A turning circle of light under a caster.
                    c.Oval(f.X, y + 1, f.Size, f.Size * Flat, Canvas.Faint(f.Color, 0.18 * left));
                    c.Ring(f.X, y + 1, f.Size, f.Size * Flat, Canvas.Faint(f.Color, 0.8 * left));
                    for (int k = 0; k < 6; k++)
                    {
                        double at = k * Math.PI / 3 + f.T * 0.25;
                        c.Box(f.X + Math.Cos(at) * f.Size * 0.7 - 1, y + Math.Sin(at) * f.Size * 0.7 * Flat, 2, 2, Canvas.Faint(f.Color, left));
                    }
                    break;
                case FxKind.Swirl:
                    double size = f.Size * (f.Way > 0 ? left : age);
                    for (int k = 0; k < 24; k++)
                        c.Dot(f.X + Math.Cos(k * 0.5 + f.T) * size * k / 24, y + Math.Sin(k * 0.5 + f.T) * size * k / 24, Canvas.Faint(f.Color, left));
                    c.Ring(f.X, y, size, size, Canvas.Faint(f.Color, left));
                    break;
                case FxKind.Gust:
                    // Bent lines of wind, spreading as they go.
                    for (int line = 0; line < 4; line++)
                    {
                        double far = f.Size * Math.Min(1, age * 1.5 + line * 0.12) - line * 7;
                        if (far < 6) continue;
                        for (double off = -0.55; off <= 0.55; off += 2 / Math.Max(8, far * 1.6))
                            c.Dot(f.X + Math.Cos(f.Turn + off) * far, y + Math.Sin(f.Turn + off) * far, Canvas.Faint(line % 2 == 0 ? 0xfff2fff8 : 0xffa8d8c4, left * 0.85));
                    }
                    break;
                case FxKind.Text:
                    WriteShadowed(f.Words, f.X - Width(f.Words, 1) / 2, y + age * 7, 1, Canvas.Faint(f.Color, left * 2), Canvas.Faint(0xff000000, left));
                    break;
                case FxKind.ArcBolt:
                    ArcLightning(f, left);
                    break;
            }
        }

        void ArcLightning(Fx f, double left)
        {
            var rng = new Random((int)f.Turn + (int)(f.T / 2));
            double x0 = f.X, y0 = f.Y + f.Z, x1 = f.X1, y1 = f.Y1 + f.Z1;
            int segs = 6;
            double px = x0, py = y0;
            for (int k = 1; k <= segs; k++)
            {
                double u = k / (double)segs;
                double nx = Mix(x0, x1, u) + (k == segs ? 0 : rng.Next(-6, 7));
                double ny = Mix(y0, y1, u) + (k == segs ? 0 : rng.Next(-5, 6));
                double turn = Math.Atan2(ny - py, nx - px), far = Fight.Far(nx - px, ny - py);
                c.Line(px, py - 1, turn, 0, far, Canvas.Faint(0xffffe660, left * 0.7));
                c.Line(px, py, turn, 0, far, Canvas.Faint(White, left));
                c.Line(px, py + 1, turn, 0, far, Canvas.Faint(0xfffff27a, left * 0.7));
                px = nx; py = ny;
            }
        }

        void Rays(Fx f, double y, double age, int count)
        {
            double grow = Math.Min(1, 0.45 + age * 1.6);
            for (int ray = 0; ray < count; ray++)
            {
                double turn = ray * Math.PI * 2 / count + f.Size, along = f.Size * grow * (ray % 2 == 1 ? 0.62 : 1), from = along * age * 0.9;
                c.Line(f.X, y, turn, from, Mix(from, along, 0.7), 0xffffe9a8);
                c.Line(f.X, y, turn, Mix(from, along, 0.7), along, 0xffff9d3c);
            }
        }

        void Lightning(Fx f, double left)
        {
            // Jagged from the top of the screen down, redrawn differently as it flickers.
            var rng = new Random((int)f.Turn + (int)(f.T / 3));
            double x = f.X + rng.Next(-20, 20), y = show.Fight.H + 4, whole = Math.Max(1, y - f.Y);
            while (y > f.Y)
            {
                double next = Math.Max(f.Y, y - 6 - rng.Next(9)), part = (y - f.Y) / whole;
                double to = f.X + rng.Next(-9, 10) * Math.Min(1, part * 3);
                double turn = Math.Atan2(next - y, to - x), far = Fight.Far(to - x, next - y);
                for (int off = -2; off <= 2; off++)
                    c.Line(x + off, y, turn, 0, far, Canvas.Faint(off == 0 ? White : Math.Abs(off) == 1 ? 0xffd8e6ff : 0xff7fa8ff, left * (off == 0 ? 1 : 0.6)));
                if (rng.Next(4) == 0) c.Line(x, y, turn + (rng.Next(2) * 2 - 1) * 0.7, 0, 8 + rng.Next(8), Canvas.Faint(0xffbcd2ff, left * 0.8));
                x = to;
                y = next;
            }
        }

        void DrawTitle(Fight f)
        {
            // K.O. slams in letter by letter, clear of where it happened.
            const double size = 7;
            Crab foe = f.Crabs[1 - Math.Max(0, f.Winner)];
            double x = f.W / 2 - Width("K.O.", size) / 2, y = foe.Y > f.H * 0.5 ? f.H * 0.2 : f.H * 0.66;
            for (int k = 0; k < 4; k++)
            {
                double wait = show.Title - 8 - k * 3;
                if (wait <= 0) continue;
                double drop = wait < 4 ? (4 - wait) * 5 : 0;
                WriteShadowed("K.O."[k].ToString(), x + k * 4 * size, y + drop, size, 0xfffff8ee, 0xffa3221c);
            }
            if (show.Title < 34 || f.Winner < 0) return;
            string words = Show.Names[f.Winner] + " WINS";
            WriteShadowed(words, f.W / 2 - Width(words, 2) / 2, y - 16, 2, Show.Body[f.Winner], 0xff202020);
        }

        // Shown as a round begins: who is fighting, and how far each has come.
        public void DrawCard(int levelA, int levelB, string noteA, string noteB, string tagA = "", string tagB = "")
        {
            Fight f = show.Fight;
            double age = f.Tick / 30.0, part = Math.Min(Math.Min(1, age * 3), (3.6 - age) * 2);
            if (part <= 0 || show.IsFinishing) return;
            double y = f.H * 0.78, mid = f.W / 2;
            uint shade = Canvas.Faint(0xff202020, part);
            string round = "ROUND " + show.Round, score = show.Wins[0] + " - " + show.Wins[1];
            WriteShadowed(round, mid - Width(round, 3) / 2, y, 3, Canvas.Faint(0xfffff8ee, part), shade);
            string a = (tagA != "" ? tagA.ToUpperInvariant() + " " : "") + Show.Names[0] + " LV" + levelA;
            string b = (tagB != "" ? tagB.ToUpperInvariant() + " " : "") + Show.Names[1] + " LV" + levelB;
            double gap = Width(score, 2) / 2 + 8;
            WriteShadowed(score, mid - Width(score, 2) / 2, y - 15, 2, Canvas.Faint(0xffffe28a, part), shade);
            WriteShadowed(a, mid - gap - Width(a, 2), y - 15, 2, Canvas.Faint(Show.Body[0], part), shade);
            WriteShadowed(b, mid + gap, y - 15, 2, Canvas.Faint(Show.Body[1], part), shade);
            // What the trainer last called out to each.
            if (noteA != "") WriteShadowed("TRAINER TO ORANGE - " + noteA, mid - Width("TRAINER TO ORANGE - " + noteA, 1) / 2, y - 24, 1, Canvas.Faint(Show.Body[0], part), shade);
            if (noteB != "") WriteShadowed("TRAINER TO BLUE - " + noteB, mid - Width("TRAINER TO BLUE - " + noteB, 1) / 2, y - 32, 1, Canvas.Faint(Show.Body[1], part), shade);
        }
    }
}
