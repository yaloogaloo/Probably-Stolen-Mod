using DeepSpaceTCG;
using System.Xml.Linq;

var package = Path.Combine("package", "deep_space_tcg");
if(args.Contains("--album-render"))
{
    RunAlbumRenderTests(package);
    return;
}
if(args.Contains("--luckmath") || args.Contains("--committee"))
{
    string ReadCore(string name) => File.ReadAllText(Path.Combine(package, "Data", name + ".csv"));
    LocalizationManager.Load("zh-CN", file => {
        try { return File.ReadAllText(Path.Combine(package,file)); }
        catch(FileNotFoundException) { return null; }
    }, Console.WriteLine, Console.WriteLine);
    var poolCore=new CardPool(ReadCore("cards"), ReadCore("slots"));
    var marketCore=new Market(ReadCore("market"));
    double[] BaseRow()
    {
        var row=new double[CardPool.Grades.Length];
        for(int g=0;g<row.Length;g++) row[g]=g==0?70:g==1?30:g==5?10:0;
        return row;
    }
    foreach(int luck in new[]{0,50,100})
    {
        var weights=LuckMath.ApplyWeights(BaseRow(),luck);
        Check(Math.Abs(weights.Sum()-1d)<1e-12,"luck normalize "+luck);
        Check(weights.All(w=>w>=0d),"luck non-negative "+luck);
    }
    var w0=LuckMath.ApplyWeights(BaseRow(),0);
    var w50=LuckMath.ApplyWeights(BaseRow(),50);
    var w100=LuckMath.ApplyWeights(BaseRow(),100);
    Check(w50[5]>w0[5] && w100[5]>w50[5],"SR weight rises with luck");
    var plain=new League();
    int rank0=0,rank100=0;
    var luckRng0=new Random(75); var luckRng100=new Random(75);
    for(int i=0;i<20000;i++)
    {
        rank0+=poolCore.DrawWithLuck(luckRng0,0,marketCore,plain).Sum(c=>CardPool.Rank(c));
        rank100+=poolCore.DrawWithLuck(luckRng100,100,marketCore,plain).Sum(c=>CardPool.Rank(c));
    }
    Check(rank100>rank0,"luck 100 raises mean pack rank");
    var bannedC=poolCore.Cards.First(c=>c.Rarity=="C");
    var bannedU=poolCore.Cards.First(c=>c.Rarity=="U");
    var banLeague=new League{result=new Week{players=new[]{new Player()},order=new[]{0},banned=new[]{bannedC.Id,bannedU.Id}}};
    var banRng=new Random(711);
    for(int i=0;i<80;i++)
    {
        var deck=Visit.BuildBattlerDeck(poolCore,banRng,banLeague);
        Check(deck.Length==20 && deck.All(id=>poolCore.Find(id)?.Rarity is "C" or "U"),"battler rarity");
        Check(deck.All(id=>banLeague.StatusOf(poolCore.Find(id),poolCore)!=Status.Banned),"battler zero banned");
    }
    var committeeLeague=new League{result=new Week{players=new[]{new Player()},order=new[]{0},
        banned=poolCore.Cards.Where(c=>c.Rarity is "SR" or "AR" or "SAR" or "UR" or "RR" or "R").Take(6).Select(c=>c.Id).ToArray()}};
    var slotHits=Enumerable.Range(0,9).Select(_=>new int[8]).ToArray();
    var committeeRng=new Random(712);
    for(int n=0;n<3000;n++)
    {
        var deal=Visit.BuildCommitteeCards(poolCore,committeeRng,0,committeeLeague);
        Check(deal.Length==9 && deal.All(id=>committeeLeague.StatusOf(poolCore.Find(id),poolCore)!=Status.Banned),"committee zero banned");
        for(int s=0;s<9;s++) slotHits[s][CardPool.Rank(poolCore.Find(deal[s]))]++;
    }
    Check(slotHits[0][3]>slotHits[0][4] && slotHits[0][4]>slotHits[0][5] && slotHits[0][7]>0,"jackpot slot");
    Check(slotHits[1][2]>slotHits[1][3] && slotHits[2][2]>slotHits[2][3],"second slots");
    Check(slotHits[3][2]>slotHits[3][1] && slotHits[4][2]>slotHits[4][1] && slotHits[5][2]>slotHits[5][1],"floor slots");
    Check(slotHits[6][0]+slotHits[6][1]==3000 && slotHits[7][0]+slotHits[7][1]==3000 && slotHits[8][0]+slotHits[8][1]==3000,"filler slots");
    Check(Visit.CommitteePickCost(0)==500 && Visit.CommitteePickCost(1)==1500 &&
          !Visit.CommitteeCanAfford(499,0) && Visit.CommitteeCanAfford(500,0) &&
          !Visit.CommitteeCanAfford(1499,1) && Visit.CommitteeCanAfford(1500,1),"committee prices");
    Console.WriteLine($"PASS: LuckMath, battler zero-ban, committee slots, pack rank {rank0}->{rank100}");
    return;
}
if(args.Contains("--dlc"))
{
    string dlcCards=Read("cards"), dlcSlots=Read("slots");
    var baseline=new CardPool(dlcCards,dlcSlots);

    var merged=new CardPool(dlcCards,dlcSlots);
    var template="docs/DeepSpaceTCG_Expansion_Template/";
    var meta=File.ReadAllText(template+"pack_meta.json");
    var warnings=new List<string>();
    Check(Expansion.Parse("sample_series",meta,_=>throw new Exception(),null,dlcSlots,merged,warnings.Add)==null,"disabled DLC");
    meta=meta.Replace("false","true");
    var dlcRows=CardPool.Grades.Select((g,i)=>new {id="sample_series.c"+i,name="Test"+i,type="fire",rarity=g,
        base_price=123,weight=10,texture_path="Textures/cards/c"+i+".png",description=""}).ToArray();
    var csv=File.ReadAllText(template+"Data/cards.csv").TrimEnd()+"\n"+string.Join("\n",dlcRows.Select(x=>
        $"{x.id},{x.name},fire,{x.rarity},123,10,{x.texture_path},"));
    var json=System.Text.Json.JsonSerializer.Serialize(dlcRows);
    var fromJson=Expansion.Parse("sample_series",meta,p=>p.EndsWith(".csv")?null:json,null,dlcSlots,merged,warnings.Add);
    Check(fromJson.Pool.Count==8,"DLC JSON");
    var customDlc=Expansion.Parse("sample_series",meta.Replace("\"reuse_slots\": true","\"reuse_slots\": false"),
        p=>p=="Data/slots.csv"?dlcSlots:csv,null,"invalid",merged,warnings.Add);
    Check(customDlc.Pool.Count==8,"DLC custom slots");
    try { Expansion.Parse("sample_series",meta.Replace("cover.png","../cover.png"),_=>csv,null,dlcSlots,merged,warnings.Add);
        throw new Exception("accepted unsafe cover"); } catch(FormatException) {}
    var exp=Expansion.Parse("sample_series",meta,_=>csv+"\ndstcg_001,x\nsample_series.c0,x",null,dlcSlots,merged,warnings.Add);
    merged.Merge(exp.Pool);
    Check(warnings.Count==2 && merged.Count==539 && merged.Find("dstcg_001").Expansion==null,"DLC conflicts");
    var a=new Random(123);var b=new Random(123);
    for(int i=0;i<500;i++) Check(merged.Draw(a).Select(x=>x.Id).SequenceEqual(baseline.Draw(b).Select(x=>x.Id)),"base odds unchanged");
    var m=new Market();var l=new League();
    Check(exp.Pool.DrawWithLuck(a,100,m,l,null,merged).All(c=>c.Expansion==exp),"exclusive DLC draw");
    var book=new Album();book.AddStored("sample_series.c0");
    var row=book.View(merged,m,l,new Album.Filter{Search="Sample Series",Grade=1}).Single();
    Check(row.Price==m.Price(row.Card,m.Premium(Status.Normal)) && new Visit{role=Role.Collector}.OfferPercent(row.Card,Status.Normal)==0,"DLC market and interest");
    Console.WriteLine("PASS: DLC CSV/JSON, conflicts, album, offers and isolated draws");
    return;
}
var tune = new FoilTuning(File.ReadAllText(Path.Combine(package,"foil_tuning.json")));
Check(tune.Values(5)[0]==.36f && tune.Values(6)[0]==.34f && tune.Values(7)[0]==.38f,"etch presets");
Check(tune.Values(2)[6]==0 && tune.Values(5)[6]==.42f && tune.Values(6)[6]==.45f && tune.Values(7)[6]==.48f,"custom relief presets");
var zeroUr = new FoilTuning("{'UR':{'_EtchStrength':0,'_GlitterStrength':0,'_RainbowStrength':0,'_GoldTintStrength':0,'_HoloBlend':0,'_CustomReliefStrength':0}}");
Check(zeroUr.Values(7)[0]==0 && zeroUr.Values(7)[5]==0 && zeroUr.Values(7)[6]==0 && zeroUr.Values(5)[0]==.14f,"UR zero hot-reload schema");
var changed = new FoilTuning("{'UR':{'_HoloBlend':0}}");
Check(changed.Values(7)[5]==0 && changed.Values(6)[5]==.78f,"foil rank override");
foreach(var invalidTuning in new[]{"{","{'C':{}}","{'R':{'_Wrong':0}}","{'UR':{'_EtchScale':0}}","{'SR':{'_GoldTintStrength':1.2}}"})
{
    try { new FoilTuning(invalidTuning); throw new Exception("accepted invalid foil settings"); }
    catch(FormatException) {}
    catch(Newtonsoft.Json.JsonException) {}
}
Console.WriteLine("PASS: foil presets, rank override, invalid settings");
var manifest = XDocument.Load(Path.Combine(package, "manifest.xml"));
var dll = manifest.Descendants("Assembly").Single().Value;
Check(File.Exists(Path.Combine(package, dll)), "DLL missing");
string Read(string name) => File.ReadAllText(Path.Combine(package, "Data", name + ".csv"));
string TestRead(string file)
{
    if(file=="Data/i18n/fr/ui.json") return "{\"Album.total\":\"Somme\",\"AlbumWindow.title\":null}";
    string path=Path.Combine(package,file);
    return File.Exists(path)?File.ReadAllText(path):null;
}
var vars=new Dictionary<string,string[]>{
    ["champion_name"]=new[]{"A"},["champion"]=new[]{"X","Y"},["underdog"]=null,
    ["banned"]=new string[]{null,"B"},["empty"]=Array.Empty<string>()
};
Check(NewspaperTemplateRenderer.Render("{champion_name}{champion_name[0]} {champion[1]}{banned[1]}",vars)=="AA YB","news rendering");
Check(NewspaperTemplateRenderer.Render("{champion[9]}{unknown}{banned[0]}{empty}{underdog[1]}{champion[-1]}{x[999999999999999]}",vars)=="","news null safety");
Check(new NewsRule{image="../news.png"}.ImagePath==null && new NewsRule{image=@"a\b.png"}.ImagePath==null &&
    new NewsRule{image=""}.ImagePath==null && new NewsRule{image="ok.png"}.ImagePath=="Data/NewspaperImages/ok.png","image isolation");
