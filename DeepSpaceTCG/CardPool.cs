using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeepSpaceTCG
{
    internal sealed class Card
    {
        public readonly string Id, Type, Rarity, TexturePath;
        // Canonical name is used by saves, deck legality and market grouping.
        public string DisplayName => LocalizationManager.Get("cards",Id,Name);
        internal Expansion Expansion;
        public string DisplaySeries => Expansion?.Title ?? LocalizationManager.Get("cards",Id+".series",Series);
        public string Name { get; private set; }
        private string series = "";
        public string Series { get => Expansion?.NameZh ?? series; private set => series=value; }
        public string Description { get; private set; } = "";
        public string DisplayDescription => LocalizationManager.Get("cards",Id+".desc",Description);
        internal void Localize(string name,string series) { Name=name; Series=series; }
        public readonly int BasePrice, Weight;

        public Card(string[] fields, int price)
        {
            Id = fields[0];
            Name = LocalizationManager.Get("cards",fields[1],fields[1]);
            Type = fields[2];
            Rarity = fields[3];
            BasePrice = price;
            Weight = int.Parse(fields[5], CultureInfo.InvariantCulture);
            TexturePath = fields.Length >= 7 ? fields[6] : "";
            Description = fields.Length >= 8 ? LocalizationManager.Get("cards",fields[7],fields[7]) : "";
        }

        public override string ToString() => $"{Rarity} {Name}({Type})";

        // Display-only stand-in. Never inserted into CardPool and never written back to storage.
        internal static Card CreateUnresolved(string cardId, string reason)
        {
            string id = string.IsNullOrEmpty(cardId) ? "?" : cardId;
            string label = string.IsNullOrEmpty(reason) ? id : reason;
            return new Card(new[] { id, label, "", "", "0", "0", "", label }, 0).MarkUnresolved();
        }

        internal bool Unresolved { get; private set; }

        internal Card MarkUnresolved()
        {
            Unresolved = true;
            return this;
        }
    }

    internal sealed class CardPool
    {
        public static readonly string[] Grades = { "C", "U", "R", "RR", "AR", "SR", "SAR", "UR" };
        private readonly List<Card>[] groups = Array.ConvertAll(Grades, _ => new List<Card>());
        private readonly int[] totals = new int[Grades.Length];
        // Legacy and developer tables use 10,000 tickets. Release odds need ppm precision.
        private int slotScale;
        private readonly int[,] slotWeights = new int[5, Grades.Length];
        private readonly int[,] thresholds = new int[5, Grades.Length];
        private readonly List<Card> cardsByIndex = new List<Card>();
        public IReadOnlyList<Card> Cards => cardsByIndex;
        public Deck[] Decks { get; private set; }
        public void SetDecks(DeckList list) =>
            Decks=(list??throw new FormatException("missing decks.json")).Validate(this);
        public int Count => cardsByIndex.Count;
        private readonly Dictionary<string,Card> byId=new Dictionary<string,Card>(StringComparer.Ordinal);
        public Card Find(string id) => id!=null && byId.TryGetValue(id,out var card)?card:null;
        public static int Rank(Card card) => card == null ? -1 : Array.IndexOf(Grades, card.Rarity);

        private static string[] Lines(string csv, string file, string header)
        {
            if (string.IsNullOrWhiteSpace(csv)) throw new FormatException(file + " missing or empty");
            var lines = csv.TrimStart('\uFEFF').TrimEnd('\r', '\n').Replace("\r\n", "\n").Split('\n');
            if (lines[0] != header) throw new FormatException(file + " expected " + header);
            return lines;
        }

        private static bool Number(string text, out int value) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

        // Optional local catalog. Never fetch the URL column; IDs, weights and prices stay in cards.csv.
        public int ReadNames(string csv)
        {
            if(string.IsNullOrWhiteSpace(csv)) return 0;
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var line in csv.TrimStart('\uFEFF').Split('\n'))
            {
                var f=line.Trim().Split(',');
                if(f.Length<4 || f[1].Trim().Length==0) continue;
                var c=Find(f[0].Trim());
                if(c==null || c.Rarity!=f[3].Trim() || !seen.Add(c.Id)) continue;
                c.Localize(f[1].Trim(),f[2].Trim());
            }
            return seen.Count;
        }

        static readonly string[] TypeIds={"grass","fire","water","lightning","psychic","fighting","dark","steel","dragon","colorless","other"};

        public CardPool(string cards, string slots)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            const string header = "id,name,type,rarity,base_price,weight";
            string trimmed = cards?.TrimStart('\uFEFF') ?? "";
            bool hasDesc = trimmed.StartsWith(header + ",texture_path,description", StringComparison.Ordinal);
            bool mapped = hasDesc || trimmed.StartsWith(header + ",texture_path", StringComparison.Ordinal);
            string expectedHeader = hasDesc ? header + ",texture_path,description" : (mapped ? header + ",texture_path" : header);
            var lines = Lines(cards, "cards.csv", expectedHeader);
            for (int i = 1; i < lines.Length; i++)
            {
                var f = Array.ConvertAll(hasDesc ? lines[i].Split(',', 8) : lines[i].Split(','), s => s.Trim());
                int typeIndex = f.Length>2 ? Array.IndexOf(TypeIds,f[2]) : -1;
                if(typeIndex>=0) f[2]="草火水雷超斗恶钢龙无其"[typeIndex].ToString();
                int expectedCols = hasDesc ? 8 : (mapped ? 7 : 6);
                if ((f.Length != 6 && f.Length != expectedCols) || !Number(f[5], out int weight) || weight <= 0 ||
                    f[0].Length == 0 || f[1].Length == 0 || f[2].Length != 1 ||
                    !"草火水雷超斗恶钢龙无其".Contains(f[2]) || !Number(f[4], out int price) || price <= 0)
                    throw new FormatException($"cards.csv line {i+1}: invalid card");
                int grade = Array.IndexOf(Grades, f[3]);
                if (grade < 0 || !ids.Add(f[0]))
                    throw new FormatException($"cards.csv line {i+1}: unknown rarity or duplicate ID {f[0]}");
                var card = new Card(f, price);
                totals[grade] = checked(totals[grade] + weight);
                groups[grade].Add(card);
                cardsByIndex.Add(card);
                byId.Add(card.Id,card);
            }
            for (int g = 0; g < Grades.Length; g++)
                if (groups[g].Count == 0) throw new FormatException("cards.csv missing " + Grades[g]);

            lines = Lines(slots, "slots.csv", "slot," + string.Join(",", Grades));
            if (lines.Length != 6) throw new FormatException("slots.csv expected 5 slots");
            for (int s = 0; s < 5; s++)
            {
                var f = lines[s+1].Split(',');
                if (f.Length != Grades.Length + 1 || f[0] != (s+1).ToString())
                    throw new FormatException($"slots.csv line {s+2}: invalid slot");
                int total = 0;
                for (int g = 0; g < Grades.Length; g++)
                {
                    bool allowed = s >= 3 || g < 2;
                    if (!Number(f[g+1], out int weight) || weight > 1_000_000 || (!allowed && weight != 0))
                        throw new FormatException($"slots.csv slot {s+1}: invalid {Grades[g]} weight");
                    slotWeights[s,g] = weight;
                    thresholds[s,g] = total += weight;
                }
                if (s==0 && (total==10_000 || total==1_000_000)) slotScale=total;
                if (slotScale==0 || total!=slotScale)
                    throw new FormatException($"slots.csv slot {s+1}: all rows must total 10000 or all 1000000");
            }
        }

        // Merge only the lookup and album indexes. Slot weights and draw groups stay local.
        internal void Merge(CardPool expansion)
        {
            foreach(var card in expansion.Cards)
            {
                byId.Add(card.Id,card);
                cardsByIndex.Add(card);
            }
        }

        private CardPool() { }

        internal CardPool CreateSubset(Func<Card, bool> predicate)
        {
            if (predicate == null) return null;
            var sub = new CardPool { slotScale = slotScale };
            for (int s = 0; s < 5; s++)
            for (int g = 0; g < Grades.Length; g++)
            {
                sub.slotWeights[s, g] = slotWeights[s, g];
                sub.thresholds[s, g] = thresholds[s, g];
            }
            foreach (var card in cardsByIndex)
            {
                if (card.Expansion != null || !predicate(card)) continue;
                int grade = Rank(card);
                if (grade < 0) continue;
                sub.totals[grade] = checked(sub.totals[grade] + card.Weight);
                sub.groups[grade].Add(card);
                sub.cardsByIndex.Add(card);
                sub.byId[card.Id] = card;
            }
            for (int g = 0; g < Grades.Length; g++)
                if (sub.groups[g].Count == 0) return null;
            return sub;
        }

        public Card DrawGrade(int grade, Random random) => DrawGrade(grade, random, null);

        public Card DrawGrade(int grade, Random random, Func<Card, bool> allow)
        {
            if (allow == null)
            {
                int ticket = random.Next(totals[grade]);
                foreach (var card in groups[grade])
                    if ((ticket -= card.Weight) < 0) return card;
                throw new InvalidOperationException("Invalid card weight");
            }
            int allowed = 0;
            foreach (var card in groups[grade])
                if (allow(card)) allowed += card.Weight;
            if (allowed > 0)
            {
                int ticket = random.Next(allowed);
                foreach (var card in groups[grade])
                    if (allow(card) && (ticket -= card.Weight) < 0) return card;
            }
            int fallback = 0;
            foreach (var card in cardsByIndex)
                if (allow(card)) fallback += Math.Max(1, card.Weight);
            if (fallback <= 0) throw new InvalidOperationException("No allowed cards");
            int pick = random.Next(fallback);
            foreach (var card in cardsByIndex)
                if (allow(card) && (pick -= Math.Max(1, card.Weight)) < 0) return card;
            throw new InvalidOperationException("Invalid allowed card weight");
        }

        internal double[] SlotBaseWeights(int slot)
        {
            var row = new double[Grades.Length];
            for (int g = 0; g < Grades.Length; g++) row[g] = slotWeights[slot, g];
            return row;
        }

        internal static double[] ApplyExtraMultipliers(double[] probabilities, double[] extra)
        {
            if (probabilities == null) return Array.Empty<double>();
            if (extra == null) return probabilities;
            var weighted = new double[Grades.Length];
            double sum = 0d;
            for (int g = 0; g < Grades.Length; g++)
            {
                double p = g < probabilities.Length ? probabilities[g] : 0d;
                double m = g < extra.Length && extra[g] > 0d ? extra[g] : 1d;
                weighted[g] = p * m;
                sum += weighted[g];
            }
            if (sum <= 0d) return probabilities;
            for (int g = 0; g < Grades.Length; g++) weighted[g] /= sum;
            return weighted;
        }

        private static int PickWeightedGrade(double[] weights, Random random)
        {
            double total = 0d;
            int lastPositive = Grades.Length - 1;
            for (int g = 0; g < Grades.Length && g < weights.Length; g++)
            {
                if (weights[g] > 0d)
                {
                    total += weights[g];
                    lastPositive = g;
                }
            }
            if (total <= 0d) throw new InvalidOperationException("Invalid grade weights");
            double roll = random.NextDouble() * total;
            for (int g = 0; g < Grades.Length && g < weights.Length; g++)
            {
                double wg = weights[g];
                if (wg > 0d && (roll -= wg) < 0d) return g;
            }
            return lastPositive;
        }

        public Card[] DrawIndependent(int count, int[] gradeWeights, Random random, int luck = 0)
        {
            var baseW = new double[Grades.Length];
            double total = 0d;
            for (int g = 0; g < Grades.Length && g < gradeWeights.Length; g++)
                if (gradeWeights[g] > 0) { baseW[g] = gradeWeights[g]; total += gradeWeights[g]; }
            if (total <= 0d) throw new InvalidOperationException("Invalid premium pack weights");
            var effective = LuckMath.ApplyWeights(baseW, luck);
            var hand = new Card[Math.Max(1, count)];
            for (int i = 0; i < hand.Length; i++)
                hand[i] = DrawGrade(PickWeightedGrade(effective, random), random);
            return hand;
        }

        public Card[] DrawWithLuck(Random random, int luck, Market market, League league, double[] extraMultipliers = null, CardPool marketPool = null)
        {
            if (luck == 0 && extraMultipliers == null) return Draw(random);
            return DrawAdjusted(random, luck, extraMultipliers);
        }

        public Card[] DrawSrPack(Random random, int luck = 0)
        {
            var pack = luck == 0 ? Draw(random) : DrawAdjusted(random, luck, null);
            pack[4] = DrawGrade(Array.IndexOf(Grades, "SR"), random);
            return pack;
        }

        public Card[] DrawAdjusted(Random random, int luck, double[] extraMultipliers = null)
        {
            var pack = new Card[5];
            for (int s = 0; s < pack.Length; s++)
            {
                var adjusted = ApplyExtraMultipliers(LuckMath.ApplyWeights(SlotBaseWeights(s), luck), extraMultipliers);
                pack[s] = DrawGrade(PickWeightedGrade(adjusted, random), random);
            }
            return pack;
        }

        public Card[] Draw(Random random, double[] highMultipliers = null)
        {
            var pack = new Card[5];
            if (highMultipliers == null)
            {
                for (int s = 0; s < pack.Length; s++)
                {
                    int roll = random.Next(slotScale);
                    int grade = 0;
                    while (roll >= thresholds[s,grade]) grade++;
                    pack[s] = DrawGrade(grade, random);
                }
                return pack;
            }
            for (int s = 0; s < pack.Length; s++)
            {
                var adjusted = ApplyExtraMultipliers(LuckMath.ApplyWeights(SlotBaseWeights(s), 0), highMultipliers);
                pack[s] = DrawGrade(PickWeightedGrade(adjusted, random), random);
            }
            return pack;
        }
    }
}

