using System;
using System.Collections.Generic;
using System.Globalization;

namespace DeepSpaceYGO
{
    internal enum FinishKind : byte
    {
        None = 0,
        CR = 1,
        HR = 2,
        GR = 3
    }

    internal sealed class Card
    {
        public readonly string Id, Type, Category, TexturePath;
        public string Name { get; private set; }
        public string Series { get; private set; } = "";
        public string Description { get; private set; } = "";
        /// <summary>Optional packed YGO setcodes parsed from cards.csv column 11.</summary>
        public int[] Setcodes { get; private set; } = Array.Empty<int>();
        internal void Localize(string name, string series) { Name = name; Series = series; }
        public string Rarity { get; private set; }
        public int BasePrice { get; private set; }
        /// <summary>Printed ATK parsed from the catalog stat line. Missing or ? is -1.</summary>
        public int Attack { get; private set; } = -1;
        public readonly int Weight;
        /// <summary>Bitmask of ranks (0..7) this card was really printed at.</summary>
        public readonly int AllowedMask;

        /// <summary>Catalog capability (may become CR/HR when printed at FinishBaseRank).</summary>
        public FinishKind CapabilityFinish { get; private set; }
        /// <summary>Stamped finish on a drawn/printed instance.</summary>
        public FinishKind SpecialFinish { get; private set; }
        public int FinishBaseRank { get; private set; } = -1;
        public float PriceMult { get; private set; } = 1f;
        public float DropWeightMult { get; private set; } = 1f;
        /// <summary>Persistent print version. Missing old-save data is Standard.</summary>
        public PrintKind Print { get; private set; }

        public Card(string[] fields, int price, int allowedMask, int[] setcodes = null)
        {
            Id = fields[0];
            Name = fields[1];
            Type = fields[2];
            Rarity = fields[3];
            BasePrice = price;
            Weight = int.Parse(fields[5], CultureInfo.InvariantCulture);
            TexturePath = fields.Length >= 7 ? fields[6] : "";
            Description = fields.Length >= 8 ? fields[7] : "";
            Category = fields.Length >= 10 && !string.IsNullOrEmpty(fields[9])
                ? fields[9]
                : (Type == "魔" ? "魔法" : Type == "罠" ? "陷阱" : "效果");
            AllowedMask = allowedMask;
            Setcodes = setcodes ?? Array.Empty<int>();
            Attack = ParseAttack(Description);
        }

        private Card(Card src, string rarity, int price, FinishKind finish)
        {
            Id = src.Id;
            Name = src.Name;
            Type = src.Type;
            Category = src.Category;
            Series = src.Series;
            Description = src.Description;
            Setcodes = src.Setcodes;
            Attack = src.Attack;
            TexturePath = src.TexturePath;
            Weight = src.Weight;
            AllowedMask = src.AllowedMask;
            CapabilityFinish = src.CapabilityFinish;
            FinishBaseRank = src.FinishBaseRank;
            PriceMult = src.PriceMult;
            DropWeightMult = src.DropWeightMult;
            Rarity = rarity;
            BasePrice = price;
            SpecialFinish = finish;
            Print = src.Print;
            Unresolved = src.Unresolved;
        }

        internal void BindSpecial(FinishKind finish, int baseRank, float priceMult, float dropMult)
        {
            CapabilityFinish = finish;
            FinishBaseRank = baseRank;
            PriceMult = priceMult <= 0f ? 1f : priceMult;
            DropWeightMult = dropMult <= 0f ? 1f : dropMult;
        }

        public bool AllowsRank(int rank) => rank >= 0 && rank < 8 && (AllowedMask & (1 << rank)) != 0;

        internal static int ParseAttack(string description)
        {
            if (string.IsNullOrEmpty(description)) return -1;
            int at = description.IndexOf("ATK", StringComparison.OrdinalIgnoreCase);
            if (at < 0) return -1;
            int i = at + 3;
            if (i >= description.Length || description[i] == '?') return -1;
            int value = 0;
            bool any = false;
            while (i < description.Length && description[i] >= '0' && description[i] <= '9')
            {
                any = true;
                value = checked(value * 10 + (description[i] - '0'));
                i++;
            }
            return any ? value : -1;
        }

        public bool IsSpecialPrint => Print != PrintKind.Standard;

