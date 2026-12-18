using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeepSpaceTCG
{
    internal sealed class Card
    {
        public readonly string Id, Type, Rarity, TexturePath;
        public string Name { get; private set; }
        public string Series { get; private set; } = "";
        public string Description { get; private set; } = "";
        internal void Localize(string name,string series) { Name=name; Series=series; }
        public readonly int BasePrice, Weight;

        public Card(string[] fields, int price)
        {
            Id = fields[0];
            Name = fields[1];
            Type = fields[2];
            Rarity = fields[3];
            BasePrice = price;
            Weight = int.Parse(fields[5], CultureInfo.InvariantCulture);
            TexturePath = fields.Length >= 7 ? fields[6] : "";
            Description = fields.Length >= 8 ? fields[7] : "";
        }

        public override string ToString() => $"{Rarity} {Name}({Type})";
    }

    internal sealed class CardPool
    {
        public static readonly string[] Grades = { "C", "U", "R", "RR", "AR", "SR", "SAR", "UR" };
        private readonly List<Card>[] groups = Array.ConvertAll(Grades, _ => new List<Card>());
        private readonly int[] totals = new int[Grades.Length];
        // Legacy and developer tables use 10,000 tickets. Release odds need ppm precision.
        private int slotScale;
        private readonly int[,] thresholds = new int[5, Grades.Length];
        private readonly List<Card> cardsByIndex = new List<Card>();
        public IReadOnlyList<Card> Cards => cardsByIndex;
        public Deck[] Decks { get; private set; }
        public void SetDecks(DeckList list) =>
            Decks=(list??throw new FormatException("missing decks.json")).Validate(this);
        public int Count => cardsByIndex.Count;
        private readonly Dictionary<string,Card> byId=new Dictionary<string,Card>(StringComparer.Ordinal);
        public Card Find(string id) => id!=null && byId.TryGetValue(id,out var card)?card:null;
        public static int Rank(Card card) => Array.IndexOf(Grades, card.Rarity);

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
                int expectedCols = hasDesc ? 8 : (mapped ? 7 : 6);
                if ((f.Length != 6 && f.Length != expectedCols) || !Number(f[5], out int weight) || weight <= 0 ||
                    f[0].Length == 0 || f[1].Length == 0 || f[2].Length != 1 ||
                    !"草火水雷超斗恶钢龙无".Contains(f[2]) || !Number(f[4], out int price) || price <= 0)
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
                    thresholds[s,g] = total += weight;
                }
                if (s==0 && (total==10_000 || total==1_000_000)) slotScale=total;
                if (slotScale==0 || total!=slotScale)
                    throw new FormatException($"slots.csv slot {s+1}: all rows must total 10000 or all 1000000");
            }
        }

        public Card DrawGrade(int grade, Random random)
        {
            int ticket = random.Next(totals[grade]);
            foreach (var card in groups[grade])
                if ((ticket -= card.Weight) < 0) return card;
            throw new InvalidOperationException("Invalid card weight");
        }

        // One independent challenger at most. Equal market totals keep the first draw.
        public Card[] DrawWithLuck(Random random, int luck, Market market, League league)
        {
            var first=Draw(random);
            if(luck==0 || random.NextDouble()>=Math.Min(1d,Math.Abs((double)luck)/100d)) return first;
            var second=Draw(random);
            long Value(Card[] cards)
            {
                long total=0;
                foreach(var card in cards)
                    total+=market.Price(card,market.Premium(league.StatusOf(card,this)));
                return total;
            }
            long difference=Value(second)-Value(first);
            return (luck>0 ? difference>0 : difference<0) ? second : first;
        }

        public Card[] Draw(Random random)
        {
            var pack = new Card[5];
            for (int s = 0; s < pack.Length; s++)
            {
                int roll = random.Next(slotScale);
                int grade = 0;
                while (roll >= thresholds[s,grade]) grade++;
                pack[s] = DrawGrade(grade, random);
            }
            return pack;
        }
    }
}

