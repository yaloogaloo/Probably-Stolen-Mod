using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace DeepSpaceYGO
{
    internal sealed class ArchetypeFile
    {
        public ArchetypeDef[] archetypes = Array.Empty<ArchetypeDef>();
    }

    internal sealed class ArchetypeDef
    {
        public string id = "";
        public string name = "";
        public int[] setcodes = Array.Empty<int>();
        public string[] card_ids = Array.Empty<string>();
        /// <summary>
        /// Optional extra whitelist IDs merged with card_ids at load.
        /// Used for confirmed honorary members that lack the official setcode,
        /// so a later official-field rebuild does not drop them.
        /// </summary>
        public string[] honorary_card_ids = Array.Empty<string>();
        public string[] name_keywords = Array.Empty<string>();
        public string[] desc_keywords = Array.Empty<string>();
        public string[] exclude_keywords = Array.Empty<string>();
        public string icon_card_id = "";
        public bool is_catch_all = false;
    }

    /// <summary>
    /// Data-driven featured archetypes plus an optional catch-all series.
    /// Membership is cached by card id at load so album filters stay cheap.
    /// Catch-all members are cards that match none of the featured series.
    /// </summary>
    internal sealed class ArchetypeCatalog
    {
        public static readonly ArchetypeCatalog Empty = new ArchetypeCatalog(
            Array.Empty<ArchetypeDef>(),
            Array.Empty<HashSet<string>>(),
            new Dictionary<string, int[]>(StringComparer.Ordinal));

        readonly ArchetypeDef[] defs;
        readonly HashSet<string>[] members;
        readonly Dictionary<string, int[]> byCard;

        ArchetypeCatalog(ArchetypeDef[] defs, HashSet<string>[] members, Dictionary<string, int[]> byCard)
        {
            this.defs = defs;
            this.members = members;
            this.byCard = byCard;
        }

        public int Count => defs.Length;
        public string NameAt(int archetypeNumber) =>
            archetypeNumber >= 1 && archetypeNumber <= defs.Length ? defs[archetypeNumber - 1].name : "";
        public string IdAt(int archetypeNumber) =>
            archetypeNumber >= 1 && archetypeNumber <= defs.Length ? defs[archetypeNumber - 1].id : "";
        public string IconCardAt(int archetypeNumber) =>
            archetypeNumber >= 1 && archetypeNumber <= defs.Length ? defs[archetypeNumber - 1].icon_card_id : "";
        public bool IsCatchAll(int archetypeNumber) =>
            archetypeNumber >= 1 && archetypeNumber <= defs.Length && defs[archetypeNumber - 1].is_catch_all;
        public bool IsOfficial(string archetypeId)
        {
            int number = NumberOf(archetypeId);
            return number > 0 && !IsCatchAll(number) && MemberCount(number) > 0;
        }
        public string[] OfficialIds()
        {
            var list = new System.Collections.Generic.List<string>();
            for (int i = 0; i < defs.Length; i++)
                if (!defs[i].is_catch_all && members[i].Count > 0)
                    list.Add(defs[i].id);
            return list.ToArray();
        }
        public int MemberCount(int archetypeNumber) =>
            archetypeNumber >= 1 && archetypeNumber <= members.Length ? members[archetypeNumber - 1].Count : 0;
        public int NumberOf(string archetypeId)
        {
            if (string.IsNullOrEmpty(archetypeId)) return 0;
            for (int i = 0; i < defs.Length; i++)
                if (string.Equals(defs[i].id, archetypeId, StringComparison.OrdinalIgnoreCase))
                    return i + 1;
            return 0;
        }
        public string NameOf(string archetypeId)
        {
            int n = NumberOf(archetypeId);
            return n > 0 ? defs[n - 1].name : "";
        }
        public bool Belongs(string cardId, string archetypeId) => Contains(cardId, NumberOf(archetypeId));
        public string SeriesLabel(string archetypeId)
        {
            string name = NameOf(archetypeId);
            if (string.IsNullOrEmpty(name)) return "";
            return name.EndsWith("系列", StringComparison.Ordinal) ? name : name + "系列";
        }

        public string Summary
        {
            get
            {
                if (defs.Length == 0) return "none";
                var parts = new string[defs.Length];
                for (int i = 0; i < defs.Length; i++)
                    parts[i] = defs[i].name + "=" + members[i].Count;
                return string.Join(", ", parts);
            }
        }

        public static ArchetypeCatalog Load(string json, CardPool pool)
        {
            if (pool == null) return Empty;
            if (string.IsNullOrWhiteSpace(json)) return Empty;
            var file = JsonConvert.DeserializeObject<ArchetypeFile>(json);
            if (file?.archetypes == null || file.archetypes.Length == 0) return Empty;

            var defs = new List<ArchetypeDef>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in file.archetypes)
            {
                if (raw == null || string.IsNullOrWhiteSpace(raw.id) || string.IsNullOrWhiteSpace(raw.name))
                    continue;
                if (!seen.Add(raw.id.Trim())) continue;
                raw.id = raw.id.Trim();
                raw.name = raw.name.Trim();
                raw.setcodes = raw.setcodes ?? Array.Empty<int>();
                raw.card_ids = Clean(raw.card_ids);
                raw.honorary_card_ids = Clean(raw.honorary_card_ids);
                raw.name_keywords = Clean(raw.name_keywords);
                raw.desc_keywords = Clean(raw.desc_keywords);
                raw.exclude_keywords = Clean(raw.exclude_keywords);
                raw.icon_card_id = string.IsNullOrWhiteSpace(raw.icon_card_id) ? "" : raw.icon_card_id.Trim();
                defs.Add(raw);
            }
            if (defs.Count == 0) return Empty;

            var cardIdSets = new HashSet<string>[defs.Count];
            for (int i = 0; i < defs.Count; i++)
            {
                var ids = WhitelistIds(defs[i]);
                if (ids.Count > 0)
                    cardIdSets[i] = ids;
            }

            var members = new HashSet<string>[defs.Count];
            for (int i = 0; i < members.Length; i++)
                members[i] = new HashSet<string>(StringComparer.Ordinal);
            var byCard = new Dictionary<string, int[]>(StringComparer.Ordinal);

            int catchAll = -1;
            for (int i = 0; i < defs.Count; i++)
                if (defs[i].is_catch_all) { catchAll = i; break; }

            foreach (var card in pool.Cards)
            {
                var hits = new List<int>();
                for (int i = 0; i < defs.Count; i++)
                {
                    if (i == catchAll) continue;
                    if (!Matches(card, defs[i], cardIdSets[i])) continue;
                    members[i].Add(card.Id);
                    hits.Add(i + 1);
                }
                if (catchAll >= 0 && hits.Count == 0)
                {
                    members[catchAll].Add(card.Id);
                    hits.Add(catchAll + 1);
                }
                if (hits.Count > 0) byCard[card.Id] = hits.ToArray();
            }

            return new ArchetypeCatalog(defs.ToArray(), members, byCard);
        }

        public void BindSeries(CardPool pool)
        {
            if (pool == null) return;
            foreach (var card in pool.Cards)
            {
                var hits = Membership(card.Id);
                if (hits.Length == 1 && IsCatchAll(hits[0]))
                    card.Localize(card.Name, NameAt(hits[0]));
            }
        }

        public bool Contains(string cardId, int archetypeNumber)
        {
            if (archetypeNumber <= 0) return true;
            if (string.IsNullOrEmpty(cardId) || archetypeNumber > members.Length) return false;
            return members[archetypeNumber - 1].Contains(cardId);
        }

        public int[] Membership(string cardId) =>
            cardId != null && byCard.TryGetValue(cardId, out var hits) ? hits : Array.Empty<int>();

        public (string Name, int Owned, int Total) Progress(Album album, int archetypeNumber)
        {
            if (archetypeNumber < 1 || archetypeNumber > defs.Length)
                return ("", 0, 0);
            var set = members[archetypeNumber - 1];
            int owned = 0;
            if (album != null)
            {
                foreach (var id in set)
                    if (album.Known.Contains(id)) owned++;
            }
            return (defs[archetypeNumber - 1].name, owned, set.Count);
        }

        static HashSet<string> WhitelistIds(ArchetypeDef def)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (def.card_ids != null)
            {
                foreach (var id in def.card_ids)
                    if (!string.IsNullOrEmpty(id)) ids.Add(id);
            }
            if (def.honorary_card_ids != null)
            {
                foreach (var id in def.honorary_card_ids)
                    if (!string.IsNullOrEmpty(id)) ids.Add(id);
            }
            return ids;
        }

        static string[] Clean(string[] values)
        {
            if (values == null || values.Length == 0) return Array.Empty<string>();
            var list = new List<string>(values.Length);
            foreach (var value in values)
            {
                if (string.IsNullOrWhiteSpace(value)) continue;
                list.Add(value.Trim());
            }
            return list.ToArray();
        }

        static bool Matches(Card card, ArchetypeDef def, HashSet<string> cardIdSet)
        {
            if (card == null) return false;
            string name = card.Name ?? "";
            string desc = card.Description ?? "";
            if (Hits(name, def.exclude_keywords) || Hits(desc, def.exclude_keywords))
                return false;
            if (cardIdSet != null && cardIdSet.Count > 0)
                return !string.IsNullOrEmpty(card.Id) && cardIdSet.Contains(card.Id);
            if (card.Setcodes != null && card.Setcodes.Length > 0 && def.setcodes.Length > 0)
            {
                foreach (int cardCode in card.Setcodes)
                {
                    foreach (int want in def.setcodes)
                    {
                        if (want == 0) continue;
                        if (cardCode == want || (cardCode & 0x0FFF) == (want & 0x0FFF) && (want & 0xF000) == 0)
                            return true;
                    }
                }
            }
            return Hits(name, def.name_keywords) || Hits(desc, def.desc_keywords);
        }

        static bool Hits(string text, string[] keywords)
        {
            if (string.IsNullOrEmpty(text) || keywords == null || keywords.Length == 0) return false;
            foreach (var keyword in keywords)
                if (text.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            return false;
        }
    }
}
