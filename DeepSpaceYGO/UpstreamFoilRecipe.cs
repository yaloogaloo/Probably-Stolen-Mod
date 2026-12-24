using UnityEngine;

namespace DeepSpaceYGO
{
    /// <summary>
    /// Upstream rarity recipes for ranks 2-7. Numbers follow the fixed commit
    /// after pipeline default overrides (glitter 46, emboss detail 52).
    /// </summary>
    internal static class UpstreamFoilRecipe
    {
        internal struct Layer
        {
            public int Mode;
            public bool Additive;
            public Vector4 P0;
            public Vector4 P1;
            public Vector4 P2;
            public Vector4 Col;
        }

        internal static bool UsesUpstream(int rank) => rank >= 2 && rank <= 7;

        internal static Layer[] ForRank(int rank) => For(rank, 0);

        internal static Layer[] For(int rank, int print)
        {
            if (print == 1 && rank == 5) return Hr;
            if (print == 2 && rank == 6) return Cr;
            if (print == 3 && rank == 7) return Starlight;
            switch (rank)
            {
                case 2: return Sr;
                case 3: return Ur;
                case 4: return Utr;
                case 5: return Ser;
                case 6: return Ser20;
                case 7: return Gscr;
                default: return Ser;
            }
        }

        static Layer Craft(int mode, bool additive, Vector4 p0, Vector4 p1, Vector4 p2, Vector4 col)
        {
            return new Layer { Mode = mode, Additive = additive, P0 = p0, P1 = p1, P2 = p2, Col = col };
        }

        static readonly Vector4 White = new Vector4(1f, 1f, 1f, 1f);
        static readonly Vector4 Gold = new Vector4(1f, 0.80f, 0.34f, 1f);
        static readonly Vector4 GoldLight = new Vector4(1f, 0.90f, 0.58f, 1f);
        static readonly Vector4 Red = new Vector4(0.90f, 0.13f, 0.16f, 1f);
        static readonly Vector4 Silver = new Vector4(0.86f, 0.90f, 0.97f, 1f);

        static Layer Holo(float str, float sel) => Craft(3, false,
            new Vector4(str, 3.2f, 3.0f, 0.55f),
            new Vector4(0f, 1.35f, 0.55f, sel),
            new Vector4(0.05f, 1f, 0f, 0f), White);

        static Layer Gloss(float str, float sel) => Craft(4, true,
            new Vector4(str, 2.4f, 9.0f, 0.85f),
            new Vector4(2.2f, 0f, 0f, sel),
            Vector4.zero, White);

        static Layer Name(Vector4 col, float contrast) => Craft(5, false,
            new Vector4(1f, contrast, 0f, 0f),
            new Vector4(14f, 0.02f, 0f, 0f),
            Vector4.zero, col);

        static Layer Emboss(float str, float sel, float metal) => Craft(6, false,
            new Vector4(str, 2.35f, metal, 0.55f),
            new Vector4(sel, 52f, 0.62f, 0f),
            Vector4.zero, GoldLight);

        static Layer Diagonal(float str, float sel) => Craft(1, false,
            new Vector4(str, 26f, 0.55f, 0.35f),
            new Vector4(0.7854f, 1.20f, 0.35f, sel),
            Vector4.zero, White);

        static Layer Glitter(float str) => Craft(2, true,
            new Vector4(str, 46f, 0.30f, 6.0f),
            Vector4.zero, Vector4.zero, White);

        static Layer Metal(float str, float sel, float brush, float keep) => Craft(7, false,
            new Vector4(str, brush, 0.25f, 0.35f),
            new Vector4(sel, 1.2f, keep, 0f),
            Vector4.zero, Gold);

        static Layer Stamp20() => Craft(8, false,
            new Vector4(0.85f, 0.115f, 0f, 4f),
            new Vector4(1f, 0f, 0f, 0f),
            new Vector4(0.05f, 0.12f, 0f, 0f), GoldLight);

        static Layer Ghost() => Craft(9, false,
            new Vector4(1.0f, 0.55f, 0.85f, 0.85f),
            new Vector4(1f, 0.85f, 3.2f, 0.15f),
            new Vector4(1.1f, 0.05f, 0f, 0f), Silver);

        static Layer EmbossSilver(float str, float sel, float metal) => Craft(6, false,
            new Vector4(str, 2.35f, metal, 0.55f),
            new Vector4(sel, 52f, 0.62f, 0f),
            Vector4.zero, Silver);

        static Layer Rainbow(float str, float sel, float sat) => Craft(10, false,
            new Vector4(str, sat, 0.85f, 0f),
            new Vector4(sel, 0f, 0f, 0f),
            Vector4.zero, White);

        static Layer Parallel(float str, float sel, float freq, float angle) => Craft(11, false,
            new Vector4(str, freq, 2.2f, 0.35f),
            new Vector4(1.1f, 1.60f, angle, sel),
            Vector4.zero, White);

        static Layer ArtHolo(float str, float sel, float scale) => Craft(3, false,
            new Vector4(str, scale, 3.0f, 0.55f),
            new Vector4(0f, 1.35f, 0.55f, sel),
            new Vector4(0.05f, 1f, 0f, 0f), White);

        static readonly Layer[] Sr =
        {
            Holo(0.95f, 1f), Gloss(0.16f, 1f), Holo(0.50f, 13f)
        };

        static readonly Layer[] Ur =
        {
            Holo(1.0f, 1f), Gloss(0.14f, 1f), Holo(0.50f, 13f), Name(Gold, 1.0f)
        };

        static readonly Layer[] Utr =
        {
            Emboss(0.95f, 1f, 0.40f),
            Emboss(0.75f, 3f, 0.80f),
            Emboss(0.45f, 8f, 0.80f),
            Emboss(0.62f, 13f, 0.62f)
        };

        static readonly Layer[] Ser =
        {
            Diagonal(0.95f, 10f), Diagonal(0.50f, 13f), Glitter(0.22f)
        };

        static readonly Layer[] Ser20 =
        {
            Diagonal(0.90f, 0f), Name(Red, 0.5f), Stamp20(), Glitter(0.16f)
        };

        static readonly Layer[] Gscr =
        {
            Metal(0.95f, 6f, 55f, 0.10f),
            Metal(0.62f, 1f, 70f, 0.78f),
            Diagonal(0.80f, 0f),
            Name(Gold, 1.0f)
        };

        static readonly Layer[] Hr =
        {
            Ghost(),
            EmbossSilver(0.60f, 1f, 0.40f)
        };

        static readonly Layer[] Cr =
        {
            Rainbow(0.62f, 6f, 0.55f),
            Rainbow(0.26f, 1f, 0.45f)
        };

        static readonly Layer[] Starlight =
        {
            Parallel(0.85f, 0f, 120f, 1.5708f),
            ArtHolo(0.45f, 0f, 4.0f),
            Glitter(0.30f)
        };
    }
}
