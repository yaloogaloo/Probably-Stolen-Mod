using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace DeepSpaceTCG
{
    internal sealed class Expansion
    {
        internal string Id, NameZh, NameEn, NameEs, Pack, Cover;
        internal Dictionary<string,string> Names;
        internal CardPool Pool;
        internal Func<string,string> Read;
        internal Func<string,byte[]> Image;
        internal string Title
        {
            get
            {
                string loc = LocalizationManager.Get("cards", Id + ".title", null);
                if (!string.IsNullOrWhiteSpace(loc)) return loc;
                loc = LocalizationManager.Get("ui", Pack, null);
                if (!string.IsNullOrWhiteSpace(loc)) return loc;
                string lang = LocalizationManager.Language;
                if (!string.IsNullOrEmpty(lang) && Names != null && Names.TryGetValue(lang, out var mapped) && !string.IsNullOrWhiteSpace(mapped))
                    return mapped;
                if (lang?.StartsWith("zh", StringComparison.Ordinal) == true) return NameZh;
                if (lang?.StartsWith("es", StringComparison.Ordinal) == true && !string.IsNullOrWhiteSpace(NameEs)) return NameEs;
                return !string.IsNullOrWhiteSpace(NameEn) ? NameEn : NameZh;
            }
        }
        internal string Skin => "pack_dlc_" + Id;
        const string Header="id,name,type,rarity,base_price,weight,texture_path,description";
        internal static bool Token(string s) => !string.IsNullOrEmpty(s) &&
            s.All(c=>c>='a' && c<='z' || c>='0' && c<='9' || c=='_');

        static bool Qualified(string source,string key) =>
            key!=null && key.StartsWith(source+".",StringComparison.Ordinal) && Token(key.Substring(source.Length+1));

        static bool ImagePath(string path) => path.StartsWith("Textures/",StringComparison.Ordinal)
            && CardImages.Valid(path);

        static string ToCsv(string json)
        {
            var lines=new List<string>{Header};
            foreach (JObject row in JArray.Parse(json))
            {
                var fields=Header.Split(',').Select(k=>row[k]?.ToString() ?? "").ToArray();
                if(fields.Any(s=>s.Contains("\n") || s.Contains("\r")) || fields.Take(7).Any(s=>s.Contains(",")))
                    throw new FormatException("invalid card field");
                lines.Add(string.Join(",",fields));
            }
            return string.Join("\n",lines);
        }

        internal static Expansion Parse(string source,string meta,Func<string,string> read,
            Func<string,byte[]> image,string slots,CardPool catalog,Action<string> warn)
        {
            var data=JObject.Parse(meta);
            if(!(data.Value<bool?>("enabled") ?? true)) return null;
            var e=new Expansion { Id=(string)data["id"], NameZh=(string)data["name_zh"],
                NameEn=(string)data["name_en"], NameEs=(string)data["name_es"], Pack=(string)data["pack_item_id"],
                Cover=(string)data["cover"], Read=read, Image=image };
            if(data["names"] is JObject namesObj)
            {
                e.Names=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                foreach(var prop in namesObj.Properties())
                {
                    var val=prop.Value?.ToString();
                    if(!string.IsNullOrWhiteSpace(val)) e.Names[prop.Name]=val;
                }
            }
            if(!Token(source) || source!=e.Id || source=="deep_space_tcg" ||
                !Qualified(source,e.Pack)
                || string.IsNullOrWhiteSpace(e.NameZh) || string.IsNullOrWhiteSpace(e.NameEn)
                || e.Cover==null || !ImagePath(e.Cover))
                throw new FormatException("invalid pack_meta.json namespace, names or cover");
            var csv=read("Data/cards.csv");
            if(string.IsNullOrWhiteSpace(csv)) csv=ToCsv(read("Data/cards.json"));
            var lines=csv.TrimStart('\uFEFF').Replace("\r","").Split('\n');
            if(lines[0]!=Header) throw new FormatException("expected "+Header);
            var ids=new HashSet<string>(catalog.Cards.Select(c=>c.Id),StringComparer.OrdinalIgnoreCase);
            var accepted=new List<string>{Header};
            foreach(var line in lines.Skip(1).Where(l=>!string.IsNullOrWhiteSpace(l)))
            {
                var f=line.Split(',',8);
                var key=f[0].Trim();
                if(!Qualified(source,key) || !ids.Add(key))
                {
                    warn("duplicate or foreign card ID skipped: "+key);
                    continue;
                }
                if(f.Length!=8 || !ImagePath(f[6].Trim())) throw new FormatException("invalid image path or row: "+key);
                accepted.Add(line);
            }
            e.Pool=new CardPool(string.Join("\n",accepted),
                (data.Value<bool?>("reuse_slots") ?? true) ? slots : read("Data/slots.csv"));
            foreach(var card in e.Pool.Cards) card.Expansion=e;
            return e;
        }
    }
}