LocalizationManager.Load("fr",TestRead,Console.WriteLine,Console.WriteLine);
Check(L.Ui("Album.total")=="Somme" && L.Ui("AlbumWindow.title")=="Pokémon Binder" &&
    L.News("champion.title")=="Last week's champion","key fallback");
LocalizationManager.Load("ja",TestRead,Console.WriteLine,Console.WriteLine);
Check(L.Ui("Album.total")=="Total: " && Visit.Title(Role.Merchant)=="Card dealer" &&
    LocalizationManager.IsNote("导师笔记：宝可梦卡牌") && LocalizationManager.PlayerName("灯塔")=="Beacon","folder fallback");
LocalizationManager.Load("zh",TestRead,Console.WriteLine,Console.WriteLine);
Check(Visit.Title(Role.Merchant)=="卡牌商人" && L.News("ban.title")=="禁卡公告","switch back");
Console.WriteLine("PASS: locale switch, fallback, legacy names, image paths, indexed templates");
string cards = Read("cards"), slots = Read("slots");
var pool = new CardPool(cards, slots);
BattleCatalog.Load(File.ReadAllText(Path.Combine(package, "Data", "battle_cards.csv")));
EffectCatalog.LoadBase(File.ReadAllText(Path.Combine(package, "Data", "battle_effects.json")));
var options = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
var presets=DeckList.Parse(File.ReadAllText(Path.Combine(package,"Data/decks.json")));
pool.SetDecks(presets);
Check(pool.Decks.Length==26 && pool.Decks.All(d=>d.core_cards.Length==20 && d.core_cards.Distinct().Count()==16),"deck list");
var bad=presets.decks[0].core_cards;
string original=bad[0];
bad[0]="invalid";
try { presets.Validate(pool);throw new Exception("invalid ID accepted"); } catch(FormatException) {}
bad[0]=original;
var rows = cards.Trim().Split('\n').Skip(1).Select(line => line.Split(',')).ToArray();
string[] grades = ["C","U","R","RR","AR","SR","SAR","UR"];
Check(pool.Count == 531 && grades.Select(g => rows.Count(r => r[3] == g))
    .SequenceEqual(new[] {132,126,69,40,42,53,55,14}), "MVP distribution");
Check(rows.Select(r => r[2]).Distinct().Count() == 10, "types");

int[][] expected=slots.Trim().Split('\n').Skip(1).Select(l=>l.Split(',').Skip(1).Select(int.Parse).ToArray()).ToArray();
const int scale=1_000_000, trials=1_000_000;
Check(expected.All(row=>row.Sum()==scale),"release ppm scale");
var actual = expected.Select(_ => new int[8]).ToArray();
for (int roll = 0; roll < scale; roll++)
{
    var pack = pool.Draw(new FixedRoll(roll));
    Check(pack.Length == 5, "pack size");
    for (int s = 0; s < 5; s++) actual[s][Array.IndexOf(grades, pack[s].Rarity)]++;
}
for (int s = 0; s < 5; s++) Check(actual[s].SequenceEqual(expected[s]), $"slot {s+1}");
{
    var srRng = new Random(20261224);
    var slotHits = new[] { new int[8], new int[8], new int[8], new int[8] };
    int srFifth = 0;
    for (int i = 0; i < 100; i++)
    {
        var pack = pool.DrawSrPack(srRng);
        Check(pack.Length == 5, "sr pack size");
        if (pack[4].Rarity == "SR") srFifth++;
        for (int s = 0; s < 4; s++) slotHits[s][Array.IndexOf(grades, pack[s].Rarity)]++;
        Check(pack.Take(3).All(c => c.Rarity is "C" or "U"), "sr early slots");
    }
    Check(srFifth == 100, "sr fifth slot");
    Check(slotHits[0][0] + slotHits[0][1] == 100 && slotHits[1][0] + slotHits[1][1] == 100 &&
          slotHits[2][0] + slotHits[2][1] == 100, "sr slots 1-3 only C/U");
    Check(slotHits[3][5] + slotHits[3][6] + slotHits[3][7] <= 5, "sr slot 4 stays rare");
    Check(Market.SrPack == "deep_space_tcg.sr_booster" && Market.SrPackPrice == 3000, "sr pack price");
    Console.WriteLine($"PASS: 100 SR packs, fifth SR {srFifth}/100, slots 1-4 C/U/R mix {slotHits[3][0]}/{slotHits[3][1]}/{slotHits[3][2]}");
}
var rng = new Random(20261217);
int white = 0;
long sum=0,whiteValue=0;
var hits=new int[8];
var packHits=new int[8];
var seen = new HashSet<string>();
for (int i = 0; i < trials; i++)
{
    var pack = pool.Draw(rng);
    Check(pack.Take(3).All(c => c.Rarity is "C" or "U"), "early slots");
    int value=pack.Sum(c=>c.BasePrice);
    sum+=value;
    if (pack.All(c => CardPool.Rank(c) < 2)) {white++;whiteValue+=value;}
    foreach(int g in pack.Select(CardPool.Rank).Distinct())packHits[g]++;
    foreach(var c in pack)hits[CardPool.Rank(c)]++;
    foreach (var card in pack) seen.Add(card.Id);
}
double ev=0;
for(int g=0;g<8;g++){
    var group=pool.Cards.Where(c=>CardPool.Rank(c)==g).ToArray();
    ev+=expected.Sum(r=>r[g])/(double)scale*group.Sum(c=>(double)c.BasePrice*c.Weight)/group.Sum(c=>c.Weight);
    int ticket=0;
    foreach(var c in group){Check(pool.DrawGrade(g,new Boundary(ticket))==c,"coverage");ticket+=c.Weight;}
    Console.WriteLine($"{grades[g]} {hits[g]} cards in {packHits[g]} packs, interval={(double)trials/hits[g]:F2}");
}
Console.WriteLine($"seed=20261217 white={white}, mean={whiteValue/(double)white:F4}, EV={sum/(double)trials:F5}, exact={ev:F5}, seen={seen.Count}");
Check(whiteValue/(double)white < 100 && ev>=98 && ev<=105 &&
    sum>=98L*trials && sum<=105L*trials,"release balance");
