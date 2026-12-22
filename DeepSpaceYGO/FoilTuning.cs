using System;
using Newtonsoft.Json.Linq;

namespace DeepSpaceYGO
{
    /// <summary>
    /// Atomic parse of foil_tuning.json. Invalid JSON / bad types throw — caller keeps last valid set.
    /// Strength fields intentionally allow 0.0 so layers can be zeroed for hot-reload checks.
    /// </summary>
    internal sealed class FoilTuning
    {
        internal struct RankTune
        {
            public float FoilStrength;
            public float FoilTiling;
            public float RainbowStrength;
            public float SparkleStrength;
            public float BandWidth;
            public float TextBoxMask;
            public float NameTintStrength;
            public float BorderBoost;
            public float SpecStrength;
            public float AnisoSharpness;
            public float V4Saturation;
            public float V4Direction;
            public float V4Coupling;
            public float RestMix;
        }

        public bool Enabled = true;
        public float TiltSensitivity = 1f;
        public float Rank1NameStrength = 1f;
        public float Rank4CrBorder = 1f;
        /// <summary>0=off; 1=UV/rank; 2=structL; 3=gate; 4=tilt; 5=weight; 6=foilSrc; 7=contrib.</summary>
        public float DebugView = 0f;
        public RankTune Rank5;
        public RankTune Rank6;
        public RankTune Rank7;

        FoilTuning() { }

        public static FoilTuning Defaults()
        {
            return new FoilTuning
            {
                Enabled = true,
                TiltSensitivity = 1f,
                Rank1NameStrength = 1f,
                Rank4CrBorder = 1f,
                DebugView = 0f,
                Rank5 = new RankTune
                {
                    FoilStrength = 1.0f,
                    FoilTiling = 1.35f,
                    RainbowStrength = 0.85f,
                    SparkleStrength = 2.0f,
                    BandWidth = 0.07f,
                    TextBoxMask = 0.35f,
                    NameTintStrength = 1.0f,
                    BorderBoost = 0.0f,
                    SpecStrength = 1.2f,
                    AnisoSharpness = 3.8f,
                    V4Saturation = 0.65f,
                    V4Direction = 1.0f,
                    V4Coupling = 1.5f,
                    RestMix = 0.42f
                },
                Rank6 = new RankTune
                {
                    FoilStrength = 1.0f,
                    FoilTiling = 1.3f,
                    RainbowStrength = 1.2f,
                    SparkleStrength = 1.68f,
                    BandWidth = 0.07f,
                    TextBoxMask = 0.35f,
                    NameTintStrength = 1.0f,
                    BorderBoost = 0.0f,
                    SpecStrength = 1.07f,
                    AnisoSharpness = 4.0f,
                    V4Saturation = 1.02f,
                    V4Direction = 1.0f,
                    V4Coupling = 1.0f,
                    RestMix = 0.42f
                },
                Rank7 = new RankTune
                {
                    FoilStrength = 1.0f,
                    FoilTiling = 1.3f,
                    RainbowStrength = 0.83f,
                    SparkleStrength = 2.0f,
                    BandWidth = 0.07f,
                    TextBoxMask = 0.35f,
                    NameTintStrength = 1.0f,
                    BorderBoost = 1.0f,
                    SpecStrength = 0.92f,
                    AnisoSharpness = 3.6f,
                    V4Saturation = 1.27f,
                    V4Direction = 1.0f,
                    V4Coupling = 1.0f,
                    RestMix = 0.44f
                }
            };
        }

        public RankTune ForRank(int rank)
        {
            if (rank == 5) return Rank5;
            if (rank == 6) return Rank6;
            if (rank >= 7) return Rank7;
            return default;
        }

