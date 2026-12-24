using System;
using System.Collections.Generic;
using System.Linq;

namespace DeepSpaceTCG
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

        public bool CanQuickMove(string cardId) => StoredCount(cardId) > (IsLocked(cardId) ? 2 : 0);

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

        public void Restore(string data)
        {
            Known.Clear();
            if (!string.IsNullOrEmpty(data))
                Known.UnionWith(data.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public string Save() => string.Join("\n", Known.OrderBy(x => x, StringComparer.Ordinal));

        readonly List<string> order=new List<string>();
        internal IEnumerable<string> StoredIds => order;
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
                    Known.Add(cid);
                }
            }
        }

        public string SaveStored() => string.Join("\n",
            order.Select(key => $"{key}={Stored[key]}"));

        public int AddStored(string cardId, int delta = 1)
        {
            if (string.IsNullOrEmpty(cardId) || delta <= 0) return 0;
            Known.Add(cardId);
            Stored.TryGetValue(cardId, out int cur);
            int next = checked(cur + delta);
            if(cur==0) order.Add(cardId);
            held=null;
            Stored[cardId] = next;
            return next;
        }

        public bool TakeOneStored(string cardId)
        {
            if (!Stored.TryGetValue(cardId, out int cur) || cur <= 0) return false;
            held=null;
            if (cur == 1) {Stored.Remove(cardId); order.Remove(cardId);}
            else Stored[cardId] = cur - 1;
            return true;
        }

        public int StoredCount(string cardId) => Stored.TryGetValue(cardId, out int c) ? c : 0;
        public int TotalStored => Stored.Values.Sum();

        public const long EmptyValue=150;
        Row[] held;
        long cachedTotal;
        Week pricedWeek;
        Market pricedMarket;
        CardPool pricedPool;
        readonly Dictionary<(int,int,int,int,int,bool),Row[]> views =
            new Dictionary<(int,int,int,int,int,bool),Row[]>();

        void EnsurePrices(CardPool pool, Market market, League league)
        {
            if(held!=null && pricedWeek==league?.result && pricedMarket==market && pricedPool==pool)
            {
                bool recovered=false;
                foreach(var row in held)
                    if(row.Unresolved && pool?.Find(row.StorageKey)!=null) { recovered=true; break; }
                if(!recovered) return;
            }
            var rows=new List<Row>(Stored.Count);
            long sum=0;
            foreach(var id in order)
            {
                var card=pool?.Find(id);
                bool unresolved=card==null;
                if(unresolved) card=Placeholder(id);
                var status=unresolved || league==null ? Status.Normal : league.StatusOf(card,pool);
                int factor=unresolved || market==null ? 10000 : market.Premium(status);
                int price=unresolved || market==null ? 0 : market.Price(card,factor);
                var row=new Row(card,Stored[id],true,status,factor,price,id,unresolved,unresolved?ResolveFailure(id):null);
                rows.Add(row);
                if(!unresolved) sum+=Math.Min(row.Value,long.MaxValue-EmptyValue-sum);
            }
            cachedTotal=sum;
            pricedWeek=league?.result;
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
            var key=(filter.Grade,filter.Type,filter.Ownership,filter.Trend,filter.Sort,filter.Descending);
            if(!views.TryGetValue(key,out var rows))
                views[key]=rows=filter.Apply(held,Sequence);
            if(!string.IsNullOrWhiteSpace(filter.Search))
            {
                string kw=StripTags(filter.Search).Trim();
                if(kw.Length>0)
                {
                    kw=kw.Replace('’', (char)39);
                    rows=Array.FindAll(rows, r => MatchesSearch(r, kw));
                }
            }
            return rows;
        }
        public static Card Placeholder(string id) => Card.CreateUnresolved(id, ResolveFailure(id));

        static string ResolveFailure(string id) => L.Ui("Album.unknown") + " · " + (id ?? "?");

        static bool MatchesSearch(Row row, string query)
        {
            if (row == null) return false;
            if (row.StorageKey != null && row.StorageKey.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            var card = row.Card;
            if (card == null) return false;
            if (card.Id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                card.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            string display = card.DisplayName;
            if (display.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (LocalizationManager.Language == "es" &&
                System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(display, query,
                    System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0)
                return true;
            return card.Expansion is Expansion e && (e.NameEn.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 ||
                e.NameZh.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0);
        }

        static string StripTags(string text)
        {
            if(string.IsNullOrEmpty(text) || text.IndexOf('<')<0) return text ?? "";
            var sb=new System.Text.StringBuilder(text.Length);
            bool inTag=false;
            for(int i=0;i<text.Length;i++)
            {
                char c=text[i];
                if(c=='<') { inTag=true; continue; }
                if(c=='>' && inTag) { inTag=false; continue; }
                if(!inTag) sb.Append(c);
            }
            return sb.ToString();
        }
        public static string ValueLabel(long total) =>
            L.Ui("Album.total")+total.ToString("N0",System.Globalization.CultureInfo.InvariantCulture);

        public HashSet<string> Discover(IEnumerable<Card> cards)
        {
            var added = new HashSet<string>();
            foreach (var card in cards)
                if (Known.Add(card.Id)) added.Add(card.Id);
            return added;
        }

        public Row[] Snapshot(CardPool pool, IEnumerable<Card> owned, Market market, League league)
        {
            var counts = owned==null ? Stored : owned.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.Count());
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
                ? (FailureReason ?? L.Ui("Album.unknown")) + "\n" + L.F("Album.unknownRecord", StorageKey, Count)
                : CardTooltip.BuildRichText(Card, Status, Price);
            public long Value => Unresolved ? 0 : (long)Count * Price;
            public Row(Card card, int count, bool known, Status status, int factor, int price,
                string storageKey = null, bool unresolved = false, string failureReason = null)
            {
                Card = card; StorageKey = storageKey ?? card?.Id; Count = count; Known = known; Status = status; Factor = factor; Price = price;
                Unresolved = unresolved || (card != null && card.Unresolved);
                FailureReason = failureReason;
            }
        }

        internal sealed class Filter
        {
            public int Grade, Type=0, Ownership=0, Trend=0, Sort, Page;
            public bool Descending;
            public string Search = "";
            public const int PageSize = 18;
            public static readonly string[] Types = { "", "草", "火", "水", "雷", "超", "斗", "恶", "钢", "龙", "无", "其" };
            const int OtherTypeIndex = 11;

            static bool MatchType(string cardType, int typeIdx)
            {
                if (typeIdx == 0) return true;
                if (typeIdx == OtherTypeIndex)
                    return string.IsNullOrEmpty(cardType) || Array.IndexOf(Types, cardType, 1, OtherTypeIndex - 1) < 0;
                return cardType == Types[typeIdx];
            }

            public Row[] Apply(IEnumerable<Row> source, Func<string,int> sequence=null)
            {
                var rows = source.Where(r =>
                    (Grade == 0 || CardPool.Rank(r.Card) == Grade - 1) &&
                    MatchType(r.Card.Type, Type) &&
                    (Ownership == 0 || (Ownership == 1 ? r.Count > 0 : r.Count == 0)) &&
                    (Trend == 0 || (int)r.Status == Trend));
                if (Sort == 0)
                    return (Descending ? rows.OrderByDescending(r => r.StorageKey ?? r.Card.Id, StringComparer.Ordinal)
                        : rows.OrderBy(r => r.StorageKey ?? r.Card.Id, StringComparer.Ordinal)).ToArray();
                int Key(Row r) => Sort == 1 ? CardPool.Rank(r.Card) : Sort == 2 ? r.Price : sequence?.Invoke(r.StorageKey ?? r.Card.Id) ?? 0;
                return (Descending ? rows.OrderByDescending(Key) : rows.OrderBy(Key))
                    .ThenBy(r => r.StorageKey ?? r.Card.Id, StringComparer.Ordinal).ToArray();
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
