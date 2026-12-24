using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace DeepSpaceTCG
{
    internal sealed class EffectAction
    {
        public string Op;
        public int Count = 1;
        public int Amount;
        public string AmountRef;
        public string Target;
        public string Category;
        public string Stage;
        public string Status;
        public string Cond;
        public bool PerHeads;
        public List<EffectAction> OnHeads;
        public List<EffectAction> OnTails;
        public List<EffectAction> Then;
        public List<EffectAction> Else;
    }

    internal sealed class EffectScript
    {
        public string Id;
        public string Trigger;
        public List<EffectAction> Actions = new List<EffectAction>();
    }

    /// <summary>
    /// Public effect registry. Base cards load from Data/battle_effects.json.
    /// Expansion packs register their own JSON through RegisterPackEffects; the main mod never hardcodes pack IDs.
    /// </summary>
    public static class EffectCatalog
    {
        static readonly Dictionary<string, EffectScript> scripts =
            new Dictionary<string, EffectScript>(StringComparer.Ordinal);
        static readonly HashSet<string> packIds = new HashSet<string>(StringComparer.Ordinal);

        internal static int Count => scripts.Count;

        internal static void Clear()
        {
            scripts.Clear();
            packIds.Clear();
        }

        public static int RegisterPackEffects(string packId, string jsonText)
        {
            if (string.IsNullOrWhiteSpace(packId) || string.IsNullOrWhiteSpace(jsonText)) return 0;
            packIds.Add(packId);
            return Merge(jsonText);
        }

        internal static int LoadBase(string jsonText)
        {
            var keep = new Dictionary<string, EffectScript>(StringComparer.Ordinal);
            foreach (var pair in scripts)
                if (packIds.Count > 0 && pair.Key.IndexOf('.') >= 0) keep[pair.Key] = pair.Value;
            scripts.Clear();
            int loaded = Merge(jsonText);
            foreach (var pair in keep) scripts[pair.Key] = pair.Value;
            EnsureDefaults();
            return loaded;
        }

        internal static EffectScript Resolve(string cardId, string category, string trigger)
        {
            trigger = string.IsNullOrEmpty(trigger) ? "on_play" : trigger;
            if (!string.IsNullOrEmpty(cardId) && scripts.TryGetValue(Key(cardId, trigger), out var exact))
                return exact;
            string fallback = DefaultId(category, trigger);
            if (scripts.TryGetValue(Key(fallback, trigger), out var shared))
                return shared;
            EnsureDefaults();
            return scripts.TryGetValue(Key(fallback, trigger), out shared) ? shared : Empty(fallback, trigger);
        }

        internal static bool HasDedicated(string cardId, string trigger) =>
            !string.IsNullOrEmpty(cardId) && scripts.ContainsKey(Key(cardId, trigger ?? "on_play"));

        internal static string DefaultId(string category, string trigger)
        {
            if (string.Equals(trigger, "on_attack", StringComparison.Ordinal))
                return "__default_pokemon_attack";
            switch (category)
            {
                case "item": return "__default_item";
                case "supporter": return "__default_supporter";
                case "stadium": return "__default_stadium";
                case "energy": return "__default_energy";
                default: return "__default_pokemon_attack";
            }
        }

        static string Key(string id, string trigger) => id + "|" + trigger;

        static EffectScript Empty(string id, string trigger) =>
            new EffectScript { Id = id, Trigger = trigger };

        static int Merge(string jsonText)
        {
            if (string.IsNullOrWhiteSpace(jsonText)) return 0;
            var root = JToken.Parse(jsonText);
            var list = root as JArray ?? root["effects"] as JArray;
            if (list == null) throw new FormatException("battle_effects.json missing effects array");
            int added = 0;
            foreach (var item in list)
            {
                var script = ParseScript(item as JObject);
                if (script == null) continue;
                scripts[Key(script.Id, script.Trigger)] = script;
                added++;
            }
            return added;
        }

        static EffectScript ParseScript(JObject obj)
        {
            if (obj == null) return null;
            string id = (string)obj["id"];
            if (string.IsNullOrWhiteSpace(id)) return null;
            string trigger = (string)obj["trigger"] ?? "on_play";
            var script = new EffectScript { Id = id, Trigger = trigger };
            if (obj["actions"] is JArray actions)
                foreach (var action in actions)
                    script.Actions.Add(ParseAction(action as JObject));
            return script;
        }

        static EffectAction ParseAction(JObject obj)
        {
            var action = new EffectAction();
            if (obj == null) return action;
            action.Op = ((string)obj["op"] ?? "").Trim();
            action.Target = (string)obj["target"];
            action.Category = (string)obj["category"];
            action.Stage = (string)obj["stage"];
            action.Status = (string)obj["status"];
            action.Cond = (string)obj["cond"];
            action.PerHeads = obj.Value<bool?>("per_heads") ?? false;
            if (obj["count"] != null) action.Count = obj.Value<int>("count");
            if (obj["amount"] != null)
            {
                if (obj["amount"].Type == JTokenType.Integer || obj["amount"].Type == JTokenType.Float)
                    action.Amount = obj.Value<int>("amount");
                else
                    action.AmountRef = (string)obj["amount"];
            }
            action.OnHeads = ParseList(obj["on_heads"] as JArray);
            action.OnTails = ParseList(obj["on_tails"] as JArray);
            action.Then = ParseList(obj["then"] as JArray);
            action.Else = ParseList(obj["else"] as JArray);
            return action;
        }

        static List<EffectAction> ParseList(JArray array)
        {
            if (array == null) return null;
            var list = new List<EffectAction>(array.Count);
            foreach (var item in array) list.Add(ParseAction(item as JObject));
            return list;
        }

        internal static void EnsureDefaults()
        {
            PutDefault("__default_pokemon_attack", "on_attack", new EffectAction { Op = "damage", Target = "foe_active", AmountRef = "attack" });
            PutDefault("__default_item", "on_play", new EffectAction { Op = "draw", Count = 1 });
            PutDefault("__default_supporter", "on_play", new EffectAction { Op = "draw", Count = 1 });
            PutDefault("__default_stadium", "on_play", new EffectAction { Op = "draw", Count = 1 });
            PutDefault("__default_energy", "on_play", new EffectAction { Op = "add_energy", Count = 1, Target = "self_best" });
        }

        static void PutDefault(string id, string trigger, EffectAction action)
        {
            string key = Key(id, trigger);
            if (scripts.ContainsKey(key)) return;
            scripts[key] = new EffectScript { Id = id, Trigger = trigger, Actions = { action } };
        }
    }
}