var gold=pool.Cards.Where(c=>c.Rarity=="UR").ToArray();
var total=gold.Sum(c=>c.Weight);
foreach(var c in gold) Check(Enumerable.Range(0,total).Count(i=>pool.DrawGrade(7,new Boundary(i))==c)==c.Weight,"UR tickets");
Reject(null, slots);
Reject(cards.Replace("dstcg_002", "dstcg_001"), slots);
Reject(cards.Replace(",UR,", ",SAR,"), slots);
Reject(cards.Replace(",C,12,100", ",C,-1,100"), slots);
Reject(cards, slots.Replace("820000,180000,0", "820000,179999,1"));
Reject(cards.Replace(",1000000,100", ",1000000,0"), slots);
Reject(cards, slots.Replace("327304", "327303"));
Check(new CardPool(cards.Trim() + "\nextra,测试,草,C,1,100", slots).Count == 532, "expansion");
Console.WriteLine($"PASS: 531 cards, 5 x 1000000 rolls, UR boundaries, {white} white / 1000000 packs, 7 invalid inputs");
var market = new Market(Read("market"));
{
    double[] BaseRow()
    {
        var row=new double[CardPool.Grades.Length];
        for(int g=0;g<row.Length;g++) row[g]=g==0?70:g==1?30:g==5?10:0;
        return row;
    }
    foreach(int luck in new[]{0,50,100})
    {
        var weights=LuckMath.ApplyWeights(BaseRow(),luck);
        Check(Math.Abs(weights.Sum()-1d)<1e-12,"luck normalize "+luck);
        Check(weights.All(w=>w>=0d),"luck non-negative "+luck);
    }
    var w0=LuckMath.ApplyWeights(BaseRow(),0);
    var w50=LuckMath.ApplyWeights(BaseRow(),50);
    var w100=LuckMath.ApplyWeights(BaseRow(),100);
    Check(w50[5]>w0[5] && w100[5]>w50[5],"SR weight rises with luck");
    Check(LuckMath.GradeK("C")==0 && LuckMath.GradeK("U")==0 && LuckMath.GradeK("R")==0.2 &&
          LuckMath.GradeK("RR")==0.4 && LuckMath.GradeK("AR")==0.6 && LuckMath.GradeK("SR")==0.8 &&
          LuckMath.GradeK("SAR")==1 && LuckMath.GradeK("UR")==1,"luck k table");
    var plain=new League();
    var zeroA=new Random(61075); var zeroB=new Random(61075);
    for(int i=0;i<200;i++)
        Check(pool.DrawWithLuck(zeroA,0,market,plain).Select(c=>c.Id).SequenceEqual(pool.Draw(zeroB).Select(c=>c.Id)),"luck 0 matches base draw");
    int rank0=0,rank100=0;
    var luckRng0=new Random(75); var luckRng100=new Random(75);
    for(int i=0;i<20000;i++)
    {
        rank0+=pool.DrawWithLuck(luckRng0,0,market,plain).Sum(c=>CardPool.Rank(c));
        rank100+=pool.DrawWithLuck(luckRng100,100,market,plain).Sum(c=>CardPool.Rank(c));
    }
    Check(rank100>rank0,"luck 100 raises mean pack rank");
    Console.WriteLine($"PASS: LuckMath 0/50/100 normalize, k table, pack rank {rank0}->{rank100}");
}
Check(market.Price(null, 20000) == 100, "fixed pack");
Check(market.Premium(Status.Hot) == 30000 && market.Premium(Status.Cold) == 5000 &&
      market.Premium(Status.Normal) == 10000 && market.Premium(Status.Banned) == 20000, "market");
var ur = pool.Find("dstcg_050");
Check(market.Price(ur, market.Premium(Status.Banned)) == 2000000 && ur.BasePrice == 1000000, "fixed base");
var fan = new Visit { role = Role.Fan, favorite = Visit.Family(ur.Name) };
Check(fan.OfferPercent(ur, Status.Normal) == 175 && fan.OfferPercent(ur, Status.Banned) == 0, "fan");
var pika = new Visit { role=Role.Fan, favorite=Visit.Family(pool.Find("dstcg_045").Name) };
Check(pika.favorite=="皮卡丘" && pool.Cards.Count(c=>c.Name.Contains("皮卡丘"))==9 &&
    pool.Cards.All(c=>pika.OfferPercent(c,Status.Normal)==(c.Name.Contains("皮卡丘")?175:100)) &&
    fan.OfferPercent(pool.Find("dstcg_041"), Status.Normal)==175,"family");