        public FinishKind ActiveFinish => FinishKind.None;

        public string DisplayRarity
        {
            get
            {
                string mark = PrintIssue.Label(Print);
                return string.IsNullOrEmpty(mark) ? Rarity : Rarity + " · " + mark;
            }
        }

        public Card AsPrinted(int rank)
        {
            if (!AllowsRank(rank))
                throw new InvalidOperationException($"{Id} has no real print at rank {rank}");
            string rarity = CardPool.Grades[rank];
            int price = CardPool.PriceForRank(rank, Id);
            if (Rarity == rarity && SpecialFinish == FinishKind.None && BasePrice == price && Print == PrintKind.Standard)
                return this;
            var printed = new Card(this, rarity, price, FinishKind.None);
            printed.Print = PrintKind.Standard;
            return printed;
        }

        public Card WithPrint(PrintKind print)
        {
            if (Print == print) return this;
            var printed = new Card(this, Rarity, BasePrice, FinishKind.None);
            printed.Print = print;
            return printed;
        }

        public override string ToString() => $"{DisplayRarity} {Name}({Type})";

        // Display-only stand-in. Never inserted into CardPool and never written back to storage.
        internal static Card CreateUnresolved(string cardId, int rank, PrintKind print, string reason)
        {
            string id = string.IsNullOrEmpty(cardId) ? "?" : cardId;
            string rarity = rank >= 0 && rank < CardPool.Grades.Length ? CardPool.Grades[rank] : "";
            var card = new Card(new[] { id, id, "", rarity, "0", "0", "", reason ?? "", "", "未知" }, 0, 0);
            return print == PrintKind.Standard ? card : card.WithPrint(print);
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
        // Rank indices 0..7 stay fixed; player-facing labels are Chinese only.
        // 0平卡 1银字 2面闪 3金闪 4浮雕 5银碎 6红碎 7金碎(25th)；平爆已并入平卡
        public static readonly string[] Grades = { "平卡", "银字", "面闪", "金闪", "浮雕", "银碎", "红碎", "金碎" };
        private static readonly int[] RankBasePrice = { 8, 35, 80, 220, 900, 3500, 18000, 28000 };
        private readonly List<Card>[] groups = Array.ConvertAll(Grades, _ => new List<Card>());
        private readonly int[] totals = new int[Grades.Length];
        // Legacy and developer tables use 10,000 tickets. Release odds need ppm precision.
        private int slotScale;
        private readonly int[,] thresholds = new int[5, Grades.Length];
        private readonly List<Card> cardsByIndex = new List<Card>();
        public IReadOnlyList<Card> Cards => cardsByIndex;
        public Deck[] Decks { get; private set; }
        public void SetDecks(DeckList list) =>
            Decks = (list ?? throw new FormatException("missing decks.json")).Validate(this);
        public int Count => cardsByIndex.Count;
        private readonly Dictionary<string, Card> byId = new Dictionary<string, Card>(StringComparer.Ordinal);
        public Card Find(string id) => id != null && byId.TryGetValue(id, out var card) ? card : null;
        public static int Rank(Card card) => card == null ? -1 : Array.IndexOf(Grades, card.Rarity);

        internal static int PriceForRank(int rank, string id)
        {
            int seq = 0;
            if (!string.IsNullOrEmpty(id))
            {
                int us = id.LastIndexOf('_');
                if (us >= 0) int.TryParse(id.Substring(us + 1), NumberStyles.None, CultureInfo.InvariantCulture, out seq);
            }
            return RankBasePrice[Math.Max(0, Math.Min(RankBasePrice.Length - 1, rank))] + (seq % 7);
        }

        private static string[] Lines(string csv, string file, string header)
        {
            if (string.IsNullOrWhiteSpace(csv)) throw new FormatException(file + " missing or empty");
            var lines = csv.TrimStart('\uFEFF').TrimEnd('\r', '\n').Replace("\r\n", "\n").Split('\n');
            if (lines[0] != header) throw new FormatException(file + " expected " + header);
            return lines;
        }

        private static bool Number(string text, out int value) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

        private static int[] ParseSetcodes(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Array.Empty<int>();
            var list = new List<int>();
            foreach (var raw in text.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = raw.Trim();
                if (p.Length == 0) continue;
                int value;
                bool ok = (p.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                    ? int.TryParse(p.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value)
                    : int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
                if (ok && value != 0) list.Add(value);
            }
            return list.Count > 0 ? list.ToArray() : Array.Empty<int>();
        }

        private static int ParseAllowedMask(string text, int fallbackRank)
        {
            int mask = 0;
            if (!string.IsNullOrWhiteSpace(text))
            {
                foreach (var part in text.Split(new[] { '|', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = part.Trim();
                    if (Number(p, out int r) && r >= 0 && r < Grades.Length) mask |= 1 << r;
                    else
                    {
                        int g = Array.IndexOf(Grades, p);
                        if (g >= 0) mask |= 1 << g;
                    }
                }
            }
            if (mask == 0 && fallbackRank >= 0 && fallbackRank < Grades.Length)
                mask = 1 << fallbackRank;
            return mask;
        }

        private int EffectiveWeight(Card card, int grade)
        {
            return card.Weight;
        }

        private void RebuildTotals()
        {
            for (int g = 0; g < Grades.Length; g++)
            {
                int total = 0;
                foreach (var card in groups[g])
                    total = checked(total + EffectiveWeight(card, g));
                totals[g] = total;
                if (groups[g].Count == 0 || total <= 0)
                    throw new FormatException("cards.csv missing draw pool for " + Grades[g]);
            }
        }

        /// <summary>Bind CR/HR finishes from Data/special_finish_cards.csv and rebuild drop weights.</summary>
        public int ApplySpecialFinishes(string csv)
        {
            if (string.IsNullOrWhiteSpace(csv)) return 0;
            var lines = csv.TrimStart('\uFEFF').TrimEnd('\r', '\n').Replace("\r\n", "\n").Split('\n');
            if (lines.Length < 2) return 0;
            var header = lines[0].Split(',');
            int iId = Array.IndexOf(header, "card_id");
            int iFinish = Array.IndexOf(header, "finish_type");
            int iRank = Array.IndexOf(header, "base_rank");
            int iPrice = Array.IndexOf(header, "price_mult");
            int iDrop = Array.IndexOf(header, "drop_weight_mult");
            if (iId < 0 || iFinish < 0 || iRank < 0) return 0;
            int bound = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                var f = lines[i].Split(',');
                if (f.Length <= Math.Max(iId, Math.Max(iFinish, iRank))) continue;
                var card = Find(f[iId].Trim());
                if (card == null) continue;
                string fin = f[iFinish].Trim().ToUpperInvariant();
                FinishKind kind = fin == "CR" ? FinishKind.CR
                    : fin == "HR" ? FinishKind.HR
                    : fin == "GR" ? FinishKind.GR
                    : FinishKind.None;
                if (kind == FinishKind.None) continue;
                if (!Number(f[iRank].Trim(), out int baseRank) || baseRank < 0 || baseRank > 7) continue;
                float priceMult = 1f, dropMult = 1f;
                if (iPrice >= 0 && iPrice < f.Length)
                    float.TryParse(f[iPrice].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out priceMult);
                if (iDrop >= 0 && iDrop < f.Length)
                    float.TryParse(f[iDrop].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out dropMult);
                card.BindSpecial(kind, baseRank, priceMult <= 0f ? 1f : priceMult, dropMult <= 0f ? 1f : dropMult);
                // Ensure the finish base rank is in the draw pool.
                if ((card.AllowedMask & (1 << baseRank)) == 0)
                {
                    // AllowedMask is readonly — card must already allow the rank via cards.csv.
                }
                else if (!groups[baseRank].Contains(card))
                {
                    groups[baseRank].Add(card);
                }
                bound++;
            }
            RebuildTotals();
            return bound;
        }

        // Optional local catalog. Never fetch the URL column; IDs, weights and prices stay in cards.csv.
        public int ReadNames(string csv)
        {
            if (string.IsNullOrWhiteSpace(csv)) return 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var line in csv.TrimStart('\uFEFF').Split('\n'))
            {
                var f = line.Trim().Split(',');
                if (f.Length < 4 || f[1].Trim().Length == 0) continue;
                var c = Find(f[0].Trim());
                if (c == null || c.Rarity != f[3].Trim() || !seen.Add(c.Id)) continue;
                c.Localize(f[1].Trim(), f[2].Trim());
            }
            return seen.Count;
        }

        public CardPool(string cards, string slots)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            const string header = "id,name,type,rarity,base_price,weight";
            string trimmed = cards?.TrimStart('\uFEFF') ?? "";
            bool hasSetcodes = trimmed.StartsWith(header + ",texture_path,description,allowed_ranks,card_type,setcodes", StringComparison.Ordinal);
            bool hasCardType = hasSetcodes || trimmed.StartsWith(header + ",texture_path,description,allowed_ranks,card_type", StringComparison.Ordinal);
            bool hasAllowed = hasCardType || trimmed.StartsWith(header + ",texture_path,description,allowed_ranks", StringComparison.Ordinal);
            bool hasDesc = hasAllowed || trimmed.StartsWith(header + ",texture_path,description", StringComparison.Ordinal);
            bool mapped = hasDesc || trimmed.StartsWith(header + ",texture_path", StringComparison.Ordinal);
            string expectedHeader = hasSetcodes
                ? header + ",texture_path,description,allowed_ranks,card_type,setcodes"
                : (hasCardType
                    ? header + ",texture_path,description,allowed_ranks,card_type"
                    : (hasAllowed
                        ? header + ",texture_path,description,allowed_ranks"
                        : (hasDesc ? header + ",texture_path,description" : (mapped ? header + ",texture_path" : header))));
            var lines = Lines(cards, "cards.csv", expectedHeader);
            for (int i = 1; i < lines.Length; i++)
            {
                string[] f;
                if (hasSetcodes)
                {
                    var parts = lines[i].Split(',');
                    if (parts.Length < 11) throw new FormatException($"cards.csv line {i + 1}: invalid card");
                    f = new string[11];
                    for (int k = 0; k < 7; k++) f[k] = parts[k].Trim();
                    f[10] = parts[parts.Length - 1].Trim();
                    f[9] = parts[parts.Length - 2].Trim();
                    f[8] = parts[parts.Length - 3].Trim();
                    f[7] = string.Join(",", parts, 7, parts.Length - 10).Trim();
                }
                else if (hasCardType)
                {
                    var parts = lines[i].Split(',');
                    if (parts.Length < 10) throw new FormatException($"cards.csv line {i + 1}: invalid card");
                    f = new string[10];
                    for (int k = 0; k < 7; k++) f[k] = parts[k].Trim();
                    f[9] = parts[parts.Length - 1].Trim();
                    f[8] = parts[parts.Length - 2].Trim();
                    f[7] = string.Join(",", parts, 7, parts.Length - 9).Trim();
                }
                else if (hasAllowed)
                {
                    var parts = lines[i].Split(',');
                    if (parts.Length < 9) throw new FormatException($"cards.csv line {i + 1}: invalid card");
                    f = new string[9];
                    for (int k = 0; k < 7; k++) f[k] = parts[k].Trim();
                    f[8] = parts[parts.Length - 1].Trim();
                    f[7] = string.Join(",", parts, 7, parts.Length - 8).Trim();
                }
                else
                    f = Array.ConvertAll(hasDesc ? lines[i].Split(',', 8) : lines[i].Split(','), s => s.Trim());

                int expectedCols = hasSetcodes ? 11 : (hasCardType ? 10 : (hasAllowed ? 9 : (hasDesc ? 8 : (mapped ? 7 : 6))));
                if ((f.Length != 6 && f.Length != expectedCols) || !Number(f[5], out int weight) || weight <= 0 ||
                    f[0].Length == 0 || f[1].Length == 0 || f[2].Length != 1 ||
                    !"暗光地水炎风神魔罠无草火雷超斗恶钢龙".Contains(f[2]) || !Number(f[4], out int price) || price <= 0)
                    throw new FormatException($"cards.csv line {i + 1}: invalid card");
                int grade = Array.IndexOf(Grades, f[3]);
                if (grade < 0 || !ids.Add(f[0]))
                    throw new FormatException($"cards.csv line {i + 1}: unknown rarity or duplicate ID {f[0]}");
                int allowed = ParseAllowedMask(hasAllowed ? f[8] : "", grade);
                if ((allowed & (1 << grade)) == 0)
                    allowed |= 1 << grade;
                int[] setcodes = hasSetcodes ? ParseSetcodes(f[10]) : Array.Empty<int>();
                var card = new Card(f, price, allowed, setcodes);
                cardsByIndex.Add(card);
                byId.Add(card.Id, card);
                for (int g = 0; g < Grades.Length; g++)
                {
                    if ((allowed & (1 << g)) == 0) continue;
                    groups[g].Add(card);
                    totals[g] = checked(totals[g] + weight);
                }
            }
            for (int g = 0; g < Grades.Length; g++)
                if (groups[g].Count == 0) throw new FormatException("cards.csv missing draw pool for " + Grades[g]);

            lines = Lines(slots, "slots.csv", "slot," + string.Join(",", Grades));
            if (lines.Length != 6) throw new FormatException("slots.csv expected 5 slots");
            for (int s = 0; s < 5; s++)
            {
                var f = lines[s + 1].Split(',');
                if (f.Length != Grades.Length + 1 || f[0] != (s + 1).ToString())
                    throw new FormatException($"slots.csv line {s + 2}: invalid slot");
                int total = 0;
                for (int g = 0; g < Grades.Length; g++)
                {
                    bool allowedSlot = s >= 3 || g < 2;
                    if (!Number(f[g + 1], out int w) || w > 1_000_000 || (!allowedSlot && w != 0))
                        throw new FormatException($"slots.csv slot {s + 1}: invalid {Grades[g]} weight");
                    thresholds[s, g] = total += w;
                }
                if (s == 0 && (total == 10_000 || total == 1_000_000)) slotScale = total;
                if (slotScale == 0 || total != slotScale)
                    throw new FormatException($"slots.csv slot {s + 1}: all rows must total 10000 or all 1000000");
            }
        }

        public Card DrawGrade(int grade, Random random)
        {
            int ticket = random.Next(totals[grade]);
            foreach (var card in groups[grade])
                if ((ticket -= EffectiveWeight(card, grade)) < 0) return card.AsPrinted(grade);
            throw new InvalidOperationException("Invalid card weight");
        }

        public int SlotScale => slotScale;

        public int BaseSlotWeight(int slot, int grade)
        {
            if (slot < 0 || slot > 4 || grade < 0 || grade >= Grades.Length) return 0;
            int prev = grade == 0 ? 0 : thresholds[slot, grade - 1];
            return thresholds[slot, grade] - prev;
        }

        public int[] AdjustedSlotWeights(int slot, float rareWeightMult)
        {
            var weights = new int[Grades.Length];
            for (int g = 0; g < Grades.Length; g++)
                weights[g] = BaseSlotWeight(slot, g);
            return LuckyMilestone.AdjustRankWeights(weights, rareWeightMult, slotScale);
        }

        public Card[] DrawWithLuck(Random random, int luck, Market market, League league) =>
            DrawWithLuck(random, luck, market, league, 1f);

        public Card[] DrawWithLuck(Random random, int luck, Market market, League league, float rareWeightMult)
        {
            var first = Draw(random, rareWeightMult);
            if (luck == 0 || random.NextDouble() >= Math.Min(1d, Math.Abs((double)luck) / 100d)) return first;
            var second = Draw(random, rareWeightMult);
            long Value(Card[] pack)
            {
                long total = 0;
                foreach (var card in pack)
                    total += market.Price(card, market.Premium(league.StatusOf(card, this)));
                return total;
            }
            long difference = Value(second) - Value(first);
            return (luck > 0 ? difference > 0 : difference < 0) ? second : first;
        }

        public Card[] Draw(Random random) => Draw(random, 1f);

        public Card[] Draw(Random random, float rareWeightMult)
        {
            var pack = new Card[5];
            for (int s = 0; s < pack.Length; s++)
            {
                int[] adjusted = rareWeightMult > 1f ? AdjustedSlotWeights(s, rareWeightMult) : null;
                int roll = random.Next(slotScale);
                int grade = 0;
                if (adjusted == null)
                {
                    while (roll >= thresholds[s, grade]) grade++;
                }
                else
                {
                    int cumulative = 0;
                    grade = Grades.Length - 1;
                    for (int g = 0; g < Grades.Length; g++)
                    {
                        cumulative += adjusted[g];
                        if (roll < cumulative) { grade = g; break; }
                    }
                }
                pack[s] = DrawGrade(grade, random);
            }
            return pack;
        }
    }
}
