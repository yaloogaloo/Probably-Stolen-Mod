using System;
using Newtonsoft.Json.Linq;

namespace DeepSpaceYGO
{
    /// <summary>
    /// Local OCG limit-change periods. Runtime never fetches the source URLs.
    /// </summary>
    internal sealed class OcgBanBook
    {
        public static readonly OcgBanBook Empty = new OcgBanBook(Array.Empty<OcgPeriod>());
        readonly OcgPeriod[] periods;

        OcgBanBook(OcgPeriod[] periods) => this.periods = periods;

        public int Count => periods.Length;
        public OcgPeriod PeriodAt(int index) =>
            periods.Length == 0 || index < 0 || index >= periods.Length ? null : periods[index];
        public OcgPeriod PeriodForWeek(int week) =>
            periods.Length == 0 || week < 1 ? null : periods[(week - 1) % periods.Length];

        public bool Matches(Week week)
        {
            if (week == null) return false;
            var expected = PeriodForWeek(week.number);
            string id = expected?.Id ?? "";
            var ids = expected?.CardIds ?? Array.Empty<string>();
            if (!string.Equals(week.banPeriod ?? "", id, StringComparison.Ordinal)) return false;
            var saved = week.banned ?? Array.Empty<string>();
            if (saved.Length != ids.Length) return false;
            for (int i = 0; i < ids.Length; i++)
                if (!string.Equals(saved[i], ids[i], StringComparison.Ordinal)) return false;
            return true;
        }

        public static OcgBanBook Load(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return Empty;
            var root = JObject.Parse(json);
            var arr = root["periods"] as JArray;
            if (arr == null || arr.Count == 0) return Empty;
            var list = new OcgPeriod[arr.Count];
            for (int i = 0; i < arr.Count; i++)
            {
                var item = arr[i];
                var ids = item["card_ids"]?.ToObject<string[]>() ?? Array.Empty<string>();
                list[i] = new OcgPeriod(
                    (string)item["id"] ?? "",
                    (string)item["effective"] ?? "",
                    ids);
            }
            return new OcgBanBook(list);
        }
    }

    internal sealed class OcgPeriod
    {
        public OcgPeriod(string id, string effective, string[] cardIds)
        {
            Id = id ?? "";
            Effective = effective ?? "";
            CardIds = cardIds ?? Array.Empty<string>();
        }

        public string Id { get; }
        public string Effective { get; }
        public string[] CardIds { get; }
    }
}