var collector = new Visit { role = Role.Collector };
Check(collector.OfferPercent(ur, Status.Banned) == 200 && collector.OfferPercent(pool.Find("dstcg_038"), Status.Banned) == 200 && collector.OfferPercent(null, Status.Normal)==0, "collector");
Check(new Visit { role = Role.Fighter }.OfferPercent(ur, Status.Hot) == 140, "fighter");
for (int day = 1; day <= 365; day++)
{
    var plan = Agenda.Plan(day, 12345, pool);
    Check(plan.visits.All(v=>v.role!=Role.Collector),"native-only collector");
    if (day % 7 == 1) Check(plan.visits.Any(v => v.role == Role.Merchant), "Monday");
    foreach (var v in plan.visits)
    {
        Check(v.role switch
        {
            Role.Merchant => v.stock.Length == 6 && v.stock.All(s => s == Market.Pack),
            Role.Duelist => v.stock.Length == 5 && v.stock.All(s => s.StartsWith(Market.Prefix)),
            Role.Battler => v.battlerDeck?.Length == 20 && v.battlerDeck.All(id => pool.Find(id)?.Rarity is "C" or "U"),
            Role.Committee => v.committeeCards?.Length == 9 && v.committeeCards.All(id => pool.Find(id) != null),
            Role.Citizen => v.budget is >= 150 and <= 500,
            Role.Collector => v.budget is >= 2000 and <= 4500,
            _ => v.budget is >= 500 and <= 1500
        }, "stock or budget");
        if (!v.Seller && v.role != Role.Battler && v.role != Role.Committee) Check(v.OfferPercent(null, Status.Banned) == 100 &&
            (v.OfferPercent(ur, Status.Banned) != 0) == (v.role == Role.Collector), "buyer policy");
    }
}
{
    var bannedC=pool.Cards.First(c=>c.Rarity=="C");
    var bannedU=pool.Cards.First(c=>c.Rarity=="U");
    var banLeague=new League{result=new Week{players=new[]{new Player()},order=new[]{0},banned=new[]{bannedC.Id,bannedU.Id}}};
    var banRng=new Random(711);
    for(int i=0;i<80;i++)
    {
        var deck=Visit.BuildBattlerDeck(pool,banRng,banLeague);
        Check(deck.Length==20 && deck.All(id=>pool.Find(id)?.Rarity is "C" or "U"),"battler rarity");
        Check(deck.All(id=>banLeague.StatusOf(pool.Find(id),pool)!=Status.Banned),"battler zero banned");
    }
    var committeeLeague=new League{result=new Week{players=new[]{new Player()},order=new[]{0},
        banned=pool.Cards.Where(c=>c.Rarity is "SR" or "AR" or "SAR" or "UR" or "RR" or "R").Take(6).Select(c=>c.Id).ToArray()}};
    var slotHits=Enumerable.Range(0,9).Select(_=>new int[8]).ToArray();
    var committeeRng=new Random(712);
    for(int n=0;n<3000;n++)
    {
        var deal=Visit.BuildCommitteeCards(pool,committeeRng,0,committeeLeague);
        Check(deal.Length==9 && deal.All(id=>committeeLeague.StatusOf(pool.Find(id),pool)!=Status.Banned),"committee zero banned");
        for(int s=0;s<9;s++) slotHits[s][CardPool.Rank(pool.Find(deal[s]))]++;
    }
    Check(slotHits[0][3]>slotHits[0][4] && slotHits[0][4]>slotHits[0][5] && slotHits[0][7]>0,"jackpot slot");
    Check(slotHits[1][2]>slotHits[1][3] && slotHits[2][2]>slotHits[2][3],"second slots");
    Check(slotHits[3][2]>slotHits[3][1] && slotHits[4][2]>slotHits[4][1] && slotHits[5][2]>slotHits[5][1],"floor slots");
    Check(slotHits[6][0]+slotHits[6][1]==3000 && slotHits[7][0]+slotHits[7][1]==3000 && slotHits[8][0]+slotHits[8][1]==3000,"filler slots");
    Check(Visit.CommitteePickCost(0)==500 && Visit.CommitteePickCost(1)==1500 &&
          !Visit.CommitteeCanAfford(499,0) && Visit.CommitteeCanAfford(500,0) &&
          !Visit.CommitteeCanAfford(1499,1) && Visit.CommitteeCanAfford(1500,1),"committee prices");
    Console.WriteLine("PASS: battler decks and committee 9-card deals exclude banned cards");
}
var npcConfig=Newtonsoft.Json.JsonConvert.DeserializeObject<NpcRule[]>(TestRead("Data/npcs.json"));
foreach(var rule in npcConfig)
{
    if(rule.group=="card_dealer") rule.weekly_weight=new decimal[7];
    else rule.daily_rate=rule.id=="Duelist"?1m:0m;
}
LocalizationManager.Reset();
LocalizationManager.Load("en",path=>path=="Data/npcs.json"?Newtonsoft.Json.JsonConvert.SerializeObject(npcConfig):TestRead(path),
    Console.WriteLine,Console.WriteLine);
