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

        public Card DrawGrade(int grade, Random random)
        {
            int ticket = random.Next(totals[grade]);
            foreach (var card in groups[grade])
                if ((ticket -= card.Weight) < 0) return card;
            throw new InvalidOperationException("Invalid card weight");
        }

        // Positive luck boosts RR(+10%), AR(+15%), SR(+20%), SAR(+25%), UR(+25%) at full luck (100),
        // scaling linearly with luck/100 and absorbed proportionally by lower rarities.
        private static readonly double[] LuckHighBonuses = { 0d, 0d, 0d, 0.10d, 0.15d, 0.20d, 0.25d, 0.25d };

        internal static double[] BuildLuckMultipliers(int luck)
        {
            if (luck <= 0) return null;
            double t = Math.Min(1d, luck / 100d);
            var mult = new double[Grades.Length];
            for (int g = 0; g < Grades.Length; g++)
                mult[g] = 1d + LuckHighBonuses[g] * t;
            return mult;
        }

        internal static double[] CombineMultipliers(double[] a, double[] b)
        {
            if (a == null) return b;
            if (b == null) return a;
            var res = new double[Grades.Length];
            for (int g = 0; g < Grades.Length; g++) res[g] = a[g] * b[g];
            return res;
        }

        internal static double[] NormalizeBoostedWeights(double[] baseWeights, double[] highMults)
        {
            var w = new double[Grades.Length];
            double total = 0d;
            for (int g = 0; g < Grades.Length && g < baseWeights.Length; g++)
            {
                w[g] = baseWeights[g] > 0d ? baseWeights[g] : 0d;
                total += w[g];
            }
            if (total <= 0d || highMults == null) return w;

            double highSum = 0d;
            double lowBaseSum = 0d;
            for (int g = 0; g < Grades.Length; g++)
            {
                if (g >= 3)
                {
                    double m = g < highMults.Length && highMults[g] > 0d ? highMults[g] : 1d;
                    w[g] *= m;
                    highSum += w[g];
                }
                else
                {
                    lowBaseSum += w[g];
                }
            }

            if (lowBaseSum > 0d && highSum < total)
            {
                double lowScale = (total - highSum) / lowBaseSum;
                for (int g = 0; g < 3; g++) w[g] *= lowScale;
            }
            else
            {
                double curSum = highSum + lowBaseSum;
                if (curSum > 0d)
                {
                    double scale = total / curSum;
                    for (int g = 0; g < Grades.Length; g++) w[g] *= scale;
                }
            }
            return w;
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
            var effective = NormalizeBoostedWeights(baseW, BuildLuckMultipliers(luck));
            var hand = new Card[Math.Max(1, count)];
            for (int i = 0; i < hand.Length; i++)
                hand[i] = DrawGrade(PickWeightedGrade(effective, random), random);
            return hand;
        }

        // One independent challenger at most. Equal market totals keep the first draw.
        public Card[] DrawWithLuck(Random random, int luck, Market market, League league, double[] extraMultipliers = null, CardPool marketPool = null)
        {
            var mult = CombineMultipliers(BuildLuckMultipliers(luck), extraMultipliers);
            var first = Draw(random, mult);
            if(luck==0 || random.NextDouble()>=Math.Min(1d,Math.Abs((double)luck)/100d)) return first;
            var second = Draw(random, mult);
            long Value(Card[] cards)
            {
                long total=0;
                foreach(var card in cards)
                    total+=market.Price(card,market.Premium(league.StatusOf(card,marketPool ?? this)));
                return total;
            }
            long difference=Value(second)-Value(first);
            return (luck>0 ? difference>0 : difference<0) ? second : first;
        }

        public Card[] DrawSrPack(Random random)
        {
            var pack = Draw(random);
            pack[4] = DrawGrade(Array.IndexOf(Grades, "SR"), random);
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
            var row = new double[Grades.Length];
            for (int s = 0; s < pack.Length; s++)
            {
                for (int g = 0; g < Grades.Length; g++) row[g] = slotWeights[s,g];
                var adjusted = NormalizeBoostedWeights(row, highMultipliers);
                pack[s] = DrawGrade(PickWeightedGrade(adjusted, random), random);
            }
            return pack;
        }
    }
}