        public FoilTuning(string json)
        {
            var d = Defaults();
            Enabled = d.Enabled;
            TiltSensitivity = d.TiltSensitivity;
            Rank1NameStrength = d.Rank1NameStrength;
            Rank4CrBorder = d.Rank4CrBorder;
            DebugView = d.DebugView;
            Rank5 = d.Rank5;
            Rank6 = d.Rank6;
            Rank7 = d.Rank7;
            if (string.IsNullOrWhiteSpace(json))
                throw new FormatException("missing or empty foil_tuning.json");

            JObject root;
            try { root = JObject.Parse(json); }
            catch (Exception ex) { throw new FormatException("JSON parse: " + ex.Message); }

            if (root["enabled"] != null)
                Enabled = ReadBool(root, "enabled");

            if (root["rank1_r"] is JObject r1)
                Rank1NameStrength = OptFloat(r1, "rank1_r", "nameTintStrength", Rank1NameStrength, 0f, 2f);
            else if (root["rank1_r"] != null)
                Rank1NameStrength = ReadFloat(root, "rank1_r", 0f, 2f);

            if (root["rank4_cr_border"] != null)
                Rank4CrBorder = ReadFloat(root, "rank4_cr_border", 0f, 2f);

            if (root["global"] is JObject g)
            {
                if (g["tiltSensitivity"] != null)
                    TiltSensitivity = ReadFloat(g, "tiltSensitivity", 0f, 3f);
                if (g["debugView"] != null)
                    DebugView = ReadFloat(g, "debugView", 0f, 10f);
            }

            if (root["rank5_ser"] is JObject r5) Rank5 = ReadRank(r5, "rank5_ser", Rank5);
            else if (root["rank5_ser"] != null) throw new FormatException("rank5_ser must be an object");

            if (root["rank6_20th"] is JObject r6) Rank6 = ReadRank(r6, "rank6_20th", Rank6);
            else if (root["rank6_20th"] != null) throw new FormatException("rank6_20th must be an object");

            if (root["rank7_25th"] is JObject r7) Rank7 = ReadRank(r7, "rank7_25th", Rank7);
            else if (root["rank7_25th"] != null) throw new FormatException("rank7_25th must be an object");
        }

        static RankTune ReadRank(JObject o, string path, RankTune fallback)
        {
            var t = fallback;
            t.FoilStrength = OptFloat(o, path, "foilStrength", t.FoilStrength, 0f, 2f);
            t.FoilTiling = OptFloat(o, path, "foilTiling", t.FoilTiling, 0f, 12f);
            t.RainbowStrength = OptFloat(o, path, "rainbowStrength", t.RainbowStrength, 0f, 2f);
            t.SparkleStrength = OptFloat(o, path, "sparkleStrength", t.SparkleStrength, 0f, 2f);
            t.BandWidth = OptFloat(o, path, "bandWidth", t.BandWidth, 0f, 0.5f);
            t.TextBoxMask = OptFloat(o, path, "textBoxMask", t.TextBoxMask, 0f, 1f);
            t.NameTintStrength = OptFloat(o, path, "nameTintStrength", t.NameTintStrength, 0f, 2f);
            t.BorderBoost = OptFloat(o, path, "borderBoost", t.BorderBoost, 0f, 2f);
            t.SpecStrength = OptFloat(o, path, "specStrength", t.SpecStrength, 0f, 2f);
            t.AnisoSharpness = OptFloat(o, path, "anisoSharpness", t.AnisoSharpness, 0.5f, 12f);
            t.V4Saturation = OptFloat(o, path, "v4Saturation", t.V4Saturation, 0f, 2f);
            t.V4Direction = OptFloat(o, path, "v4Direction", t.V4Direction, 0f, 2f);
            t.V4Coupling = OptFloat(o, path, "v4Coupling", t.V4Coupling, 0f, 2f);
            t.RestMix = OptFloat(o, path, "restMix", t.RestMix, 0f, 1f);
            return t;
        }

        static float OptFloat(JObject o, string path, string key, float fallback, float min, float max)
        {
            if (o[key] == null) return fallback;
            return ReadFloat(o, key, min, max, path + "." + key);
        }

        static float ReadFloat(JObject o, string key, float min, float max, string path = null)
        {
            path ??= key;
            var tok = o[key];
            if (tok == null || (tok.Type != JTokenType.Integer && tok.Type != JTokenType.Float))
                throw new FormatException("expected number at " + path);
            float v = (float)tok;
            if (float.IsNaN(v) || float.IsInfinity(v) || v < min || v > max)
                throw new FormatException("out of range [" + min + "," + max + "]: " + path + "=" + v);
            return v;
        }

        static bool ReadBool(JObject o, string key)
        {
            var tok = o[key];
            if (tok == null || tok.Type != JTokenType.Boolean)
                throw new FormatException("expected bool at " + key);
            return (bool)tok;
        }
    }
}