Check(Enumerable.Range(1,14).All(day=>Agenda.Plan(day,12345,pool).visits.Single().role==Role.Duelist),"configured NPC probability");
LocalizationManager.Reset();
LocalizationManager.Load("zh",TestRead,Console.WriteLine,Console.WriteLine);
Console.WriteLine("PASS: merchant disabled and daily duelist=1 for 14 days");
var plans=Enumerable.Range(1,10000).Select(day=>Agenda.Plan(day,12345,pool)).ToArray();
Check(plans.All(p=>p.visits.Count(v=>v.role!=Role.Merchant)<=1),"guest limit");
Console.WriteLine($"10000 days: buyers {plans.Count(p=>p.visits.Any(v=>!v.Seller))}, singles {plans.Count(p=>p.visits.Any(v=>v.role==Role.Duelist))}");
string NameOf(string id)=>pool.Find(id).Name;
void CheckBoard(Week w)
{
    Check(w.banned.Length==2 && w.hot.Length==10 && w.cold.Length==10 &&
        w.banned.Concat(w.hot).Concat(w.cold).Select(NameOf).Distinct().Count()==22,"weekly name quotas");
}
var pairRng=new Random(63);
foreach(var x in pool.Decks)
foreach(var y in pool.Decks.Where(d=>d!=x))
{
    for(int attempt=0;attempt<20;attempt++)
    {
        var w=new Week{order=new[]{0,1,2,3},players=new[]{new Player{deck=x.core_cards},null,null,new Player{deck=y.core_cards}}};
        w.AssignTrends(pool,pairRng);
        CheckBoard(w);
        Check(w.banned.Concat(w.hot).All(x.core_cards.Contains) && w.cold.All(y.core_cards.Contains),"deck origin");
    }
}
Console.WriteLine("PASS: 650 ordered pairs x 20, 22 unique names and deck origin");
{
    var old=new League{seed=20261217};
    old.Sync(7,true,pool);
    var w=old.result;
    w.players[w.order[0]].UseDeck(pool.Decks[1]);
    w.players[w.order.Last()].UseDeck(pool.Decks[13]);
    string[] Ids(string text)=>text.Split(' ').Select(code=>"dstcg_"+code).ToArray();
    w.banned=Ids("255 267");
    w.hot=Ids("397 438 490 484 439 271 427 370 374 475");
    w.cold=Ids("460 039 395 411 261 270 413 371 256 446");
    var beforeRank=w.order.ToArray();
    old.outstanding=123;
    old=Newtonsoft.Json.JsonConvert.DeserializeObject<League>(Newtonsoft.Json.JsonConvert.SerializeObject(old));
    old.Sync(8,false,pool);
    CheckBoard(old.result);
    var repaired=old.result;
    Check(repaired.order.SequenceEqual(beforeRank) && old.outstanding==123 &&
        repaired.banned.SequenceEqual(w.banned) && repaired.hot.SequenceEqual(w.hot) &&
        repaired.cold.Intersect(w.cold).Count()==9,"legacy conflict repair");
    foreach(var id in Ids("255 256"))
        Check(old.StatusOf(pool.Find(id),pool)==Status.Banned,"shared ban "+id);
    var saved=Newtonsoft.Json.JsonConvert.SerializeObject(old);
    old=Newtonsoft.Json.JsonConvert.DeserializeObject<League>(saved);
    old.Sync(8,false,pool);
    Check(old.result.cold.SequenceEqual(repaired.cold) && old.outstanding==123,"idempotent repair");
    Console.WriteLine("PASS: 255/256 banned, replacement "+repaired.cold.Except(w.cold).Single()+", stable save and payout");
}
for (int pick = 0; pick < 4; pick++)
{
    var bets = new League { seed = 20 };
    bets.Sync(1, false, pool);
    var w = bets.current;
    Check(!w.PlaceBet(6, pick, 10, 50) && !w.PlaceBet(2, pick, 60, 50) &&
          !w.PlaceBet(1, pick, -1, 50) && w.PlaceBet(5, pick, 10, 50) &&
          !w.PlaceBet(5, pick, 10, 50), "bet restrictions");
    bets.Sync(7, true, pool);
    bets.Sync(7, true, pool);
    bets.Sync(8, false, pool);
    Check(bets.outstanding == (bets.result.order[0] == pick ? 40 : 0), "single payout");
    bets.NextMonday(8, pool);
    Check(bets.current.number == 3 && bets.agenda.day == 15, "debug advance");
}
Console.WriteLine("PASS: 365 daily schedules, budgets, premiums, 4 bet outcomes and rollover");
var league = new League { seed = 20261217 };
bool upset=false;
for (int n = 1; n <= 200; n++)
{
    int sunday = n * 7;
    league.Sync(sunday - 6, false, pool);
    var current = league.current;
    Check(current.number == n && current.order.Length == 0 && current.players.Length == 8 &&
        current.players.Select(p => p.name).Distinct().Count() == 8 &&
        current.players.Select(p=>p.deckId).Distinct().Count()==8 && current.players.All(p=>p.deck.SequenceEqual(pool.Decks.Single(d=>d.deck_id==p.deckId).core_cards)), "players");
    Check(league.roster.Length==8 && current.players.All(p=>league.roster.Single(r=>r.name==p.name).deckIds.Contains(p.deckId)),"eight-player pool");
    Check(current.players.Select(p=>p.name).Distinct().Count()==8,"eight entrants");
    Check((league.result?.number ?? 0) == n - 1, "previous week");
    league.Sync(sunday, false, pool);
    Check(current.order.Length == 0, "early draw");
    var copy = System.Text.Json.JsonSerializer.Deserialize<League>(
        System.Text.Json.JsonSerializer.Serialize(league, options), options);
    copy=Newtonsoft.Json.JsonConvert.DeserializeObject<League>(Newtonsoft.Json.JsonConvert.SerializeObject(copy));
    copy.Sync(sunday + 1, false, pool);
    league.Sync(sunday, true, pool);
    league.Sync(sunday, true, pool);
    Check(current.order.Order().SequenceEqual(Enumerable.Range(0,8)) && current.wins.Sum()==28 && copy.result.order.SequenceEqual(current.order)
        && copy.result.banned.SequenceEqual(current.banned), "settlement recovery");
    CheckBoard(current);
    var first = current.players[current.order[0]].deck;
    var fourth = current.players[current.order.Last()].deck;
    Check(current.banned.Length==2 && current.hot.Length==10 && current.cold.Length==10 &&
        current.banned.Concat(current.hot).Concat(current.cold).Distinct().Count()==22 &&
        current.banned.All(first.Contains) && current.hot.All(first.Contains) &&
        current.cold.All(fourth.Contains),"2/10/10 rotation");
    if(n==1)
    {
        Console.WriteLine($"Sample seed={league.seed} week={n}: {current.players[current.order[0]].name} vs {current.players[current.order.Last()].name}");
        foreach(var list in new[]{current.banned,current.hot,current.cold})
            Console.WriteLine(string.Join(" ",list.Select(k=>k.Substring(6)+pool.Find(k).Name)));
    }
    upset |= current.players[current.order[0]].weight < current.players.Min(p=>p.weight)+.00001;
    foreach (var card in pool.Cards)
    {
        var status = league.StatusOf(card,pool);
        if (current.banned.Select(NameOf).Contains(card.Name)) Check(status == Status.Banned, "ban overrides");
        else if (current.hot.Select(NameOf).Contains(card.Name)) Check(status == Status.Hot, "champion overrides");
        else if (current.cold.Select(NameOf).Contains(card.Name)) Check(status == Status.Cold, "fourth");
        else Check(status == Status.Normal, "no influence");
    }


}
Check(upset,"upsets");
var legacy=new League{seed=42};
legacy.Sync(1,false,pool);
var previousId=legacy.current.players[0].deckId;
legacy.current.players[0].deck=legacy.current.players[0].deck.Take(3).ToArray();
legacy.Sync(1,false,pool);
Check(legacy.current.players[0].deck.Length==20 && legacy.current.players[0].deckId==previousId,"restore short deck");
legacy.current.players[0].deckId=null;
legacy.current.pick=2;legacy.current.stake=15;
legacy.Sync(2,false,pool);
Check(legacy.current.players.All(p=>!string.IsNullOrEmpty(p.deckId)) && legacy.current.stake==15 && legacy.current.pick==2,"legacy lineup migration");
{
    var contest=new League{seed=606};
    contest.Sync(1,false,pool);
    var legal=pool.Decks[0].core_cards;
    var illegal=legal.ToArray();
    illegal[0]="dstcg_038"; illegal[1]="dstcg_050"; illegal[2]="dstcg_435";
    contest=Newtonsoft.Json.JsonConvert.DeserializeObject<League>(Newtonsoft.Json.JsonConvert.SerializeObject(contest));
    contest.Sync(7,false,pool);
    var week66=contest.current;
    Check(!week66.CanEnter(false,legal,pool,contest)
        && !week66.CanEnter(true,legal.Take(19).ToArray(),pool,contest) && !week66.CanEnter(true,illegal,pool,contest)
        && week66.CanEnter(true,legal,pool,contest),"weekly eligibility");
    Check(contest.SettleWithPlayer(pool,legal,true,out int placement) && week66.wins.Sum()==36 &&
        contest.awards.Single().rank==placement && !contest.SettleWithPlayer(pool,legal,true,out _),"9 player league");
    contest.Sync(8,false,pool);
    Check(!contest.current.feePaid && !contest.awards.Single().Complete,"next Monday");
    int[] rewards66={5000,3000,1000,500,500,500,200,100,100};
    for(int r66=1;r66<=9;r66++){
        var n66=new PrizeNotice{rank=r66,week=1,delivered=true};
        int received66=0;
        Check(n66.Claim(0,x=>received66+=x) && received66==rewards66[r66-1],"prize");
        n66=Newtonsoft.Json.JsonConvert.DeserializeObject<PrizeNotice>(Newtonsoft.Json.JsonConvert.SerializeObject(n66));
        Check(!n66.Claim(received66,_=>throw new Exception()),"no double claim");
        Console.WriteLine($"rank={r66} paid={received66} replay=blocked");
    }
    Console.WriteLine($"TCG fee=500 duplicate/19/open rejected; 9 players games=36 placement={placement}");
}
var sums=new Album();
var game=new League();
Check(sums.Total(pool,market,game)==0,"empty");
sums.AddStored("dstcg_001",12);sums.AddStored("dstcg_050",2);
Check(sums.Total(pool,market,game)==2000144,"all grades included");
var testFilter=new Album.Filter();
var cached=sums.View(pool,market,game,testFilter);
testFilter.Page=1;
Check(ReferenceEquals(cached,sums.View(pool,market,game,testFilter)),"view reuse");
testFilter.Grade=8;
Check(sums.View(pool,market,game,testFilter).Length==1,"filtered cache");
testFilter.Grade=0;
game.result=new Week { order=new[]{0,1,2,3},players=new[]{new Player{deck=new[]{"dstcg_001"}},null,null,new Player{deck=new[]{"dstcg_050"}}}};
Check(sums.Total(pool,market,game)==1000432,"hot and cold valuation");
Check(!ReferenceEquals(cached,sums.View(pool,market,game,testFilter)),"reprice cached rows");
sums.TakeOneStored("dstcg_001");
Check(sums.Total(pool,market,game)==1000396,"extraction");
sums.RestoreStored("dstcg_050=2147483647");
Check(sums.Total(pool,market,new League())==1000000L*int.MaxValue,"64-bit");
Check(Album.ValueLabel(long.MaxValue)=="总价值：9,223,372,036,854,775,807","non-wrapping format");
for(int rank=0;rank<8;rank++)
{
    var sound=new PackAudio();
    Check(!sound.StartImpact(rank,.87f,1) && sound.StartImpact(rank,.88f,2)==(rank>=6) &&
        !sound.StartImpact(rank,1,3) && sound.Waiting(2.1f)==(rank>=6) && !sound.Waiting(2.15f),"impact gate");
}
Console.WriteLine("PASS: 26 presets, 520 references, migration, 64-bit totals, gold impact once");
Console.WriteLine("PASS: 200 weekly tournaments, rollover, conflicts, fixed pack and premiums");
foreach (string sprite in grades.Where(g=>g!="AR").Select(g => "card_" + g).Append("booster").Append("album"))
{
    var png = File.ReadAllBytes(Path.Combine(package, "Textures", "Items", sprite + ".png"));
    Check(System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)) == (sprite=="album"?64:16) &&
        System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)) == (sprite=="album"?48:sprite=="booster"?32:16), sprite);
}
var report = Market.Summary(pool.Cards.Concat(pool.Cards)).Where(s => !s.StartsWith(" ")).ToArray();
Check(report.SequenceEqual(new[]{"★ UR ×28","★ SAR ×110","★ SR ×106","★ AR ×84","RR ×80","R ×138","U ×252","C ×264"}), "summary");
for (int free = 0; free <= 13; free++)
{
    int remaining = 3, held = 0, space = free;
    while (remaining > 0 && Delivery.TryPack<int>(pool.Draw(rng), (_, staged) =>
    {
        staged.Add(++held);
        return --space >= 0;
    }, () => { remaining--; space+=2; return true; }, _ => { held--; space++; })) {}
    int opened = Math.Max(0, (free - 2) / 3);
    Check(remaining == 3 - opened && held == opened * 5 && space == free - opened * 3, "partial batch");
}
int removed = 0;
Check(!Delivery.TryPack<int>(pool.Draw(rng), (_, s) => { s.Add(1); return true; },
    () => false, _ => removed++) && removed == 5, "consume failed");
