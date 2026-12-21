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
        public readonly double[] Worth = Enumerable.Repeat(1.0, 17).ToArray();
        public double Haste = 1;
        public string Note = "";
    }

    // How a crab does against the other over many simulated rounds.
    public sealed class Report
    {
        public double WinRate, Seconds;
        public readonly double[] Dealt = new double[17], Taken = new double[17], Used = new double[17], RivalUsed = new double[17]; // for each Move, per round

        public static Report Of(School school, int side, int rounds, int threads)
        {
            var report = new Report();
            object gate = new object();
            int won = 0;
            int seed = 5000 + school.Taught;
            School.Spread(rounds, threads, delegate(int n, Mind mind)
            {
                Fight f = mind.Bout(school.Stars[0], school.Stars[1], seed + n, 2700, School.Heat, null);
                lock (gate)
                {
                    if (f.Winner == side) won++;
                    report.Seconds += f.Tick / 30.0 / rounds;
                    for (int m = 0; m < 17; m++)
                    {
                        report.Dealt[m] += f.Crabs[side].Dealt[m] / rounds;
                        report.Taken[m] += f.Crabs[1 - side].Dealt[m] / rounds;
                        report.Used[m] += (f.Crabs[side].Flair >> m & 1) / (double)rounds;
                        report.RivalUsed[m] += (f.Crabs[1 - side].Flair >> m & 1) / (double)rounds;
                    }
                }
            });
            report.WinRate = won / (double)rounds;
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
            for (int m = 0; m < 17; m++) if (v[m] > 0.004) parts.Add(((Move)m).ToString().ToLowerInvariant() + " " + v[m].ToString(format, CultureInfo.InvariantCulture));
            return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
        }

        // What to practise next, or null when the model cannot be reached.
        public Lessons Plan(int side, Report r)
        {
            if (Model == "") { Trouble = "none, the crabs practise alone"; return null; }
            string name = Show.Names[side], other = Show.Names[1 - side];
            string system = "You train a crab for one-on-one fights on an open floor. Its own small brain learns by practice; you decide what practice rewards. "
                + "Moves: slash and thrust (spear, close), stomp (landing a jump on the other), gun, bow, bomb and smash (hammer) need a weapon picked up first (grab). "
                + "Magic: fire, ice (freezes), bolt (lightning), meteor (big, slow), gust (pushes, blows shots back), blink (teleport behind), wall (ice wall for cover), heal (five seconds, lost if hit). "
                + "block is raising a guard. For every move give a weight from 0 (ignore) to 3 (practise hard); 1 is usual. haste is 0 (patient) to 2 (end fights fast). "
                + "People watch these fights and love variety, above all guns, bombs and ice: never put gun, bomb, ice, grab or heal under 1, and do not put everything on one move. "
                + "Fights are mostly won by spear hits (slash, thrust) and by blocking theirs, so do not drop those when losing; a winning rival's habits are worth copying. "
                + "Weights share one budget: raising some lowers the rest. Raise what would beat this rival or is neglected but strong, lower what is overused or fails. Vary your plan if the last one did not help. "
                + "note is what you call out to the crab: at most six plain words.";
            string ask = "Your crab is " + name + ". Against " + other + " it wins " + r.WinRate.ToString("0%", CultureInfo.InvariantCulture)
                + " of rounds; a round lasts " + r.Seconds.ToString("0") + " seconds and each has " + Fight.HpMax + " health.\n"
                + "Damage it deals per round: " + Per(r.Dealt, "0.0") + ".\nDamage it takes per round: " + Per(r.Taken, "0.0") + ".\n"
                + "Share of rounds in which it pulls off each move: " + Per(r.Used, "0%") + ".\nThe same for " + other + ": " + Per(r.RivalUsed, "0%") + ".\n"
                + (history[side] == "" ? "This is your first plan for it." : "Your last plan: " + history[side]);
            var number = new Dictionary<string, object> { { "type", "number" }, { "minimum", 0 }, { "maximum", 3 } };
            string[] moves = Enumerable.Range(0, 17).Select(m => ((Move)m).ToString().ToLowerInvariant()).ToArray();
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
                history[side] = "note \"" + plan.Note + "\", weights " + string.Join(", ", Enumerable.Range(0, 17).Select(m => moves[m] + " " + plan.Worth[m].ToString("0.#", CultureInfo.InvariantCulture)))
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
            for (int m = 0; m < 17; m++)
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
