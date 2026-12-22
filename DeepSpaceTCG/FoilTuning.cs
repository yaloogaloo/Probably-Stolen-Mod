using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace DeepSpaceTCG
{
    // Parsing is atomic: a partial write or a typo leaves the last valid set active.
    internal sealed class FoilTuning
    {
        internal static readonly string[] Fields = {
            "_EtchStrength", "_EtchScale", "_GlitterStrength",
            "_RainbowStrength", "_GoldTintStrength", "_HoloBlend",
            "_CustomReliefStrength",
            "_RRSweepPeak", "_RRSweepHalfWidth", "_RRSweepTextWeight"
        };
        readonly float[][] settings = new float[CardPool.Grades.Length][];
        public float[] Values(int rank) => settings[rank];

        public FoilTuning(string json)
        {
            // Baked defaults matching finalized foil_tuning.json (R..UR).
            settings[2] = new[] { .08f, 3.0f, .55f, .72f, .32f, .78f, 0f };
            settings[3] = new[] { .12f, 3.5f, .72f, .86f, .32f, .82f, 0f, .75f, .045f, .65f };
            settings[4] = new[] { .08f, 3.0f, .55f, .65f, .32f, .70f, 0f };
            settings[5] = new[] { .14f, 5.0f, .68f, .72f, .32f, .82f, .42f };
            settings[6] = new[] { .12f, 3.8f, .90f, .92f, .32f, .88f, .45f };
            settings[7] = new[] { .16f, 4.2f, .55f, .76f, .25f, .88f, .48f };
            if (json == null) return;
            foreach (var grade in JObject.Parse(json).Properties())
            {
                int rank = Array.IndexOf(CardPool.Grades, grade.Name);
                if (rank < 2 || !(grade.Value is JObject values))
                    throw new FormatException("Unknown foil grade or missing object: " + grade.Name);
                foreach (var property in values.Properties())
                {
                    int index = Array.IndexOf(Fields,property.Name);
                    if (index < 0 || index >= settings[rank].Length || (property.Value.Type != JTokenType.Integer && property.Value.Type != JTokenType.Float))
                        throw new FormatException("Invalid parameter: " + property.Path);
                    float value = (float)property.Value;
                    bool scale = property.Name == "_EtchScale";
                    if (float.IsNaN(value) || value < (scale ? .25f : property.Name == "_RRSweepHalfWidth" ? .001f : 0f) || value > (scale ? 12f : 1f))
                        throw new FormatException("Out of range: " + property.Path);
                    settings[rank][index] = value;
                }
            }
        }
    }
}