removed = 0;
try
{
    Delivery.TryPack<int>(pool.Draw(rng), (_, s) => { s.Add(1); if (s.Count == 3) throw new InvalidOperationException(); return true; },
        () => true, _ => removed++);
}
catch (InvalidOperationException) { }
Check(removed == 3, "placement exception");
Console.WriteLine("PASS: 532 IDs, 365 days, 9 sprites, summary, partial batches, rollback");
var album=new Album();
var copiesOwned=Enumerable.Repeat(pool.Find("dstcg_001"),12).Concat(Enumerable.Repeat(ur,5000)).ToArray();
Check(album.Discover(copiesOwned).Count==2 && album.Discover(copiesOwned).Count==0,"new unlock once");
string data=album.Save();
album.Restore("");
Check(album.Known.Count==0,"slot isolation");
album.Restore(data);
var sale=new League();
var stacks=album.Snapshot(pool,copiesOwned,market,sale);
Check(stacks.Length==531 && stacks.Count(r=>r.Known)==2 && stacks[0].Count==12 &&
      stacks.Sum(r=>r.Value)==5000000144L,"stacks and 64-bit value");
var sold=album.Snapshot(pool,Array.Empty<Card>(),market,sale);
Check(sold.Sum(r=>r.Value)==0 && sold.Count(r=>r.Known)==2,"sales retain discoveries");
var query=new Album.Filter{ Grade=8, Type=2, Ownership=1, Page=0 };
Check(query.Apply(stacks).Single().Card==ur && query.Page==0,"combined filters");
query.Ownership=2;
Check(query.Apply(stacks).All(r=>r.Count==0 && r.Card!=ur) && query.Apply(sold).Any(r=>r.Card==ur),"not copiesOwned filter");
var trending=album.Snapshot(pool,copiesOwned,market,league);
for(int i=1;i<=3;i++)
{
    var filtered=new Album.Filter{Trend=i}.Apply(trending);
    Check(filtered.All(r=>(int)league.StatusOf(r.Card,pool)==i) &&
        filtered.Length==trending.Count(r=>(int)r.Status==i),"weekly filter");
}
for(int sort=0;sort<4;sort++)
foreach(bool desc in new[]{false,true})
{
    var ordered=new Album.Filter{ Sort=sort, Descending=desc }.Apply(stacks);
    int Key(Album.Row row)=>sort switch{0=>int.Parse(row.Card.Id.Split('_')[1]),1=>CardPool.Rank(row.Card),2=>row.Price,_=>0};
    Check(ordered.Zip(ordered.Skip(1),(a,b)=>desc?Key(a)>=Key(b):Key(a)<=Key(b)).All(v=>v),"sort direction");
}
foreach(int fps in new[]{30,60,144})
for(int rank=0;rank<8;rank++)
{
    var pull=new Seal();
    var motion=new SealMotion();
    float now=0,dt=1f/fps;
    void Hold(float x,int frames)
    {
        pull.Move(x);
        for(int n=0;n<frames;n++) motion.Advance(rank,pull,now+=dt,dt);
    }
    pull.Grab(0,0);
    Hold(.64f,fps);
    Check(motion.Amplitude==0,"no early rumble");
    Hold(.65f,fps);
    float initial=motion.Amplitude;
    Check((initial>0)==(rank>=5),"charge threshold");
    Hold(.85f,fps);
    float high=motion.Amplitude,hz=motion.Hz;
    Hold(1f,fps*3);
    float full=motion.Amplitude;
    Check(!pull.Finished && motion.Burst==0,"holding does not commit");
    Check(rank<5 ? motion.Amplitude==0 : motion.Amplitude>high && high>initial && motion.Hz>hz,"growing sustained charge");
    Hold(.6f,1);
    Check(rank<5 || (motion.Amplitude>0 && motion.Amplitude<full),"smooth reversal");
    Hold(.6f,fps);
    Check(motion.Amplitude==0,"reverse clears charge");
    Hold(.84f,fps);
    pull.Release();
    pull.Advance(.2f);
    motion.Advance(rank,pull,now+=.2f,.2f);
    Check(motion.Amplitude==0 && motion.Burst==0 && !pull.Finished,"failed pull no burst");
    pull.Grab(0,0);
    Hold(.85f,fps);
    pull.Release();
    motion.Advance(rank,pull,now,dt);
    Check(pull.Finished && (motion.Burst==1)==(rank>=6),"release burst");
    motion.Advance(rank,pull,now+.30f,.30f);
    Check((motion.Amplitude>0)==(rank>=6),"burst tail");
    motion.Advance(rank,pull,now+.37f,.07f);
    Check(motion.Amplitude==0 && motion.Burst==0,"burst stopped");
}
Console.WriteLine("PASS: charge, hold, reversal and burst at 30/60/144 fps, 8 grades");
var seal=new Seal();
Check(!seal.Grab(.97f,0) && seal.Grab(.1f,0),"left edge");
seal.Move(.55f);
Check(Math.Abs(seal.Progress-.5f)<.0001f,"relative grab");
seal.Move(1.2f);
Check(!seal.Finished && seal.Progress==1,"full travel waits for release");
seal.Move(.28f);
Check(Math.Abs(seal.Progress-.2f)<.0001f,"reverse after crossing threshold");
seal.Move(-.3f);
Check(seal.Progress==0,"left clamp");
seal.Move(.55f);
seal.Release();
seal.Advance(.09f);
Check(!seal.Finished && Math.Abs(seal.Progress-.25f)<.0001f,"smooth return");
seal.Advance(.09f);
Check(seal.Progress==0 && seal.Grab(0,0),"returned and rearmed");
seal.Move(.8499f);
seal.Release();
seal.Advance(.04f);
Check(!seal.Finished && seal.Grab(0,0) && seal.Progress==0,"interrupt spring");
seal.Move(1);
seal.Release(cancelled:true);
seal.Advance(.2f);
Check(!seal.Finished && seal.Progress==0 && seal.Grab(0,0),"lost capture cancels");
seal.Move(.85f);
seal.Release();
Check(seal.Finished && seal.Progress==1,"inclusive release threshold");
seal=new Seal();
seal.Click();
seal.Advance(.12f);
Check(!seal.Finished && seal.AutoPull && seal.Progress>0,"single click starts auto pull");
seal.Advance(.12f);
Check(seal.Finished && !seal.AutoPull,"auto tear finishes");
Console.WriteLine("PASS: bidirectional seal, release threshold, rebound, retry, cancellation, click");
seal=new Seal();
seal.Skip();
for(int i=0;i<5;i++)
{
    Check(RevealTiming.Flight(i,.8f)==1 && RevealTiming.Flip(i,.8f)==0,"backs before flip");
    Check(RevealTiming.Flip(i,RevealTiming.End)==1,"skip reveals all faces");
    float mid=.94f+.17f*i;
    Check(Math.Abs(RevealTiming.Flip(i,mid)-.5f)<.001f,"flip interval");
    if(i<4) Check(RevealTiming.Flip(i+1,mid)==0,"next card still hidden");
}
Check(seal.Finished && !seal.Grab(.01f,0),"skip terminal");
{
    int[] ranks={0,5,7,6,1};
    foreach(int fps in new[]{15,30,60,144})
    {
        int flips=0;
        var revealed=new List<int>();
        for(int f=1;f<=2*fps;f++)
        {
            var cue=PackAudio.Crossed((f-1f)/fps,(float)f/fps,ranks);
            if(cue.flip) flips++;
            if(cue.reveal>=0) revealed.Add(cue.reveal);
        }
        Check(flips==5 && revealed.SequenceEqual(Enumerable.Range(0,5)),"reveal audio "+fps);
    }
    Check(PackAudio.Crossed(0,RevealTiming.End,ranks)==(true,2),"early skip picks UR");
    Check(PackAudio.Crossed(1.33f,RevealTiming.End,ranks)==(true,3),"mid skip excludes revealed UR");
    Check(PackAudio.Crossed(1.52f,RevealTiming.End,ranks)==(false,4),"last flip already played");
    Check(PackAudio.Crossed(RevealTiming.End,2,ranks)==(false,-1),"no replay");
    Check(new PackAudio().Pull(.001f,0),"instant zipper");
    Console.WriteLine("PASS: 5 flips and reveals at 15/30/60/144 fps, early/mid/late skip, no replay");
}
for(int peak=0;peak<8;peak++)
{
    var five=Enumerable.Repeat(pool.Cards[0],5).ToArray();
    five[peak%5]=pool.Cards.First(c=>CardPool.Rank(c)==peak);
    Check(Seal.Peak(five)==peak,"peak rarity");
}
Console.WriteLine("PASS: UR weights, 5012 holdings, unlock persistence, filters, 8 sort modes, seal/skip/8 peak grades");
bool testing=Acceptance.Enabled(Read("dev_test"));
Check(!testing && Acceptance.Price(testing,market.PackPrice)==100,"release");
Check(!Acceptance.Enabled(null) && !Acceptance.Enabled("temp_test_mode\r\nfalse") &&
      Acceptance.Price(false,market.PackPrice)==100 && Acceptance.Slots(false)=="Data/slots.csv" &&
      Read("slots.release")==slots,"release restore");
