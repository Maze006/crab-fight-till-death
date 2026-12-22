// The trainer: a language model running on this computer, under Ollama. It is
// told how a crab has been fighting and how its last plan turned out, and
// answers with what to practise next. It never leaves the machine: the only
// address used is this computer's own.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace CrabFight
{
    // What a stretch of practice is for: how much more or less than usual each
    // kind of Move is worth, and how much dawdling costs.
    public sealed class Lessons
    {
        public readonly double[] Worth = Enumerable.Repeat(1.0, Fight.MoveCount).ToArray();
        public double Haste = 1;
        public string Note = "";
    }

    // How a crab does against the other over many simulated rounds.
    public sealed class Report
    {
        public double WinRate, Seconds, RepeatRate, HpDiff, CloseDealt, RangedDealt;
        public readonly double[] Dealt = new double[Fight.MoveCount], Taken = new double[Fight.MoveCount], Used = new double[Fight.MoveCount], RivalUsed = new double[Fight.MoveCount]; // for each Move, per round

        static bool IsClose(Move m)
        {
            return m == Move.Slash || m == Move.Thrust || m == Move.Stomp || m == Move.Smash || m == Move.Gust;
        }

        public static Report Of(School school, int side, int rounds, int threads)
        {
            var report = new Report();
            object gate = new object();
            int won = 0;
            long repeats = 0, pairs = 0;
            int seed = 5000 + school.Taught;
            School.Spread(rounds, threads, delegate(int n, Mind mind)
            {
                Fight f = mind.Bout(school.Stars[0], school.Stars[1], seed + n, 2700, School.Heat, null);
                lock (gate)
                {
                    if (f.Winner == side) won++;
                    report.Seconds += f.Tick / 30.0 / rounds;
                    report.HpDiff += (f.Crabs[side].Hp - f.Crabs[1 - side].Hp) / rounds;
                    if (f.Crabs[side].Attacks > 1)
                    {
                        repeats += f.Crabs[side].Repeats;
                        pairs += f.Crabs[side].Attacks - 1;
                    }
                    for (int m = 0; m < Fight.MoveCount; m++)
                    {
                        double dealt = f.Crabs[side].Dealt[m] / rounds;
                        report.Dealt[m] += dealt;
                        if (IsClose((Move)m)) report.CloseDealt += dealt; else report.RangedDealt += dealt;
                        report.Taken[m] += f.Crabs[1 - side].Dealt[m] / rounds;
                        report.Used[m] += (f.Crabs[side].Flair >> m & 1) / (double)rounds;
                        report.RivalUsed[m] += (f.Crabs[1 - side].Flair >> m & 1) / (double)rounds;
                    }
                }
            });
            report.WinRate = won / (double)rounds;
            report.RepeatRate = pairs > 0 ? (double)repeats / pairs : 0;
            return report;
        }
    }

    public sealed class Trainer
    {
        const string Home = "http://127.0.0.1:11434";
        static readonly Move[] Favorites = { Move.Gun, Move.Bomb, Move.Ice, Move.Grab, Move.Heal };
        public volatile string Model; // the one asked for; empty for no trainer at all
        public volatile string InUse = ""; // the one that last answered
        public volatile string Trouble = "not asked yet";
        readonly string[] history = { "", "" };

        public Trainer(string model) { Model = model; }

        static string Ask(string path, string body, int seconds)
        {
            var request = (HttpWebRequest)WebRequest.Create(Home + path);
            request.Proxy = null;
            request.Timeout = request.ReadWriteTimeout = seconds * 1000;
            if (body != null)
            {
                request.Method = "POST";
                request.ContentType = "application/json";
                byte[] data = Encoding.UTF8.GetBytes(body);
                using (Stream s = request.GetRequestStream()) s.Write(data, 0, data.Length);
            }
            using (var reply = request.GetResponse())
            using (var reader = new StreamReader(reply.GetResponseStream(), Encoding.UTF8)) return reader.ReadToEnd();
        }

        // "hf.co/someone/Name-GGUF:Q4" is a mouthful; the last part tells them apart.
        public static string ShortName(string model) { return model.Substring(model.LastIndexOf('/') + 1); }

        // The models Ollama has on this computer, the smallest first.
        public static List<string> Installed()
        {
            var json = (IDictionary<string, object>)Json.Read(Ask("/api/tags", null, 5));
            return ((IEnumerable)json["models"]).Cast<IDictionary<string, object>>()
                .OrderBy(m => Convert.ToDouble(m["size"], CultureInfo.InvariantCulture)).Select(m => (string)m["name"]).ToList();
        }

        // The model asked for if it is here, else the smallest one that is.
        static string Find(string wanted)
        {
            List<string> found = Installed();
            if (found.Count == 0) throw new InvalidOperationException("no local models are installed");
            return found.Contains(wanted) ? wanted : found[0];
        }

        static string Per(double[] v, string format)
        {
            var parts = new List<string>();
            for (int m = 0; m < Fight.MoveCount; m++) if (v[m] > 0.004) parts.Add(((Move)m).ToString().ToLowerInvariant() + " " + v[m].ToString(format, CultureInfo.InvariantCulture));
            return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
        }

        static string TopMoves(double[] v, int count)
        {
            var top = Enumerable.Range(0, Fight.MoveCount).Where(m => v[m] > 0.05).OrderByDescending(m => v[m]).Take(count)
                .Select(m => ((Move)m).ToString().ToLowerInvariant() + " (" + v[m].ToString("0.0", CultureInfo.InvariantCulture) + ")").ToList();
            return top.Count == 0 ? "none" : string.Join(", ", top);
        }

        // Builds a separate, curated system prompt and fight report for each crab,
        // both focused on winning as often as possible via distinct strategies.
        public static void BuildPrompt(int side, Report r, string lastPlan, out string system, out string ask)
        {
            string name = Show.Names[side], other = Show.Names[1 - side];
            string commonMoves = "Weapons scale damage by speed (faster = less dmg, slower = heavier dmg): gun (fast burst 0.85/hit), slash (fast 1.1), thrust (med 1.9), bow (med-slow 2.5), smash (slow hammer 4.2), bomb (delayed 4.5); weapons need grab first. "
                + "Shared 7-magic & spell kit (higher-advantage spells cost more mana and have longer cooldowns): gravity (3.5s void pull + 3.0 implosion, 38 mana, 9s cd), bolt (chain lightning 2.4 + 0.8s shock + detonates bombs, 32 mana, 6s cd), clones (2 decoys for 4s, 38 mana, 9s cd), meteor (5-6 meteor swarm 3.2/hit + 4s burn craters, 48 mana, 13s cd), chronos (3.5s 50% enemy slow dome, 44 mana, 12s cd), prism (2s 1.35x projectile/bomb reflect, 40 mana, 11s cd), blink (phantom teleport behind + 0.3s invuln + 1.9 backstab, 38 mana, 9s cd), plus fire (2.3, 24 mana, 4s cd), ice (0.9 + freeze, 22 mana, 3s cd), wall (cover, 24 mana, 6s cd), gust (push/deflect, 16 mana, 2.5s cd), heal (5s channel, 20 mana, 18s cd), block (guard). "
                + "For every move give a weight from 0 (ignore) to 3 (practise hard); 1 is usual. haste is 0 (patient) to 2 (end fights fast). "
                + "Never put gun, bomb, ice, grab or heal under 1. Avoid mindless spamming; occasional tactical repeats are fine. Weights share one budget: raising some lowers the rest. "
                + "Your ONLY goal is maximizing " + name + "'s win rate against " + other + " using its own winning strategy. Return only the requested JSON; note is at most six plain words.";

            if (side == 0)
            {
                system = "You are the head combat coach for ORANGE, an aggressive rushdown and heavy-ordnance fighter in a 1v1 arena. "
                    + "ORANGE wins by seizing weapons first (grab), trapping BLUE with gravity well into smash/bomb/meteor swarm, "
                    + "using phantom blink to bypass walls/chronos and backstab, and overwhelming BLUE with high-burst pressure (fire, gun, bomb, hammer, thrust). "
                    + "Do NOT copy BLUE's defensive/zoning habits — counter them and finish rounds decisively. " + commonMoves;

                ask = "ORANGE WIN-RATE BRIEF vs BLUE\n"
                    + "- Record: " + r.WinRate.ToString("0%", CultureInfo.InvariantCulture) + " win rate, avg HP margin " + r.HpDiff.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " (of " + Fight.HpMax + "), round length " + r.Seconds.ToString("0") + "s.\n"
                    + "- Offense profile: close/melee damage " + r.CloseDealt.ToString("0.0", CultureInfo.InvariantCulture) + "/rd vs ranged/magic " + r.RangedDealt.ToString("0.0", CultureInfo.InvariantCulture) + "/rd. Top killers: " + TopMoves(r.Dealt, 4) + ".\n"
                    + "- Biggest threats from BLUE to shut down: " + TopMoves(r.Taken, 4) + ".\n"
                    + "- BLUE's control/defense habits to break: chronos " + r.RivalUsed[(int)Move.Chronos].ToString("0%", CultureInfo.InvariantCulture)
                    + ", prism " + r.RivalUsed[(int)Move.Prism].ToString("0%", CultureInfo.InvariantCulture)
                    + ", clones " + r.RivalUsed[(int)Move.Clones].ToString("0%", CultureInfo.InvariantCulture)
                    + ", wall " + r.RivalUsed[(int)Move.Wall].ToString("0%", CultureInfo.InvariantCulture)
                    + ", block " + r.RivalUsed[(int)Move.Block].ToString("0%", CultureInfo.InvariantCulture) + ".\n"
                    + "- ORANGE repeat rate: " + r.RepeatRate.ToString("0%", CultureInfo.InvariantCulture) + ".\n"
                    + "- Full damage dealt/rd: " + Per(r.Dealt, "0.0") + ".\n"
                    + "- Full damage taken/rd: " + Per(r.Taken, "0.0") + ".\n"
                    + "- ORANGE move usage/rd: " + Per(r.Used, "0%") + ".\n"
                    + "Optimize weights to push ORANGE's win rate as high as possible with aggressive pressure and combo traps.\n"
                    + (lastPlan == "" ? "This is your first plan for ORANGE." : "Last plan: " + lastPlan);
            }
            else
            {
                system = "You are the head tactical coach for BLUE, a precision control and counter-fighting specialist in a 1v1 arena. "
                    + "BLUE wins by controlling tempo with chronos bubble, punishing projectiles with reflector prism, baiting bursts with mirror clones, "
                    + "interrupting rushes with chain lightning and ice freezes, and punishing openings with bow, guns, bombs and walls. "
                    + "Do NOT copy ORANGE's reckless rushdown — exploit it and win the tempo and counter-hit battle. " + commonMoves;

                ask = "BLUE WIN-RATE BRIEF vs ORANGE\n"
                    + "- Record: " + r.WinRate.ToString("0%", CultureInfo.InvariantCulture) + " win rate, avg HP margin " + r.HpDiff.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " (of " + Fight.HpMax + "), round length " + r.Seconds.ToString("0") + "s.\n"
                    + "- Control profile: ranged/magic damage " + r.RangedDealt.ToString("0.0", CultureInfo.InvariantCulture) + "/rd vs close/melee " + r.CloseDealt.ToString("0.0", CultureInfo.InvariantCulture) + "/rd. Top punishers: " + TopMoves(r.Dealt, 4) + ".\n"
                    + "- ORANGE's deadliest attacks hurting BLUE: " + TopMoves(r.Taken, 4) + ".\n"
                    + "- BLUE's tempo/counter uptime: chronos " + r.Used[(int)Move.Chronos].ToString("0%", CultureInfo.InvariantCulture)
                    + ", prism " + r.Used[(int)Move.Prism].ToString("0%", CultureInfo.InvariantCulture)
                    + ", clones " + r.Used[(int)Move.Clones].ToString("0%", CultureInfo.InvariantCulture)
                    + ", block " + r.Used[(int)Move.Block].ToString("0%", CultureInfo.InvariantCulture)
                    + ", heal " + r.Used[(int)Move.Heal].ToString("0%", CultureInfo.InvariantCulture) + ".\n"
                    + "- ORANGE's rush/burst habits to counter: gravity " + r.RivalUsed[(int)Move.Gravity].ToString("0%", CultureInfo.InvariantCulture)
                    + ", blink " + r.RivalUsed[(int)Move.Blink].ToString("0%", CultureInfo.InvariantCulture)
                    + ", meteor " + r.RivalUsed[(int)Move.Meteor].ToString("0%", CultureInfo.InvariantCulture)
                    + ", fire " + r.RivalUsed[(int)Move.Fire].ToString("0%", CultureInfo.InvariantCulture)
                    + ", bomb " + r.RivalUsed[(int)Move.Bomb].ToString("0%", CultureInfo.InvariantCulture) + ".\n"
                    + "- BLUE repeat rate: " + r.RepeatRate.ToString("0%", CultureInfo.InvariantCulture) + ".\n"
                    + "- Full damage dealt/rd: " + Per(r.Dealt, "0.0") + ".\n"
                    + "- Full damage taken/rd: " + Per(r.Taken, "0.0") + ".\n"
                    + "- BLUE move usage/rd: " + Per(r.Used, "0%") + ".\n"
                    + "Optimize weights to push BLUE's win rate as high as possible through tempo control, counters, and defense.\n"
                    + (lastPlan == "" ? "This is your first plan for BLUE." : "Last plan: " + lastPlan);
            }
        }

        // What to practise next, or null when the model cannot be reached.
        public Lessons Plan(int side, Report r)
        {
            if (Model == "") { Trouble = "none, the crabs practise alone"; return null; }
            string system, ask;
            BuildPrompt(side, r, history[side], out system, out ask);
            var number = new Dictionary<string, object> { { "type", "number" }, { "minimum", 0 }, { "maximum", 3 } };
            string[] moves = Enumerable.Range(0, Fight.MoveCount).Select(m => ((Move)m).ToString().ToLowerInvariant()).ToArray();
            var schema = new Dictionary<string, object>
            {
                { "type", "object" },
                { "properties", new Dictionary<string, object>
                    {
                        { "note", new Dictionary<string, object> { { "type", "string" }, { "maxLength", 48 } } },
                        { "haste", number },
                        { "weights", new Dictionary<string, object> { { "type", "object" }, { "properties", moves.ToDictionary(m => m, m => (object)number) }, { "required", moves } } }
                    }
                },
                { "required", new[] { "note", "haste", "weights" } }
            };
            try
            {
                string model = Find(Model);
                var body = new Dictionary<string, object>
                {
                    { "model", model }, { "stream", false }, { "think", false }, { "format", schema },
                    { "keep_alive", 0 }, // hands the graphics memory straight back
                    { "options", new Dictionary<string, object> { { "temperature", 0.7 }, { "num_ctx", 2048 }, { "num_predict", 400 } } },
                    { "messages", new[] {
                        new Dictionary<string, object> { { "role", "system" }, { "content", system } },
                        new Dictionary<string, object> { { "role", "user" }, { "content", ask } } } }
                };
                var reply = (IDictionary<string, object>)Json.Read(Ask("/api/chat", Json.Write(body), 180));
                Lessons plan = Read((string)((IDictionary<string, object>)reply["message"])["content"]);
                history[side] = "note \"" + plan.Note + "\", weights " + string.Join(", ", Enumerable.Range(0, Fight.MoveCount).Select(m => moves[m] + " " + plan.Worth[m].ToString("0.#", CultureInfo.InvariantCulture)))
                    + ". Win rate before it: " + r.WinRate.ToString("0%", CultureInfo.InvariantCulture) + ".";
                InUse = model;
                Trouble = null;
                return plan;
            }
            catch (Exception e)
            {
                // Practice goes on as usual without it, and the tray menu says why.
                Trouble = e is WebException ? "Ollama is not answering" : e.Message;
                return null;
            }
        }

        // Its answer is only ever numbers within bounds and a few plain words.
        public static Lessons Read(string text)
        {
            var answer = (IDictionary<string, object>)Json.Read(text);
            var weights = (IDictionary<string, object>)answer["weights"];
            var plan = new Lessons { Haste = Bound(answer["haste"], 2) };
            for (int m = 0; m < Fight.MoveCount; m++)
            {
                object v;
                if (weights.TryGetValue(((Move)m).ToString().ToLowerInvariant(), out v)) plan.Worth[m] = Bound(v, 3);
                // Whatever the trainer thinks of them, these are what people come to see.
                if (Array.IndexOf(Favorites, (Move)m) >= 0) plan.Worth[m] = Math.Max(1, plan.Worth[m]);
            }
            var note = new StringBuilder();
            foreach (char k in Convert.ToString(answer["note"]).ToUpperInvariant()) note.Append(k >= 'A' && k <= 'Z' || k >= '0' && k <= '9' ? k : ' ');
            plan.Note = string.Join(" ", note.ToString().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Take(7));
            if (plan.Note.Length > 44) plan.Note = plan.Note.Substring(0, 44).Trim();
            return plan;
        }

        static double Bound(object v, double top)
        {
            double n = Convert.ToDouble(v, CultureInfo.InvariantCulture);
            return double.IsNaN(n) ? 1 : Math.Max(0, Math.Min(top, n));
        }

        // Told how the plan turned out, so that the next can be a better one.
        public void Tell(int side, bool hasPassed)
        {
            if (history[side] != "") history[side] += hasPassed ? " It worked: the crab beat its old self and was promoted." : " It did not help: the crab could not beat its old self.";
        }
    }
}
