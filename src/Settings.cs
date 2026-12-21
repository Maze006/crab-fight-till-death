// What is remembered from one start to the next, in a small text file.
using System;
using System.Globalization;
using System.IO;

namespace CrabFight
{
    public sealed class Settings
    {
        public double Scale;
        public bool IsOnTop = true, IsLearning = true;
        public int WinsA, WinsB;
        public string Model = "qwen3.5:9b"; // the trainer; any model Ollama has will do
        readonly string path;

        // `usual` is the size to begin with, in screen pixels to an art pixel.
        public Settings(string path, double usual = 6)
        {
            this.path = path;
            Scale = usual;
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path))
            {
                string[] pair = line.Split('=');
                double v;
                if (pair.Length == 2 && pair[0] == "trainer") Model = pair[1];
                if (pair.Length != 2 || !double.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                if (pair[0] == "size" && v >= 2 && v <= 16) Scale = v;
                if (pair[0] == "ontop") IsOnTop = v != 0;
                if (pair[0] == "learn") IsLearning = v != 0;
                if (pair[0] == "orange") WinsA = (int)v;
                if (pair[0] == "blue") WinsB = (int)v;
            }
        }

        public void Save()
        {
            try
            {
                File.WriteAllLines(path, new[]
                {
                    "size=" + Scale.ToString(CultureInfo.InvariantCulture), "ontop=" + (IsOnTop ? 1 : 0), "learn=" + (IsLearning ? 1 : 0),
                    "orange=" + WinsA, "blue=" + WinsB, "trainer=" + Model
                });
            }
            catch (IOException) { } // the score is not worth stopping a fight over
            catch (UnauthorizedAccessException) { }
        }
    }
}