Check(expected[3].SequenceEqual(new[]{539360,400000,55000,5000,600,40,0,0}) &&
      expected[4].SequenceEqual(new[]{327304,550000,105000,15000,2400,260,35,1}),"release odds");
var preview=new CardPool(cards,Read("slots.test"));
Check(preview.Draw(new FixedRoll(9999))[4].Rarity=="UR" &&
      preview.Draw(new FixedRoll(0))[4].Rarity=="R","legacy 10000-ticket table");
Reject(cards,slots.Replace("820000,180000","8200,1800"));
Check(Intro.NeedsVisit(1,false,false,false) && Intro.NeedsVisit(28,false,false,false) &&
    !Intro.NeedsVisit(1,true,false,false) && !Intro.NeedsVisit(1,false,true,false) &&
    !Intro.NeedsVisit(1,false,false,true),"new and legacy mentor event gate");
Check(Intro.AlreadyReceived(3,false,false) && Intro.AlreadyReceived(0,false,true) &&
    Intro.AlreadyReceived(0,true,false) && !Intro.AlreadyReceived(2,false,false),"legacy intro markers");
foreach(bool bagHasRoom in new[]{true,false})
foreach(bool noteHasRoom in new[]{true,false})
{
    bool gotBook=false,gotNote=false;
    int books=0,notes=0;
    void Attempt(bool started,bool freeBook,bool freeNote)
    {
        Intro.Deliver(started,Intro.Complete(started,gotBook,gotNote),gotBook,gotNote,
            ()=>freeBook,()=>{books++;gotBook=true;},()=>freeNote,()=>{notes++;gotNote=true;});
    }
    Attempt(false,true,true);
    Check(books==0 && notes==0,"no startup gift");
    Attempt(true,bagHasRoom,noteHasRoom);
    Check(gotBook==bagHasRoom && gotNote==noteHasRoom && Intro.Complete(true,gotBook,gotNote)==(bagHasRoom && noteHasRoom),"pending handover");
    Attempt(true,true,true);
    Attempt(true,true,true);
    Check(books==1 && notes==1,"each gift once after retry");
}
Console.WriteLine("PASS: day-one gate, migrated saves, no initial delivery, 4 capacity cases, retry and replay");
var plan1=Agenda.Plan(1,42,preview);
var stock=plan1.visits.Single(v=>v.role==Role.Merchant).stock;
Check(stock.Length==6 && stock.All(k=>k==Market.Pack),"day one stock");
var firstPack=preview.Draw(rng);
var firstAlbum=new Album();
Check(Delivery.TryPack<Card>(firstPack,(c,s)=>{s.Add(c);return true;},()=>true,_=>{}) &&
    firstAlbum.Discover(firstPack).Count>0 &&
    firstAlbum.Snapshot(preview,firstPack,market,new League()).Sum(r=>r.Count)==5,"opening to binder");
foreach(var c in pool.Cards)
{
    string prefix="Textures/cards/"+c.Id;
    Check(c.TexturePath==prefix+".png" &&
        CardImages.Paths(c).SequenceEqual(new[]{prefix+".png",prefix+".jpg",prefix+".jpeg"}),"filename map");
}
var custom=new CardPool(cards.Replace("Textures/cards/dstcg_001.png","promo/gold.jpg"),slots);
Check(CardImages.Paths(custom.Cards[0]).First()=="Textures/cards/promo/gold.jpg","mapped first");
var invalid=new CardPool(cards.Replace("Textures/cards/dstcg_001.png","../bad.png"),slots);
Check(CardImages.Paths(invalid.Cards[0]).First()=="Textures/cards/dstcg_001.png","fallback");
var pngFile=File.ReadAllBytes(Path.Combine(package,"Textures","Items","album.png"));
Check(CardImages.HasImageHeader(pngFile) && CardImages.HasImageHeader([255,216,255,224,0,9,0,1]) &&
    !CardImages.HasImageHeader(null) && !CardImages.HasImageHeader(new byte[16]),"image headers");
var packCrop=CardImages.Frame(Array.Empty<byte>(),296,348,true);
var binderCrop=CardImages.Frame(Array.Empty<byte>(),480,360,false);
Check(Math.Abs(packCrop.x+packCrop.w/2-.5f)<.001f && binderCrop.w==1 && binderCrop.h==1,"replacements center without sheet offsets");
var portrait=CardImages.Fit(100,200,120,160);
var wide=CardImages.Fit(200,100,120,160);
Check(Math.Abs(portrait.width-80)<.001 && Math.Abs(portrait.height-160)<.001 &&
    Math.Abs(wide.width-120)<.001 && Math.Abs(wide.height-60)<.001,"fit");
