using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace DeepSpaceTCG
{
    internal sealed class NpcRule
    {
        public string id {get;set;}
        public string group {get;set;}
        public decimal[] weekly_weight {get;set;}
        public decimal? daily_rate {get;set;}
        public string name_key {get;set;}
        public string dialogues_key {get;set;}
    }

    internal sealed class NewsRule
    {
        public string id {get;set;}
        public string title_key {get;set;}
        public string body_key {get;set;}
        public string image {get;set;}
        public string ImagePath => !string.IsNullOrWhiteSpace(image) &&
            image.IndexOfAny(new[]{'/','\\',':','\0'})<0 && !image.Contains("..") &&
            image.EndsWith(".png",StringComparison.OrdinalIgnoreCase) ? "Data/NewspaperImages/"+image : null;
    }

    internal static class LocalizationManager
    {
        static readonly string[] sections={"npcs","newspapers","ui","cards","decks"};
        static Dictionary<string,Dictionary<string,string>> text=new Dictionary<string,Dictionary<string,string>>();
        static Dictionary<Role,NpcRule> rules;
        public static NewsRule[] Reports {get;private set;}
        public static string Language {get;private set;}
        static readonly Dictionary<string,string> playerKeys=new Dictionary<string,string>();
        static readonly HashSet<string> noteTitles=new HashSet<string>();
        public static string PlayerName(string name)=>name!=null && playerKeys.TryGetValue(name,out var key) ? L.Npc(key) : name;
        public static bool IsNote(string title)=>title!=null && noteTitles.Contains(title);
        public static int Revision {get;private set;}
        public static NpcRule Rule(Role role)=>rules[role];
        public static string Get(string section,string key,string fallback="") =>
            key!=null && text.TryGetValue(section,out var db) && db.TryGetValue(key,out var value) ? value : fallback;

        public static void Load(string code,Func<string,string> read,Action<string> log,Action<string> warn)
        {
            string lang=string.IsNullOrEmpty(code)||!Regex.IsMatch(code,@"^[a-zA-Z0-9_-]+$")?"en":code;
            if(lang=="zh"||lang=="zh-Hans"||lang=="zh_CN") lang="zh-CN";
            else if(lang.StartsWith("en-",StringComparison.OrdinalIgnoreCase)||lang.StartsWith("en_",StringComparison.OrdinalIgnoreCase)) lang="en";
            else if(lang.StartsWith("es-",StringComparison.OrdinalIgnoreCase)||lang.StartsWith("es_",StringComparison.OrdinalIgnoreCase)) lang="es";
            var next=new Dictionary<string,Dictionary<string,string>>();
            foreach(var section in sections)
            {
                var merged=new Dictionary<string,string>();
                void Add(string locale)
                {
                    string path=$"Data/i18n/{locale}/{section}.json";
                    try
                    {
                        string json=read(path);
                        if(string.IsNullOrWhiteSpace(json)) return;
                        var values=JsonConvert.DeserializeObject<Dictionary<string,string>>(json);
                        if(values==null) return;
                        foreach(var pair in values)
                        {
                            if(string.IsNullOrWhiteSpace(pair.Value)) continue;
                            if(section=="npcs" && pair.Key.StartsWith("player.",StringComparison.Ordinal)) playerKeys[pair.Value]=pair.Key;
                            if(section=="ui" && pair.Key=="Binder.noteTitle") noteTitles.Add(pair.Value);
                            if(locale=="en"||locale==lang) merged[pair.Key]=pair.Value;
                        }
                    }
                    catch(Exception e){ warn(path+" "+e.Message); }
                }
                Add("en");
                // Recognize Chinese titles and roster names saved by older releases.
                if(lang!="zh-CN" && (section=="npcs"||section=="ui")) Add("zh-CN");
                if(lang!="en") Add(lang);
                next.Add(section,merged);
            }
            if(rules==null)
            {
                var npcs=JsonConvert.DeserializeObject<NpcRule[]>(read("Data/npcs.json"))
                    .ToDictionary(n=>(Role)Enum.Parse(typeof(Role),n.id));
                decimal total=0;
                foreach(Role role in Enum.GetValues(typeof(Role)))
                {
                    var n=npcs[role];
                    if(role==Role.Merchant)
                    {
                        if(n.group!="card_dealer"||n.weekly_weight?.Length!=7||n.weekly_weight.Any(v=>v<0||v>1)||n.daily_rate!=null)
                            throw new FormatException("npcs.json: "+role);
                    }
                    else
                    {
                        if(n.group!="other_npc"||n.daily_rate==null||n.daily_rate<0||n.daily_rate>1||n.weekly_weight!=null)
                            throw new FormatException("npcs.json: "+role);
                        if(role!=Role.Collector) total+=n.daily_rate.Value;
                    }
                }
                if(total>1) throw new FormatException("npcs.json: mutually exclusive daily rates exceed 1");
                var reports=JsonConvert.DeserializeObject<NewsRule[]>(read("Data/newspapers.json")).ToDictionary(n=>n.id);
                Reports=new[]{reports["champion"],reports["ban"],reports["market"]};
                rules=npcs;
            }
            text=next;
            Language=lang;
            Revision++;
            log($"当前语言={lang}, 回退语言=en, 已加载 NPC={rules.Count} 条, 报纸模板={Reports.Length} 条");
        }
        internal static void MergeExpansion(Expansion expansion, Action<string> warn)
        {
            if (expansion?.Read == null || !Expansion.Token(expansion.Id)) return;
            MergeExpansionSection("cards", expansion, warn);
            MergeExpansionSection("ui", expansion, warn);
            MergeExpansionNpcs(expansion, warn);
        }

        internal static void MergeExpansionNpcs(Expansion expansion, Action<string> warn)
        {
            if (expansion?.Read == null || !Expansion.Token(expansion.Id)) return;
            if (!text.TryGetValue("npcs", out var db) || db == null) return;
            // Keep every key already supplied by the base mod; expansion may only add favorite.* names.
            var locked = new HashSet<string>(db.Keys, StringComparer.Ordinal);
            string lang=string.IsNullOrEmpty(Language)?"en":Language;
            void Add(string locale)
            {
                string path=$"Data/i18n/{locale}/npcs.json";
                try
                {
                    string json=expansion.Read(path);
                    if(string.IsNullOrWhiteSpace(json)) return;
                    var values=JsonConvert.DeserializeObject<Dictionary<string,string>>(json);
                    if(values==null) return;
                    foreach(var pair in values)
                    {
                        if(string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value)) continue;
                        if(!pair.Key.StartsWith("favorite.", StringComparison.Ordinal)) continue;
                        if(pair.Key=="favorite.fallback" || locked.Contains(pair.Key)) continue;
                        db[pair.Key]=pair.Value;
                    }
                }
                catch(Exception e){ warn?.Invoke(expansion.Id+": "+path+" "+e.Message); }
            }
            // Fallback priority: active lang -> en -> zh-CN
            Add("zh-CN");
            Add("en");
            if(lang!="en") Add(lang);
        }

        static void MergeExpansionSection(string section, Expansion expansion, Action<string> warn)
        {
            if (!text.TryGetValue(section, out var db) || db == null) return;
            string prefix = expansion.Id + ".";
            string lang=string.IsNullOrEmpty(Language)?"en":Language;
            void Add(string locale)
            {
                string path=$"Data/i18n/{locale}/{section}.json";
                try
                {
                    string json=expansion.Read(path);
                    if(string.IsNullOrWhiteSpace(json)) return;
                    var values=JsonConvert.DeserializeObject<Dictionary<string,string>>(json);
                    if(values==null) return;
                    foreach(var pair in values)
                        if(pair.Key.StartsWith(prefix,StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(pair.Value))
                            db[pair.Key]=pair.Value;
                }
                catch(Exception e){ warn?.Invoke(expansion.Id+": "+path+" "+e.Message); }
            }
            // Fallback priority: active lang -> en -> zh-CN -> pack_meta.json / cards.csv
            Add("zh-CN");
            Add("en");
            if(lang!="en") Add(lang);
        }
        public static void Reset(){ rules=null; Reports=null; text.Clear(); playerKeys.Clear(); noteTitles.Clear(); Language=null; }
    }

    internal static class L
    {
        public static string Ui(string key)=>LocalizationManager.Get("ui",key);
        public static string F(string key,params object[] args)
        {
            string format=Ui(key);
            try { return string.Format(format,args); }
            catch(FormatException){ return format; }
        }
        public static string Npc(string key)=>LocalizationManager.Get("npcs",key);
        public static string News(string key)=>LocalizationManager.Get("newspapers",key);
        public static string Deck(string key)=>LocalizationManager.Get("decks",key,key);
        public static string Grade(string rarity)=>LocalizationManager.Get("ui","grade."+rarity,rarity);
        public static string[] Players()=>Enumerable.Range(0,8).Select(i=>Npc("player."+i)).ToArray();
    }

    internal static class NewspaperTemplateRenderer
    {
        static readonly Regex Token=new Regex(@"\{([^{}\[\]]+)(?:\[([^\]{}]*)\])?\}");
        public static string Render(string template, IDictionary<string,string[]> variables)
        {
            return Token.Replace(template??"",match=>{
                if(variables==null || !variables.TryGetValue(match.Groups[1].Value,out var values) || values==null) return "";
                int index=0;
                if(match.Groups[2].Success && !int.TryParse(match.Groups[2].Value,out index)) return "";
                return index>=0 && index<values.Length ? values[index]??"" : "";
            });
        }
    }
}
