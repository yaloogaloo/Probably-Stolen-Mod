using System;

namespace DeepSpaceTCG
{
    internal sealed class DialogueBook
    {
        static string Greeting(Role role)=>L.Npc(LocalizationManager.Rule(role).dialogues_key);
        public string duelist_greeting=>Greeting(Role.Duelist);
        public string bankrupt_greeting=>Greeting(Role.Bankrupt);
        public string buyer_fan=>Greeting(Role.Fan);
        public string weekly_merchant_here=>L.Npc("weekly_merchant_here");
        public string weekly_merchant_away=>L.Npc("weekly_merchant_away");
        public string mentor_tcg_1=>L.Npc("mentor_tcg_1");
        public string mentor_tcg_2=>L.Npc("mentor_tcg_2");
        public string mentor_tcg_3=>L.Npc("mentor_tcg_3");

        static bool HasCjk(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
                if (text[i] >= '\u4e00' && text[i] <= '\u9fff') return true;
            return false;
        }

        static string LocalizeFavorite(Role role, string favorite)
        {
            if (role == Role.Hoarder)
            {
                if (!string.IsNullOrWhiteSpace(favorite))
                {
                    string full = LocalizationManager.Get("ui", "Commission.typeName." + favorite, "");
                    if (!string.IsNullOrWhiteSpace(full)) return full;
                    string shortName = LocalizationManager.Get("ui", "type." + favorite, "");
                    if (!string.IsNullOrWhiteSpace(shortName)) return shortName;
                }
                string fallbackType = L.Npc("type.fallback");
                return !string.IsNullOrWhiteSpace(fallbackType) ? fallbackType : "special";
            }

            if (role == Role.Fan)
            {
                string lang = LocalizationManager.Language ?? "en";
                bool isZh = lang.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
                if (!string.IsNullOrWhiteSpace(favorite))
                {
                    if (isZh) return favorite;
                    string localized = LocalizationManager.Get("npcs", "favorite." + favorite, "");
                    if (!string.IsNullOrWhiteSpace(localized)) return localized;
                    if (!HasCjk(favorite)) return favorite;
                }
                string fallbackFav = L.Npc("favorite.fallback");
                return !string.IsNullOrWhiteSpace(fallbackFav) ? fallbackFav : "rare cards";
            }

            return favorite ?? "";
        }

        public string FormatMerchant(int price)=>Greeting(Role.Merchant).Replace("{price}",price.ToString());
        public string FormatBuyer(int budget,Role role,string favorite)
        {
            string fav = LocalizeFavorite(role, favorite);
            return Greeting(role)
                .Replace("{budget}", budget.ToString())
                .Replace("{favorite}", fav)
                .Replace("{type}", fav);
        }
    }
}