Console.WriteLine("PASS: mentor gift > merchant > 100 Credit pack > album, gift retry/replay, test/release odds, 531 image paths, overrides and fallback");
static void RunAlbumRenderTests(string package)
{
    string Read(string name) => File.ReadAllText(Path.Combine(package, "Data", name + ".csv"));
    var pool = new CardPool(Read("cards"), Read("slots"));
    var market = new Market(Read("market"));
    var league = new League();
    var filter = new Album.Filter();
    var faces = new Dictionary<string, AlbumFaceState>(StringComparer.Ordinal);
    AlbumFaceState FaceOf(Album.Row row)
    {
        if (row == null || row.Unresolved) return AlbumFaceState.Failed;
        return faces.TryGetValue(row.Card.Id, out var state) ? state : AlbumFaceState.Missing;
    }
    AlbumDisplayStats Snap(string name, Album album, Album.Filter f, int page = 0)
    {
        var view = album.View(pool, market, league, f);
        var stats = AlbumDisplay.Measure(album, view, page, FaceOf);
        Console.WriteLine($"{name} {stats}");
        return stats;
    }
    void Expect(AlbumDisplayStats stats, int stored, int view, int slot, int pending, int loaded, int failed, string name)
    {
        Check(stats.Stored==stored && stats.View==view && stats.Slot==slot &&
              stats.Pending==pending && stats.Loaded==loaded && stats.Failed==failed, name+" "+stats);
    }

    // 1. Cold cache first open: slots exist before any face is loaded.
    var cold = new Album();
    cold.AddStored("dstcg_001", 2);
    cold.AddStored("dstcg_002", 1);
    var coldStats = Snap("1-cold-open", cold, filter);
    Expect(coldStats, 2, 2, 2, 2, 0, 0, "cold cache still creates slots");
    Check(AlbumDisplay.ShouldCreateSlot(cold.View(pool, market, league, filter)[0]), "cold slot created");
    Check(cold.View(pool, market, league, filter).Length==cold.Stored.Count, "footer kinds match unfiltered view");

    // 2. Hot cache open / close / reopen keeps loaded faces and slot counts.
    faces["dstcg_001"] = AlbumFaceState.Loaded;
    faces["dstcg_002"] = AlbumFaceState.Loaded;
    var hotOpen = Snap("2-hot-open", cold, filter);
    Expect(hotOpen, 2, 2, 2, 0, 2, 0, "hot cache loaded");
    var pump = new AlbumFacePump();
    pump.BeginPage(1, Array.Empty<(int,string,AlbumFaceState,bool)>());
    pump.Close();
    var hotReopen = Snap("2-hot-reopen", cold, filter);
    Expect(hotReopen, 2, 2, 2, 0, 2, 0, "hot reopen");

    // 3-5. Opening a pack, lucky single, lucky batch must not block face loads.
    faces.Clear();
    foreach (var opening in new[] { "3-pack", "4-lucky-single", "5-lucky-batch" })
    {
        pump = new AlbumFacePump { OpeningActive = true };
        pump.BeginPage(3, new[] {
            (0, "dstcg_001", AlbumFaceState.Missing, false),
            (1, "dstcg_002", AlbumFaceState.Missing, false)
        });
        Check(!AlbumDisplay.FaceLoadBlockedByOpening(true), opening+" gate");
        int loadedNow = 0;
        while (pump.Tick(key => { faces[key] = AlbumFaceState.Loaded; loadedNow++; return AlbumFaceState.Loaded; }, out _, out _)) {}
        Check(loadedNow==2 && pump.PendingCount==0, opening+" pumped during opening");
        var openingStats = Snap(opening, cold, filter);
        Expect(openingStats, 2, 2, 2, 0, 2, 0, opening+" album faces");
        faces.Clear();
    }

    // 6. Switching A/B during opening drops stale face jobs.
    var bookA = new Album(); bookA.AddStored("dstcg_001", 1);
    var bookB = new Album(); bookB.AddStored("dstcg_003", 4);
    pump = new AlbumFacePump { OpeningActive = true };
    pump.BeginPage(10, new[] { (0, "dstcg_001", AlbumFaceState.Missing, false) });
    pump.BeginPage(11, new[] { (0, "dstcg_003", AlbumFaceState.Missing, false) });
    Check(pump.Tick(key => { faces[key] = AlbumFaceState.Loaded; return AlbumFaceState.Loaded; }, out _, out string loadedKey) &&
          loadedKey=="dstcg_003", "switch B drops A job");
    var statsA = Snap("6-book-A", bookA, filter);
    var statsB = Snap("6-book-B", bookB, filter);
    Expect(statsA, 1, 1, 1, 1, 0, 0, "book A still pending");
    Expect(statsB, 1, 1, 1, 0, 1, 0, "book B loaded");

    // 7. Unknown Card ID stays in storage and appears as a diagnostic placeholder.
    var unknown = new Album();
    unknown.AddStored("dstcg_001", 1);
    unknown.AddStored("missing_dlc.sv7_123", 9);
    string savedUnknown = unknown.SaveStored();
    var unknownRows = unknown.View(pool, market, league, filter);
    Check(unknown.StoredCount("missing_dlc.sv7_123")==9 && unknown.SaveStored()==savedUnknown, "unknown record unchanged");
    var placeholder = unknownRows.Single(r => r.StorageKey=="missing_dlc.sv7_123");
    Check(placeholder.Unresolved && placeholder.Count==9 && placeholder.Card.Id=="missing_dlc.sv7_123" &&
          placeholder.FailureReason.Contains("missing_dlc.sv7_123") && placeholder.Price==0, "unknown placeholder");
    Check(unknownRows.Length==unknown.Stored.Count, "unknown counted in collected kinds");
    faces["dstcg_001"] = AlbumFaceState.Loaded;
    var unknownStats = Snap("7-unknown", unknown, filter);
    Expect(unknownStats, 2, 2, 2, 0, 1, 1, "unknown occupies a slot");
    Check(pool.Find("dstcg_001") != null && unknown.StoredCount("dstcg_001")==1, "known key still resolves");
    Check(pool.Find("missing_dlc.sv7_123")==null, "unknown stays outside catalog");

    var recover = new Album();
    recover.AddStored("dstcg_002", 3);
    var missingPoolRows = recover.View(null, market, league, filter);
    Check(missingPoolRows.Length==1 && missingPoolRows[0].Unresolved && recover.StoredCount("dstcg_002")==3, "null pool keeps record");
    var restoredRows = recover.View(pool, market, league, filter);
    Check(restoredRows.Length==1 && !restoredRows[0].Unresolved && restoredRows[0].Card.Id=="dstcg_002", "pool recovery reparses");

    // 8. Search miss then clear restores the list.
    var search = new Album.Filter { Search = "___no_such_card___" };
    var missStats = Snap("8-search-miss", cold, search);
    Expect(missStats, 2, 0, 0, 0, 0, 0, "search miss empty view");
    search.Search = "";
    faces["dstcg_001"] = AlbumFaceState.Loaded;
    faces["dstcg_002"] = AlbumFaceState.Loaded;
    var restoreStats = Snap("8-search-clear", cold, search);
    Expect(restoreStats, 2, 2, 2, 0, 2, 0, "search clear restores");
    search.Search = "missing_dlc";
    var unknownSearch = unknown.View(pool, market, league, search);
    Check(unknownSearch.Length==1 && unknownSearch[0].StorageKey=="missing_dlc.sv7_123", "search finds unknown id");

    // 9. Save / restore / reopen keeps counts and unknown identity.
    var persist = new Album();
    persist.AddStored("dstcg_001", 2);
    persist.AddStored("missing_dlc.sv7_123", 9);
    string blob = persist.SaveStored();
    var reloaded = new Album();
    reloaded.RestoreStored(blob);
    Check(reloaded.SaveStored()==blob && reloaded.StoredCount("missing_dlc.sv7_123")==9, "reload storage");
    faces["dstcg_001"] = AlbumFaceState.Loaded;
    var reloadStats = Snap("9-reload", reloaded, filter);
    Expect(reloadStats, 2, 2, 2, 0, 1, 1, "reload view");

    // 10. Failed face stays slotted, then retry can load.
    faces["dstcg_001"] = AlbumFaceState.Failed;
    faces["dstcg_002"] = AlbumFaceState.Loaded;
    var failStats = Snap("10-face-fail", cold, filter);
    Expect(failStats, 2, 2, 2, 0, 1, 1, "failed face still slotted");
    faces["dstcg_001"] = AlbumFaceState.Missing;
    var retryPending = Snap("10-retry-pending", cold, filter);
    Expect(retryPending, 2, 2, 2, 1, 1, 0, "retry returns to pending");
    faces["dstcg_001"] = AlbumFaceState.Loaded;
    var retryLoaded = Snap("10-retry-loaded", cold, filter);
    Expect(retryLoaded, 2, 2, 2, 0, 2, 0, "retry loaded");

    // 11. Fast page, sort and book switches keep stored independent of faces.
    var many = new Album();
    for (int i = 1; i <= 20; i++) many.AddStored($"dstcg_{i:000}", 1);
    faces.Clear();
    var page0 = Snap("11-page0", many, filter, 0);
    Expect(page0, 20, 20, 18, 18, 0, 0, "page 0 slots");
    var page1 = Snap("11-page1", many, filter, 1);
    Expect(page1, 20, 20, 2, 2, 0, 0, "page 1 slots");
    var sorted = new Album.Filter { Sort = 1, Descending = true };
    var sortStats = Snap("11-sort", many, sorted, 0);
    Expect(sortStats, 20, 20, 18, 18, 0, 0, "sort keeps slots");
    var switchA = Snap("11-switch-A", bookA, filter);
    var switchB = Snap("11-switch-B", bookB, filter);
    Check(switchA.Stored==1 && switchB.Stored==1 && many.Stored.Count==20, "switch books stored independent");

    Console.WriteLine("PASS: album render reliability 11 scenarios");
}

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}
static void Reject(string cards, string slots)
{
    try { new CardPool(cards, slots); }
    catch (FormatException) { return; }
    throw new Exception("Invalid input accepted");
}
sealed class FixedRoll(int roll) : Random
{
    public override int Next(int maxValue) => maxValue is 10000 or 1000000 ? roll : 0;
}


sealed class Boundary(int ticket) : Random
{
    public override int Next(int maxValue) => ticket;
}


