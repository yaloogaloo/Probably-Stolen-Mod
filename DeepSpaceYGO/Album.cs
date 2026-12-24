using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepSpaceYGO
{
    internal static class BinderLayout
    {
        public static (int x,int y) Pocket(int index) =>
            ((index<9?62:486)+(index%3)*127,56+(index%9/3)*178);
    }

    internal sealed class Album
    {
        internal readonly HashSet<string> Known = new HashSet<string>(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> Stored = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly HashSet<string> Locked = new HashSet<string>(StringComparer.Ordinal);

        public bool IsLocked(string cardId) => !string.IsNullOrEmpty(cardId) && Locked.Contains(cardId);

        public bool ToggleLock(string cardId)
        {
            if (string.IsNullOrEmpty(cardId)) return false;
            if (!Locked.Add(cardId))
            {
                Locked.Remove(cardId);
                return false;
            }
            return true;
        }

        public void RestoreLocked(string data)
        {
            Locked.Clear();
            if (!string.IsNullOrEmpty(data))
                Locked.UnionWith(data.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public string SaveLocked() => string.Join("\n", Locked.OrderBy(x => x, StringComparer.Ordinal));

        public int TakeStored(string cardId, int count)
        {
            if (string.IsNullOrEmpty(cardId) || count <= 0 || !Stored.TryGetValue(cardId, out int cur) || cur <= 0)
                return 0;
            int taken = Math.Min(cur, count);
            held = null;
            if (cur == taken) { Stored.Remove(cardId); order.Remove(cardId); }
            else Stored[cardId] = cur - taken;
            return taken;
        }

        public IEnumerable<string> StoredIds => order;

        public void Restore(string data)
        {
            Known.Clear();
            if (!string.IsNullOrEmpty(data))
                Known.UnionWith(data.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public string Save() => string.Join("\n", Known.OrderBy(x => x, StringComparer.Ordinal));

        public static string PrintKey(string cardId, int rank) =>
            PrintKey(cardId, rank, PrintKind.Standard);

        public static string PrintKey(string cardId, int rank, PrintKind print)
        {
            if (rank < 0) return cardId;
            string key = $"{cardId}@{rank}";
            string code = PrintIssue.Code(print);
            return string.IsNullOrEmpty(code) ? key : key + "@" + code;
        }

        public static string PrintKey(Card card) =>
            card == null ? "" : PrintKey(card.Id, CardPool.Rank(card), card.Print);

        public static string BaseId(string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            int at = key.IndexOf('@');
            return at > 0 ? key.Substring(0, at) : key;
        }

        public static Card ResolveKey(CardPool pool, string key)
        {
            if (pool == null || string.IsNullOrEmpty(key)) return null;
            int at = key.IndexOf('@');
            if (at > 0)
            {
                string cid = key.Substring(0, at);
                var baseCard = pool.Find(cid);
                if (baseCard == null) return null;
                string rest = key.Substring(at + 1);
                int split = rest.IndexOf('@');
                string rankText = split < 0 ? rest : rest.Substring(0, split);
                var print = split < 0 ? PrintKind.Standard : PrintIssue.Parse(rest.Substring(split + 1));
                if (int.TryParse(rankText, out int rank) && baseCard.AllowsRank(rank))
                    return baseCard.AsPrinted(rank).WithPrint(print);
                return baseCard;
            }
            return pool.Find(key);
        }

        public static void ParseStorageKey(string key, out string cardId, out int rank, out PrintKind print)
        {
            cardId = key ?? "";
            rank = -1;
            print = PrintKind.Standard;
            if (string.IsNullOrEmpty(key)) return;
            int at = key.IndexOf('@');
            if (at <= 0) return;
            cardId = key.Substring(0, at);
            string rest = key.Substring(at + 1);
            int split = rest.IndexOf('@');
            string rankText = split < 0 ? rest : rest.Substring(0, split);
            if (!int.TryParse(rankText, out rank)) rank = -1;
            if (split >= 0) print = PrintIssue.Parse(rest.Substring(split + 1));
        }

        public static string ResolveFailure(CardPool pool, string key)
        {
            if (string.IsNullOrEmpty(key)) return "库存键为空";
            if (pool == null) return "卡池未加载";
            ParseStorageKey(key, out string cardId, out _, out _);
            if (pool.Find(cardId) == null) return "卡池中不存在 Card ID " + cardId;
            return "无法解析库存键 " + key;
        }

        public static Card Placeholder(CardPool pool, string key)
        {
            ParseStorageKey(key, out string cardId, out int rank, out var print);
            return Card.CreateUnresolved(cardId, rank, print, ResolveFailure(pool, key)).MarkUnresolved();
        }

        readonly List<string> order=new List<string>();
        public int Sequence(string key)=>order.IndexOf(key);
        public void RestoreStored(string data)
        {
            held=null;
            Stored.Clear();
            order.Clear();
            if (string.IsNullOrEmpty(data)) return;
            foreach (var line in data.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string cid = line.Substring(0, eq).Trim();
                if (int.TryParse(line.Substring(eq + 1).Trim(), out int cnt) && cnt > 0)
                {
                    if(!Stored.ContainsKey(cid)) order.Add(cid);
                    Stored[cid] = cnt;
                    Known.Add(BaseId(cid));
                }
            }
        }

        public string SaveStored() => string.Join("\n",
            order.Select(key => $"{key}={Stored[key]}"));

        public int AddStored(string cardId, int delta = 1)
        {
            if (string.IsNullOrEmpty(cardId) || delta <= 0) return 0;
            Known.Add(BaseId(cardId));
            Stored.TryGetValue(cardId, out int cur);
            int next = cur + delta;
            if(cur==0) order.Add(cardId);
            held=null;
            Stored[cardId] = next;
            return next;
        }

        public int AddStored(Card card, int delta = 1) =>
            card == null ? 0 : AddStored(PrintKey(card), delta);

        public bool TakeOneStored(string cardId)
        {
            if (!Stored.TryGetValue(cardId, out int cur) || cur <= 0) return false;
            held=null;
            if (cur == 1) {Stored.Remove(cardId); order.Remove(cardId);}
            else Stored[cardId] = cur - 1;
            return true;
        }

        bool MatchesLegacyKey(Card card) =>
            card != null && card.Print == PrintKind.Standard && Stored.ContainsKey(card.Id) &&
            (pricedPool == null || CardPool.Rank(pricedPool.Find(card.Id)) == CardPool.Rank(card));

        public bool TakeOneStored(Card card)
        {
            if (card == null) return false;
            string pk = PrintKey(card);
            if (TakeOneStored(pk)) return true;
            return pk != card.Id && MatchesLegacyKey(card) && TakeOneStored(card.Id);
        }

        public int StoredCount(string cardId) => Stored.TryGetValue(cardId, out int c) ? c : 0;

        public int StoredCount(Card card)
        {
            if (card == null) return 0;
            string pk = PrintKey(card);
            int count = StoredCount(pk);
            if (pk != card.Id && MatchesLegacyKey(card)) count += StoredCount(card.Id);
            return count;
        }
        public int TotalStored => Stored.Values.Sum();

        public const long EmptyValue=150;
        Row[] held;
        long cachedTotal;
        Week pricedWeek;
        Market pricedMarket;
        CardPool pricedPool;
        readonly Dictionary<(int,int,int,int,int,int,bool),Row[]> views =
            new Dictionary<(int,int,int,int,int,int,bool),Row[]>();

        void EnsurePrices(CardPool pool, Market market, League league)
        {
            if(held!=null && pricedWeek==league.result && pricedMarket==market && pricedPool==pool)
            {
                bool recovered=false;
                foreach(var row in held)
                    if(row.Unresolved && ResolveKey(pool,row.StorageKey)!=null) { recovered=true; break; }
                if(!recovered) return;
            }
            var rows=new List<Row>(Stored.Count);
            long sum=0;
            foreach(var id in order)
            {
                var card=ResolveKey(pool,id);
                bool unresolved=card==null;
                if(unresolved) card=Placeholder(pool,id);
                var status=unresolved ? Status.Normal : league.StatusOf(card,pool);
                int factor=unresolved ? 10000 : market.Premium(status);
                int price=unresolved ? 0 : market.Price(card,factor);
                var row=new Row(card,Stored[id],true,status,factor,price,id,unresolved,unresolved?ResolveFailure(pool,id):null);
                rows.Add(row);
                if(!unresolved) sum+=Math.Min(row.Value,long.MaxValue-EmptyValue-sum);
            }
            cachedTotal=sum;
            pricedWeek=league.result;
            pricedMarket=market;
            pricedPool=pool;
            held=rows.ToArray();
            views.Clear();
        }

        public long Total(CardPool pool, Market market, League league)
        {
            EnsurePrices(pool,market,league);
            return cachedTotal;
        }

        public Row[] View(CardPool pool, Market market, League league, Filter filter)
        {
            EnsurePrices(pool,market,league);
            var key=(filter.Grade,filter.Type,filter.Ownership,filter.Trend,filter.Sort,filter.Archetype,filter.Descending);
            if(!views.TryGetValue(key,out var rows))
                views[key]=rows=filter.Apply(held,Sequence);
            string query=(filter.Search??"").Trim();
            if(query.Length==0) return rows;
            return rows.Where(r=>MatchesSearch(r,query)).ToArray();
        }

        static bool MatchesSearch(Row row, string query)
        {
            if(row==null) return false;
            if(row.Card?.Name!=null && row.Card.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0) return true;
            if(row.StorageKey!=null && row.StorageKey.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0) return true;
            return row.Card?.Id!=null && row.Card.Id.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;
        }
        public static string ValueLabel(long total) =>
            "总价值："+total.ToString("N0",System.Globalization.CultureInfo.InvariantCulture);

        public HashSet<string> Discover(IEnumerable<Card> cards)
        {
            var added = new HashSet<string>();
            foreach (var card in cards)
                if (Known.Add(card.Id)) added.Add(card.Id);
            return added;
        }

        public Row[] Snapshot(CardPool pool, IEnumerable<Card> owned, Market market, League league)
        {
            Dictionary<string, int> counts;
            if (owned == null)
            {
                counts = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var kv in Stored)
                {
                    string cid = BaseId(kv.Key);
                    counts.TryGetValue(cid, out int cur);
                    counts[cid] = cur + kv.Value;
                }
            }
            else counts = owned.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.Count());
            return pool.Cards.Select(c =>
            {
                counts.TryGetValue(c.Id, out int count);
                Status status = league.StatusOf(c,pool);
                int factor = market.Premium(status);
                return new Row(c, count, Known.Contains(c.Id), status, factor, market.Price(c, factor));
            }).ToArray();
        }

        internal sealed class Row
        {
            public readonly Card Card;
            public readonly string StorageKey;
            public readonly int Count, Factor, Price;
            public readonly Status Status;
            public readonly bool Known;
            public readonly bool Unresolved;
            public readonly string FailureReason;
            public string TooltipText() => Unresolved
                ? (FailureReason ?? "无法解析") + "\n原始记录：" + StorageKey + " ×" + Count
                : CardTooltip.BuildRichText(Card, Status, Price);
            public long Value => Unresolved ? 0 : (long)Count * Price;
            public Row(Card card, int count, bool known, Status status, int factor, int price, string storageKey = null,
                bool unresolved = false, string failureReason = null)
            {
                Card = card; StorageKey = storageKey ?? PrintKey(card); Count = count; Known = known; Status = status; Factor = factor; Price = price;
                Unresolved = unresolved || (card != null && card.Unresolved);
                FailureReason = failureReason;
            }
        }

        internal sealed class Filter
        {
            public int Grade, Type=0, Ownership=0, Trend=0, Sort, Page, Archetype;
            public bool Descending;
            public string Search = "";
            public ArchetypeCatalog Archetypes;
            public const int PageSize = 18;
            public static readonly string[] Types = { "全部", "通常", "效果", "仪式", "融合", "同调", "超量", "灵摆", "连接", "魔法", "陷阱" };

            public Row[] Apply(IEnumerable<Row> source, Func<string,int> sequence=null)
            {
                var rows = source.Where(r =>
                    (Grade == 0 || CardPool.Rank(r.Card) == Grade - 1) &&
                    (Type == 0 || string.Equals(r.Card.Category, Types[Type], StringComparison.Ordinal)) &&
                    (Archetype == 0 || (Archetypes != null && Archetypes.Contains(r.Card.Id, Archetype))) &&
                    (Ownership == 0 || (Ownership == 1 ? r.Count > 0 : r.Count == 0)) &&
                    (Trend == 0 || (int)r.Status == Trend));
                if (Sort == 0)
                    return (Descending ? rows.OrderByDescending(r => r.Card.Id, StringComparer.Ordinal)
                        : rows.OrderBy(r => r.Card.Id, StringComparer.Ordinal)).ToArray();
                int Key(Row r) => Sort == 1 ? CardPool.Rank(r.Card) : Sort == 2 ? r.Price : sequence?.Invoke(r.StorageKey) ?? 0;
                return (Descending ? rows.OrderByDescending(Key) : rows.OrderBy(Key))
                    .ThenBy(r => r.Card.Id, StringComparer.Ordinal).ToArray();
            }
        }
    }

    // Visual only. Holding full travel never commits the seal or starts the impact sound.
    internal sealed class SealMotion
    {
        internal const float Threshold=.65f, BurstDuration=.36f;
        internal float Charge { get; private set; }
        internal float Amplitude { get; private set; }
        internal float Hz { get; private set; }
        internal float Burst { get; private set; }
        float releasedAt=-1;

        internal void Advance(int rank,Seal seal,float now,float dt)
        {
            float target=0;
            if(rank>=5 && seal.Dragging && seal.Progress>=Threshold)
                target=.16f+.84f*(seal.Progress-Threshold)/(1-Threshold);
            // Ramp in and out over at most 90 ms, including when the pointer jumps.
            float step=dt/.09f;
            Charge+=Math.Max(-step,Math.Min(step,target-Charge));
            float maximum=rank==7?11f:rank==6?8f:4f;
            float speed=rank==7?17f:rank==6?14f:12f;
            Amplitude=maximum*Charge;
            Hz=6f+(speed-6f)*Charge;
            if(rank<6 || !seal.Finished) return;
            if(releasedAt<0) releasedAt=now;
            float t=Math.Min(1f,(now-releasedAt)/BurstDuration);
            Burst=1f-t*t;
            Amplitude=(rank==7?17f:13f)*Burst;
            Hz=speed+3f*Burst;
        }
    }

    internal sealed class PackAudio
    {
        float travel,ready;
        bool started;
        float impact=-1;
        public bool StartImpact(int peak,float progress,float now)
        {
            if(peak<6 || progress<.88f || impact>=0) return false;
            impact=now;
            return true;
        }
        public bool Waiting(float now)=>impact>=0 && now-impact<.14f;
        public bool Pull(float delta,float time)
        {
            if(delta==0) return false;
            travel+=Math.Abs(delta);
            if(started && (travel<.046f || time<ready)) return false;
            started=true;
            travel=0; ready=time+.095f;
            return true;
        }
        // Each frame crosses a time interval once. A skip coalesces the remaining
        // flips and only announces the highest newly visible card.
        internal static (bool flip,int reveal) Crossed(float before,float now,int[] ranks)
        {
            bool flip=false;
            int reveal=-1;
            for(int i=0;i<ranks.Length;i++)
            {
                float start=RevealTiming.Start(i);
                if(before<start && now>=start) flip=true;
                if(RevealTiming.Flip(i,before)<.5f && RevealTiming.Flip(i,now)>=.5f &&
                   (reveal<0 || ranks[i]>ranks[reveal])) reveal=i;
            }
            return (flip,reveal);
        }
        internal static (bool flip,int reveal) Crossed(float before,float now,int[] ranks,float[] flipStarts)
        {
            if (flipStarts == null || flipStarts.Length < ranks.Length) return Crossed(before, now, ranks);
            bool flip=false;
            int reveal=-1;
            for(int i=0;i<ranks.Length;i++)
            {
                float start=flipStarts[i];
                if(before<start && now>=start) flip=true;
                float fBefore=Math.Min(1f,Math.Max(0f,(before-start)/.26f));
                float fNow=Math.Min(1f,Math.Max(0f,(now-start)/.26f));
                if(fBefore<.5f && fNow>=.5f && (reveal<0 || ranks[i]>ranks[reveal])) reveal=i;
            }
            return (flip,reveal);
        }
        public static string Cue(int peak)
        {
            if (peak < 2) return "paper";
            switch (peak)
            {
                case 2: return "chime";
                case 3: return "chime_rr";
                case 4: return "rise";
                case 5: return "rise_sr";
                case 6: return "bloom";
                default: return "bloom_ur";
            }
        }
    }

    internal static class RevealTiming
    {
        internal const float End=1.76f;
        internal static float Flight(int index,float time) => Clamp((time-.12f-index*.061f)/.42f);
        internal static float Start(int index) => .81f+index*.17f;
        internal static float Flip(int index,float time) => Clamp((time-Start(index))/.26f);
        private static float Clamp(float value) => Math.Min(1f,Math.Max(0f,value));
    }

    internal sealed class Seal
    {
        public float Progress { get; private set; }
        public bool Dragging { get; private set; }
        public bool Finished { get; private set; }
        const float Threshold=.85f, ReturnDuration=.18f, AutoDuration=.23f;
        float origin, elapsed, returnFrom;
        public bool AutoPull { get; private set; }

        public bool Grab(float x, float distance)
        {
            if(Finished || AutoPull || Math.Abs(distance)>28 || Math.Abs(x)>.24f) return false;
            // A new pull may interrupt the spring, but never inherits its progress.
            Progress=returnFrom=0;
            origin=x;
            Dragging=true;
            return true;
        }

        public void Move(float x)
        {
            if(!Dragging) return;
            Progress=Math.Max(0f,Math.Min(1f,(x-origin)/(1f-origin)));
        }

        public void Release(bool cancelled=false)
        {
            if(!Dragging) return;
            Dragging=false;
            if(!cancelled && Progress>=Threshold) { Skip(); return; }
            returnFrom=Progress;
            elapsed=0;
        }

        public void Click()
        {
            if(Finished || AutoPull) return;
            Dragging=false;
            elapsed=returnFrom=Progress=0;
            AutoPull=true;
        }

        public void Advance(float dt)
        {
            if(Finished || Dragging || (!AutoPull && returnFrom==0)) return;
            elapsed+=dt;
            if(AutoPull)
            {
                if(elapsed>=AutoDuration) Skip();
                else Progress=elapsed/AutoDuration;
                return;
            }
            float t=Math.Min(1f,elapsed/ReturnDuration);
            Progress=returnFrom*(1f-t*t*(3f-2f*t));
            if(t>=1f) returnFrom=0;
        }

        public void Skip()
        {
            Dragging=AutoPull=false;
            Progress=1f;
            Finished=true;
        }
        public static int Peak(IEnumerable<Card> cards) => cards.Max(c => CardPool.Rank(c));
    }
}
