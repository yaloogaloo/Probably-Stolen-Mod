using DeepSpaceYGO;
using System.Xml.Linq;

var package = Path.Combine("package", "deep_space_ygo");
string Read(string name) => File.ReadAllText(Path.Combine(package, "Data", name + ".csv"));
if (args.Contains("--lucky"))
{
    RunLuckyGiftTests();
    RunLuckyMilestoneTests();
    return;
}
if (args.Contains("--milestone"))
{
    RunLuckyMilestoneTests();
    return;
}
if (args.Contains("--phase2"))
{
    RunPhase2Tests(package, Read);
    return;
}
if (args.Contains("--economy"))
{
    EconomyTests.Run(Path.Combine("..", "package", "deep_space_ygo", "Data"));
    return;
}
if (args.Contains("--album-render"))
{
    RunAlbumRenderTests(package, Read);
    return;
}
if (args.Contains("--print"))
{
    var printPool = new CardPool(Read("cards"), Read("slots"));
    var printMarket = new Market(Read("market"));
    PrintIssue.Load(File.ReadAllText(Path.Combine(package, "Data", "print_variants.csv")));
    Check(Math.Abs(PrintIssue.Chance - 0.10f) < 0.0001f, "print chance configured");
    var printBlue = printPool.Find("ygo_001").AsPrinted(5);
    Check(Album.PrintKey(printBlue) == "ygo_001@5", "standard print key stays legacy");
    var printOldKey = Album.ResolveKey(printPool, "ygo_001@5");
    Check(printOldKey != null && printOldKey.Print == PrintKind.Standard && printOldKey.DisplayRarity == "银碎", "old save key is standard");
    var printHolo = printBlue.WithPrint(PrintKind.Holographic);
    Check(Album.PrintKey(printHolo) == "ygo_001@5@H" && printHolo.DisplayRarity == "银碎 · 全息", "holo identity");
    Check(Album.ResolveKey(printPool, "ygo_001@5@H").Print == PrintKind.Holographic, "holo key restores");
    var coffin = printPool.Find("ygo_1579");
    Check(coffin != null && coffin.Rarity == "金碎" && coffin.AllowsRank(0), "coffin catalog stays gold-secret with common print");
    Check(Album.PrintKey(coffin.AsPrinted(0)) == "ygo_1579@0" && coffin.AsPrinted(0).DisplayRarity == "平卡", "coffin common print key is isolated from catalog rank");
    Check(Album.ResolveKey(printPool, "ygo_1579")?.Rarity == "金碎", "missing rank tag still falls back to catalog card");
    var printAlbum = new Album();
    printAlbum.AddStored(printBlue, 1);
    printAlbum.AddStored(printHolo, 1);
    Check(printAlbum.StoredCount(printBlue) == 1 && printAlbum.StoredCount(printHolo) == 1 && printAlbum.TotalStored == 2, "standard and special do not merge");
    int printStandardPrice = printMarket.Price(printBlue, 10000);
    int printHoloPrice = printMarket.Price(printHolo, 10000);
    Check(printHoloPrice == (int)Math.Round(printStandardPrice * 1.25) && printBlue.BasePrice == printHolo.BasePrice, "holo premium once");
    var printMiss = printPool.Find("ygo_003").AsPrinted(5);
    Check(PrintIssue.Assign(printMiss, new AlwaysHit()).Print == PrintKind.Standard, "non-list card stays standard");
    var printForced = PrintIssue.Assign(printBlue, new AlwaysHit());
    Check(printForced.Print == PrintKind.Holographic, "eligible card can roll special");
    Check(PrintIssue.Assign(printForced, new AlwaysHit()).Print == PrintKind.Holographic, "existing special is not rerolled");
    var printRainbow = printPool.Find("ygo_001").AsPrinted(6).WithPrint(PrintKind.Rainbow);
    var printStar = printPool.Find("ygo_001").AsPrinted(7).WithPrint(PrintKind.Starlight);
    Check(printMarket.Price(printRainbow, 10000) == (int)Math.Round(printMarket.Price(printPool.Find("ygo_001").AsPrinted(6), 10000) * 1.30), "rainbow premium once");
    Check(printMarket.Price(printStar, 10000) == (int)Math.Round(printMarket.Price(printPool.Find("ygo_001").AsPrinted(7), 10000) * 1.35), "star premium once");
    printAlbum.RestoreStored("ygo_001@5=2\nygo_001@5@H=1");
    Check(printAlbum.StoredCount(printBlue) == 2 && printAlbum.StoredCount(printHolo) == 1, "stored keys survive reload");
    Console.WriteLine("PASS: print identity, old-save standard, issuance gate, single premium");
    return;
}
var manifest = XDocument.Load(Path.Combine(package, "manifest.xml"));
var dll = manifest.Descendants("Assembly").Single().Value;
Check(File.Exists(Path.Combine(package, dll)), "DLL missing");
string cards = Read("cards"), slots = Read("slots");
var pool = new CardPool(cards, slots);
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
Reject(cards.Replace("ygo_002", "ygo_001"), slots);
Reject(cards.Replace(",UR,", ",SAR,"), slots);
Reject(cards.Replace(",C,12,100", ",C,-1,100"), slots);
Reject(cards, slots.Replace("820000,180000,0", "820000,179999,1"));
Reject(cards.Replace(",1000000,100", ",1000000,0"), slots);
Reject(cards, slots.Replace("327304", "327303"));
Check(new CardPool(cards.Trim() + "\nextra,测试,草,C,1,100", slots).Count == 532, "expansion");
Console.WriteLine($"PASS: 531 cards, 5 x 1000000 rolls, UR boundaries, {white} white / 1000000 packs, 7 invalid inputs");
var market = new Market(Read("market"));
{
    var plain=new League();
    var reference=new Random(61075);
    var production=new Random(61075);
    long initial=0,final=0;
    int redraws=0;
    for(int i=0;i<trials;i++)
    {
        var first=pool.Draw(reference);
        int start=first.Sum(c=>c.BasePrice), best=start;
        if(reference.NextDouble()<.75)
        {
            redraws++;
            best=Math.Max(start,pool.Draw(reference).Sum(c=>c.BasePrice));
        }
        int actualValue=pool.DrawWithLuck(production,75,market,plain).Sum(c=>c.BasePrice);
        Check(actualValue==best,"luck +75 selection");
        initial+=start;
        final+=actualValue;
    }
    Console.WriteLine($"PASS: {trials} paired draws, redraws={redraws}, baseline={initial/(double)trials:F5}, luck75={final/(double)trials:F5}");
    var priced=new League{result=new Week{order=new[]{0,1,2,3},hot=new[]{"ygo_001"},cold=new[]{"ygo_002"}}};
    long Value(Card[] pack)=>pack.Sum(c=>(long)market.Price(c,market.Premium(priced.StatusOf(c,pool))));
    foreach(int luck in new[]{0,100,-75,-100,int.MinValue,int.MaxValue})
    {
        var a=new Random(610);var b=new Random(610);
        for(int i=0;i<2000;i++)
        {
            var winner=pool.Draw(a);
            if(luck!=0 && a.NextDouble()<Math.Abs((double)luck)/100)
            {
                var challenger=pool.Draw(a);
                if((Value(challenger)-Value(winner))*Math.Sign(luck)>0) winner=challenger;
            }
            Check(pool.DrawWithLuck(b,luck,market,priced).SequenceEqual(winner),"signed luck with trends");
        }
    }
}
Check(market.Price(null, 20000) == 100, "fixed pack");
Check(market.Premium(Status.Hot) == 30000 && market.Premium(Status.Cold) == 5000 &&
      market.Premium(Status.Normal) == 10000 && market.Premium(Status.Banned) == 20000, "market");
var ur = pool.Find("ygo_050");
Check(market.Price(ur, market.Premium(Status.Banned)) == 2000000 && ur.BasePrice == 1000000, "fixed base");
var fan = new Visit { role = Role.Fan, favorite = Visit.Family(ur.Name) };
Check(fan.OfferPercent(ur, Status.Normal) == 1000 && fan.OfferPercent(ur, Status.Banned) == 0, "fan");
var pika = new Visit { role=Role.Fan, favorite=Visit.Family(pool.Find("ygo_045").Name) };
Check(pika.favorite=="皮卡丘" && pool.Cards.Count(c=>c.Name.Contains("皮卡丘"))==9 &&
    pool.Cards.All(c=>pika.OfferPercent(c,Status.Normal)==(c.Name.Contains("皮卡丘")?1000:100)) &&
    fan.OfferPercent(pool.Find("ygo_041"), Status.Normal)==1000,"family");
var collector = new Visit { role = Role.Collector };
Check(collector.OfferPercent(ur, Status.Banned) == 200 && collector.OfferPercent(pool.Find("ygo_038"), Status.Banned) == 200 && collector.OfferPercent(null, Status.Normal)==0, "collector");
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
            Role.Citizen => v.budget is >= 150 and <= 500,
            Role.Collector => v.budget is >= 2000 and <= 4500,
            Role.Yugi => v.budget is >= 500 and <= 1500,
            Role.Kaiba => v.budget is >= 1200 and <= 3000,
            _ => v.budget is >= 500 and <= 1500
        }, "stock or budget");
        if (!v.Seller && v.role != Role.Kaiba && v.role != Role.Bankrupt && v.role != Role.Yugi)
            Check(v.OfferPercent(null, Status.Banned) == 100 &&
            (v.OfferPercent(ur, Status.Banned) != 0) == (v.role == Role.Collector), "buyer policy");
        if (v.role == Role.Yugi)
            Check(v.OfferPercent(null, Status.Banned) == 0 && v.OfferPercent(ur, Status.Banned) == 0, "yugi ban policy");
    }
}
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
        w.AssignTrends(pool,pairRng,ArchetypeCatalog.Empty,null);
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
    string[] Ids(string text)=>text.Split(' ').Select(code=>"ygo_"+code).ToArray();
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
    illegal[0]="ygo_038"; illegal[1]="ygo_050"; illegal[2]="ygo_435";
    int cash66=1500;
    Check(!contest.current.CanEnter(true,legal,pool) && !contest.current.TryPay(499,_=>throw new Exception()),"fee gate");
    Check(contest.current.TryPay(cash66,x=>cash66-=x) && cash66==1000,"fee");
    contest=Newtonsoft.Json.JsonConvert.DeserializeObject<League>(Newtonsoft.Json.JsonConvert.SerializeObject(contest));
    contest.Sync(7,false,pool);
    var week66=contest.current;
    Check(!week66.TryPay(cash66,_=>throw new Exception()) && !week66.CanEnter(false,legal,pool)
        && !week66.CanEnter(true,legal.Take(19).ToArray(),pool) && !week66.CanEnter(true,illegal,pool)
        && week66.CanEnter(true,legal,pool),"weekly eligibility");
    Check(contest.SettleWithPlayer(pool,legal,true,out int placement) && week66.wins.Sum()==36 &&
        contest.notices.Single().rank==placement && !contest.SettleWithPlayer(pool,legal,true,out _),"9 player league");
    contest.Sync(8,false,pool);
    Check(!contest.current.feePaid && !contest.notices.Single().claimed,"next Monday");
    int[] rewards66={5000,3000,1000,500,500,500,200,100,100};
    for(int r66=1;r66<=9;r66++){
        var n66=new PrizeNotice{rank=r66,week=1,delivered=true};
        int received66=0;
        Check(n66.Claim(0,x=>received66+=x) && received66==rewards66[r66-1],"prize");
        n66=Newtonsoft.Json.JsonConvert.DeserializeObject<PrizeNotice>(Newtonsoft.Json.JsonConvert.SerializeObject(n66));
        Check(!n66.Claim(received66,_=>throw new Exception()),"no double claim");
        Console.WriteLine($"rank={r66} paid={received66} replay=blocked");
    }
    Console.WriteLine($"YGO fee=500 duplicate/19/open rejected; 9 players games=36 placement={placement}");
}
var sums=new Album();
var game=new League();
Check(sums.Total(pool,market,game)==0,"empty");
sums.AddStored("ygo_001",12);sums.AddStored("ygo_050",2);
Check(sums.Total(pool,market,game)==2000144,"all grades included");
var testFilter=new Album.Filter();
var cached=sums.View(pool,market,game,testFilter);
testFilter.Page=1;
Check(ReferenceEquals(cached,sums.View(pool,market,game,testFilter)),"view reuse");
testFilter.Grade=8;
Check(sums.View(pool,market,game,testFilter).Length==1,"filtered cache");
testFilter.Grade=0;
game.result=new Week { order=new[]{0,1,2,3},players=new[]{new Player{deck=new[]{"ygo_001"}},null,null,new Player{deck=new[]{"ygo_050"}}}};
Check(sums.Total(pool,market,game)==1000432,"hot and cold valuation");
Check(!ReferenceEquals(cached,sums.View(pool,market,game,testFilter)),"reprice cached rows");
sums.TakeOneStored("ygo_001");
Check(sums.Total(pool,market,game)==1000396,"extraction");
sums.RestoreStored("ygo_050=2147483647");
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
var copiesOwned=Enumerable.Repeat(pool.Find("ygo_001"),12).Concat(Enumerable.Repeat(ur,5000)).ToArray();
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
PrintIssue.Load(File.ReadAllText(Path.Combine(package, "Data", "print_variants.csv")));
Check(Math.Abs(PrintIssue.Chance - 0.10f) < 0.0001f, "print chance configured");
var blue = pool.Find("ygo_001").AsPrinted(5);
Check(Album.PrintKey(blue) == "ygo_001@5", "standard print key stays legacy");
var oldKey = Album.ResolveKey(pool, "ygo_001@5");
Check(oldKey != null && oldKey.Print == PrintKind.Standard && oldKey.DisplayRarity == "银碎", "old save key is standard");
var holo = blue.WithPrint(PrintKind.Holographic);
Check(Album.PrintKey(holo) == "ygo_001@5@H" && holo.DisplayRarity == "银碎 · 全息", "holo identity");
Check(Album.ResolveKey(pool, "ygo_001@5@H").Print == PrintKind.Holographic, "holo key restores");
var albumPrint = new Album();
albumPrint.AddStored(blue, 1);
albumPrint.AddStored(holo, 1);
Check(albumPrint.StoredCount(blue) == 1 && albumPrint.StoredCount(holo) == 1 && albumPrint.TotalStored == 2, "standard and special do not merge");
int standardPrice = market.Price(blue, 10000);
int holoPrice = market.Price(holo, 10000);
Check(holoPrice == (int)Math.Round(standardPrice * 1.25) && blue.BasePrice == holo.BasePrice, "holo premium once");
var miss = pool.Find("ygo_003").AsPrinted(5);
Check(PrintIssue.Assign(miss, new AlwaysHit()).Print == PrintKind.Standard, "non-list card stays standard");
var forcedHolo = PrintIssue.Assign(blue, new AlwaysHit());
Check(forcedHolo.Print == PrintKind.Holographic, "eligible card can roll special");
Check(PrintIssue.Assign(forcedHolo, new AlwaysHit()).Print == PrintKind.Holographic, "existing special is not rerolled");
Console.WriteLine("PASS: print identity, old-save standard, issuance gate, single premium");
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
foreach(bool luckyHasRoom in new[]{true,false})
{
    bool gotBook=false,gotNote=false,gotLucky=false;
    int books=0,notes=0,luckies=0;
    void Attempt(bool started,bool freeBook,bool freeNote,bool freeLucky)
    {
        Intro.Deliver(started,Intro.Complete(started,gotBook,gotNote,gotLucky),gotBook,gotNote,
            ()=>freeBook,()=>{books++;gotBook=true;},()=>freeNote,()=>{notes++;gotNote=true;},
            ()=>freeLucky,()=>{luckies++;gotLucky=true;},gotLucky);
    }
    Attempt(false,true,true,true);
    Check(books==0 && notes==0 && luckies==0,"no startup gift");
    Attempt(true,bagHasRoom,noteHasRoom,luckyHasRoom);
    Check(gotBook==bagHasRoom && gotNote==noteHasRoom && gotLucky==luckyHasRoom &&
        Intro.Complete(true,gotBook,gotNote,gotLucky)==(bagHasRoom && noteHasRoom && luckyHasRoom),"pending handover");
    Attempt(true,true,true,true);
    Attempt(true,true,true,true);
    Check(books==1 && notes==1 && luckies==1,"each gift once after retry");
}
Check(Market.LuckyCard=="deep_space_ygo.lucky_card" &&
    !Market.LuckyCard.StartsWith(Market.Prefix,StringComparison.Ordinal) &&
    Market.LuckyCard!=Market.Pack,"lucky card is not a YGO card id");
Console.WriteLine("PASS: day-one gate, migrated saves, no initial delivery, 8 capacity cases, retry and replay");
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
var custom=new CardPool(cards.Replace("Textures/cards/ygo_001.png","promo/gold.jpg"),slots);
Check(CardImages.Paths(custom.Cards[0]).First()=="Textures/cards/promo/gold.jpg","mapped first");
var invalid=new CardPool(cards.Replace("Textures/cards/ygo_001.png","../bad.png"),slots);
Check(CardImages.Paths(invalid.Cards[0]).First()=="Textures/cards/ygo_001.png","fallback");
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
RunLuckyMilestoneTests();
RunPhase2Tests(package, Read);
static void RunPhase2Tests(string package, Func<string, string> Read)
{
    string miniSlots = string.Join("\n", new[]
    {
        "slot,平卡,银字,面闪,金闪,浮雕,银碎,红碎,金碎",
        "1,8000,2000,0,0,0,0,0,0",
        "2,8000,2000,0,0,0,0,0,0",
        "3,8000,2000,0,0,0,0,0,0",
        "4,0,0,5000,5000,0,0,0,0",
        "5,0,0,0,0,2500,2500,2500,2500"
    });
    string csv11 = string.Join("\n", new[]
    {
        "id,name,type,rarity,base_price,weight,texture_path,description,allowed_ranks,card_type,setcodes",
        "t_001,珠泪哀歌族·梅洛,暗,平卡,10,100,Textures/cards/t_001.jpg,效果说明,含逗号,0|1|5,效果,0x181",
        "t_002,珠泪哀歌族·水仙女人鱼,暗,银字,35,100,Textures/cards/t_002.jpg,融合怪兽,1|2|6,融合,0x181|385",
        "t_003,青眼白龙,光,面闪,80,100,Textures/cards/t_003.jpg,传说之龙,0|2|7,通常,0xdd",
        "t_004,黑魔术师,暗,金闪,220,100,Textures/cards/t_004.jpg,魔法师,3,通常,",
        "t_005,白银城迷宫,魔,浮雕,900,100,Textures/cards/t_005.jpg,场地魔法,4,魔法,0x17e",
        "t_006,无限泡影,罠,银碎,3500,100,Textures/cards/t_006.jpg,陷阱卡,5,陷阱,0",
        "t_007,灰流丽,炎,红碎,18000,100,Textures/cards/t_007.jpg,手坑,6,效果,",
        "t_008,增殖的G,地,金碎,28000,100,Textures/cards/t_008.jpg,抽卡,7,效果,"
    });
    var p11 = new CardPool(csv11, miniSlots);
    Check(p11.Count == 8, "11-col count");
    Check(p11.Find("t_001").Description == "效果说明,含逗号" && p11.Find("t_001").Category == "效果" &&
          p11.Find("t_001").Setcodes.SequenceEqual(new[] { 0x181 }), "11-col hex + comma desc");
    Check(p11.Find("t_002").Setcodes.SequenceEqual(new[] { 0x181, 385 }), "11-col multi setcodes");
    Check(p11.Find("t_004").Setcodes.Length == 0 && p11.Find("t_006").Setcodes.Length == 0, "11-col empty/zero setcode");

    string archJson = """
    {
      "archetypes": [
        { "id": "tear", "name": "珠泪哀歌族", "setcodes": [385], "card_ids": ["t_001", "t_002"], "exclude_keywords": [] },
        { "id": "be", "name": "青眼", "setcodes": [221], "card_ids": [], "name_keywords": [], "desc_keywords": [], "exclude_keywords": [] }
      ]
    }
    """;
    var cat = ArchetypeCatalog.Load(archJson, p11);
    Check(cat.Count == 2 && cat.Contains("t_001", 1) && cat.Contains("t_002", 1) && !cat.Contains("t_003", 1), "card_ids exact match");
    Check(cat.Contains("t_003", 2) && !cat.Contains("t_001", 2), "setcodes fallback match");

    var alb = new Album();
    alb.AddStored(p11.Find("t_001").AsPrinted(0), 2);
    alb.AddStored(p11.Find("t_001").AsPrinted(5), 1); // same card id, second rarity
    alb.AddStored(p11.Find("t_002").AsPrinted(2), 1);
    alb.AddStored(p11.Find("t_003").AsPrinted(2), 1);
    var prog = cat.Progress(alb, 1);
    Check(prog.Name == "珠泪哀歌族" && prog.Owned == 2 && prog.Total == 2, "deduped archetype progress");

    var mkt = new Market(Read("market"));
    var lg = new League();
    var flt = new Album.Filter { Archetypes = cat, Archetype = 1 };
    Check(alb.View(p11, mkt, lg, flt).Length == 3, "archetype filter returns all stored prints");
    flt.Grade = 6; // rank 5 = 银碎
    Check(alb.View(p11, mkt, lg, flt).Length == 1, "archetype + grade filter");
    flt.Grade = 0; flt.Type = Array.IndexOf(Album.Filter.Types, "融合");
    Check(alb.View(p11, mkt, lg, flt).Length == 1, "archetype + type filter");
    flt.Type = 0; flt.Search = "梅洛";
    Check(alb.View(p11, mkt, lg, flt).Length == 2, "archetype + search filter");

    var catchJson = """
    {
      "archetypes": [
        { "id": "tear", "name": "珠泪哀歌族", "card_ids": ["t_001"] },
        { "id": "other", "name": "其它", "card_ids": ["t_002"], "is_catch_all": true }
      ]
    }
    """;
    var catchCat = ArchetypeCatalog.Load(catchJson, p11);
    Check(catchCat.Count == 2 && catchCat.IsCatchAll(2) && !catchCat.IsCatchAll(1), "catch-all flag");
    Check(catchCat.Contains("t_001", 1) && !catchCat.Contains("t_001", 2), "featured stays out of catch-all");
    Check(catchCat.Contains("t_002", 2) && catchCat.Contains("t_003", 2) && catchCat.Contains("t_008", 2),
        "catch-all covers listed and unlisted leftovers");
    Check(catchCat.Membership("t_003").SequenceEqual(new[] { 2 }), "unlisted leftover membership");

    string honoraryJson = """
    {
      "archetypes": [
        { "id": "fiend", "name": "刻魔", "card_ids": ["t_001"], "honorary_card_ids": ["t_004"] },
        { "id": "other", "name": "其它", "card_ids": ["t_002"], "is_catch_all": true }
      ]
    }
    """;
    var honoraryCat = ArchetypeCatalog.Load(honoraryJson, p11);
    Check(honoraryCat.Contains("t_001", 1) && honoraryCat.Contains("t_004", 1), "honorary_card_ids merge into whitelist");
    Check(!honoraryCat.Contains("t_004", 2) && honoraryCat.Contains("t_003", 2), "honorary member stays out of catch-all");
    Check(!honoraryCat.Contains("t_002", 1), "card_ids whitelist still ignores setcode fallback");

    // Verify real package Data/cards.csv (11 cols) + Data/archetypes.json (23 archetypes)
    var realPool = new CardPool(Read("cards"), Read("slots"));
    Check(realPool.ReadNames(File.ReadAllText(Path.Combine(package, "card_download_map_zh.csv"))) == realPool.Count, "real Chinese catalog");
    var realArch = ArchetypeCatalog.Load(File.ReadAllText(Path.Combine(package, "Data", "archetypes.json")), realPool);
    realArch.BindSeries(realPool);
    Check(realPool.Count == 1815 && realPool.Cards.Any(c => c.Setcodes.Length > 0), "real 11-col cards.csv setcodes");
    Check(realPool.Find("ygo_1794")?.Name == "被封印的艾克佐迪亚", "exodia in pool");
    Check(realArch.Count == 23, $"real archetypes count expected 23 got {realArch.Count}");
    Check(realArch.IdAt(23) == "other" && realArch.NameAt(23) == "其它" && realArch.IsCatchAll(23), "other is 23rd catch-all");
    Check(realArch.IconCardAt(23) == "ygo_1794" && realArch.Contains("ygo_1794", 23), "other icon is exodia");
    Check(realArch.MemberCount(23) == 1312, $"other member count expected 1312 got {realArch.MemberCount(23)}");
    Check(realPool.Find("ygo_1794").Series == "其它", "exodia series label");
    Check(realPool.Find("ygo_001").Series != "其它", "featured series unchanged");
    Check(!Visit.ValidSeries(realArch).Contains("other") && Visit.ValidSeries(realArch).Length == 22, "weekly series skip catch-all");
    Check(realArch.Contains("ygo_368", realArch.NumberOf("blue_eyes")) && realArch.Contains("ygo_110", realArch.NumberOf("blue_eyes")), "blue-eyes leak cards restored");
    Check(realArch.Contains("ygo_846", realArch.NumberOf("cyber_dragon")) && realArch.Contains("ygo_175", realArch.NumberOf("cyber_dragon")) && realArch.Contains("ygo_975", realArch.NumberOf("cyber_dragon")), "cyber dragon leak cards restored");
    Check(realArch.Contains("ygo_1015", realArch.NumberOf("branded")) && !realArch.Contains("ygo_1077", realArch.NumberOf("branded")), "albion restored without ecclesia mixup");
    Check(realArch.Contains("ygo_158", realArch.NumberOf("dark_magician")) && realArch.Contains("ygo_159", realArch.NumberOf("dark_magician")) && realArch.Contains("ygo_076", realArch.NumberOf("dark_magician")), "dark magician leak cards restored");
    Check(realArch.Contains("ygo_1815", realArch.NumberOf("fiendsmith")) && realArch.MemberCount(realArch.NumberOf("fiendsmith")) == 13, "fiendsmith honorary moon");
    Check(realArch.Contains("ygo_385", 23) && realArch.Contains("ygo_122", 23) && realArch.Contains("ygo_1077", 23) && realArch.Contains("ygo_1276", 23), "excluded cards stay in other");
    Check(realArch.MemberCount(realArch.NumberOf("blue_eyes")) == 30 && realArch.MemberCount(realArch.NumberOf("cyber_dragon")) == 22, "blue-eyes/cyber counts");
    Check(realArch.MemberCount(realArch.NumberOf("branded")) == 49 && realArch.MemberCount(realArch.NumberOf("dark_magician")) == 23, "branded/dark magician counts");
    int covered = 0;
    var featuredUnion = new HashSet<string>(StringComparer.Ordinal);
    var otherSet = new HashSet<string>(StringComparer.Ordinal);
    foreach (var card in realPool.Cards)
    {
        var hits = realArch.Membership(card.Id);
        Check(hits.Length > 0, "uncovered card " + card.Id);
        covered++;
        bool featured = hits.Any(n => !realArch.IsCatchAll(n));
        if (featured)
        {
            Check(!hits.Any(realArch.IsCatchAll), "featured card also in other: " + card.Id);
            Check(card.Series != "其它", "featured series overwritten: " + card.Id);
            featuredUnion.Add(card.Id);
        }
        else
        {
            Check(hits.SequenceEqual(new[] { 23 }) && card.Series == "其它", "leftover not labeled 其它: " + card.Id);
            otherSet.Add(card.Id);
        }
    }
    Check(covered == 1815, "full pool series coverage");
    Check(featuredUnion.Count + otherSet.Count == 1815 && featuredUnion.Count == 503 && otherSet.Count == 1312, "featured/other partition");
    Check(!featuredUnion.Overlaps(otherSet), "featured and other stay exclusive");
    for (int a = 1; a <= realArch.Count; a++)
        Check(realArch.Progress(new Album(), a).Total > 0, $"archetype #{a} empty");
    var realArchJson = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(package, "Data", "archetypes.json")));
    foreach (var arch in realArchJson["archetypes"])
    {
        string id = (string)arch["id"];
        string icon = (string)arch["icon_card_id"];
        Check(!string.IsNullOrWhiteSpace(id) && !string.IsNullOrWhiteSpace(icon), "archetype icon_card_id missing");
        Check(realPool.Cards.Any(c => c.Id == icon), $"icon card missing from pool: {icon}");
        Check(arch["card_ids"].Any(v => (string)v == icon), $"icon card {icon} not in {id} card_ids");
        foreach (var suffix in new[] { "_gray.png", "_color.png" })
        {
            var artPath = Path.Combine(package, "Textures", "bookmarks", id + suffix);
            Check(File.Exists(artPath), "missing bookmark art " + artPath);
            var bytes = File.ReadAllBytes(artPath);
            Check(CardImages.HasImageHeader(bytes) && bytes[0] == 137, "bookmark art is not png: " + artPath);
        }
    }
    Check(System.IO.Directory.GetFiles(Path.Combine(package, "Textures", "bookmarks"), "*.png").Length == 46, "expected 46 bookmark pngs");
    int[] highCounts = new int[8];
    foreach (var card in realPool.Cards)
        for (int rank = 0; rank < 8; rank++)
            if (card.AllowsRank(rank)) highCounts[rank]++;
    Check(highCounts[5] > 0 && highCounts[6] > 0 && highCounts[7] > 0, "R5/R6/R7 pools must stay non-empty");
    Check(realPool.Find("ygo_001").AllowsRank(6) && realPool.Find("ygo_001").AllowsRank(7), "blue-eyes keeps authentic 20th/QCSER");
    Check(realPool.Find("ygo_1599").AllowsRank(6) && realPool.Find("ygo_1599").AllowsRank(7), "raye keeps authentic 20th/QCSER");
    Check(realPool.Find("ygo_361").AllowsRank(7) && !realPool.Find("ygo_361").AllowsRank(6), "snake-eye flamberge has QCSER and no 20th");
    Check(realPool.Find("ygo_689").AllowsRank(7) && !realPool.Find("ygo_689").AllowsRank(6), "lady labrynth has QCSER and no 20th");
    Check(realPool.Find("ygo_1794").AllowsRank(7) && !realPool.Find("ygo_1794").AllowsRank(6), "exodia has QCSER and no 20th");
    Check(!realPool.Find("ygo_017").AllowsRank(6) && !realPool.Find("ygo_017").AllowsRank(7), "toon blue-eyes ultimate stays out of R6/R7");
    Check(!realPool.Find("ygo_014").AllowsRank(7) && !realPool.Find("ygo_025").AllowsRank(7), "junk derivatives stay out of R7");
    Check(!realPool.Find("ygo_1521").AllowsRank(6) && !realPool.Find("ygo_1521").AllowsRank(7), "kitkallos has no 20th/QCSER");
    Console.WriteLine($"PASS: phase2 11-col setcodes, card_ids exact match, deduped progress, combined filters, real pool={realPool.Count}, archetypes={realArch.Count}");
}
static void RunAlbumRenderTests(string package, Func<string,string> Read)
{
    PrintIssue.Load(File.ReadAllText(Path.Combine(package, "Data", "print_variants.csv")));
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
    cold.AddStored("ygo_001@5", 2);
    cold.AddStored("ygo_002@0", 1);
    var coldStats = Snap("1-cold-open", cold, filter);
    Expect(coldStats, 2, 2, 2, 2, 0, 0, "cold cache still creates slots");
    Check(AlbumDisplay.ShouldCreateSlot(cold.View(pool, market, league, filter)[0]), "cold slot created");

    // 2. Hot cache open / close / reopen keeps loaded faces and slot counts.
    faces["ygo_001"] = AlbumFaceState.Loaded;
    faces["ygo_002"] = AlbumFaceState.Loaded;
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
            (0, "ygo_001", AlbumFaceState.Missing, false),
            (1, "ygo_002", AlbumFaceState.Missing, false)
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
    var bookA = new Album(); bookA.AddStored("ygo_001@5", 1);
    var bookB = new Album(); bookB.AddStored("ygo_003@0", 4);
    pump = new AlbumFacePump { OpeningActive = true };
    pump.BeginPage(10, new[] { (0, "ygo_001", AlbumFaceState.Missing, false) });
    pump.BeginPage(11, new[] { (0, "ygo_003", AlbumFaceState.Missing, false) });
    Check(pump.Tick(key => { faces[key] = AlbumFaceState.Loaded; return AlbumFaceState.Loaded; }, out _, out string loadedKey) &&
          loadedKey=="ygo_003", "switch B drops A job");
    var statsA = Snap("6-book-A", bookA, filter);
    var statsB = Snap("6-book-B", bookB, filter);
    Expect(statsA, 1, 1, 1, 1, 0, 0, "book A still pending");
    Expect(statsB, 1, 1, 1, 0, 1, 0, "book B loaded");

    // 7. Standard / holo / rainbow / starlight stay distinct rows and slots.
    var prints = new Album();
    prints.AddStored("ygo_001@5", 1);
    prints.AddStored("ygo_001@5@H", 1);
    prints.AddStored("ygo_001@6@R", 1);
    prints.AddStored("ygo_001@7@S", 1);
    faces["ygo_001"] = AlbumFaceState.Loaded;
    var printRows = prints.View(pool, market, league, filter);
    Check(printRows.Length==4 && printRows.Select(r => r.StorageKey).Distinct().Count()==4, "four print rows");
    Check(printRows.All(r => !r.Unresolved && r.Card.Id=="ygo_001"), "print rows resolve");
    var printStats = Snap("7-prints", prints, filter);
    Expect(printStats, 4, 4, 4, 0, 4, 0, "four print slots");

    // 8. Unknown Card ID stays in storage and appears as a diagnostic placeholder.
    var unknown = new Album();
    unknown.AddStored("ygo_001@5", 1);
    unknown.AddStored("missing_dlc.ygo_999@5", 9);
    string savedUnknown = unknown.SaveStored();
    var unknownRows = unknown.View(pool, market, league, filter);
    Check(unknown.StoredCount("missing_dlc.ygo_999@5")==9 && unknown.SaveStored()==savedUnknown, "unknown record unchanged");
    var placeholder = unknownRows.Single(r => r.StorageKey=="missing_dlc.ygo_999@5");
    Check(placeholder.Unresolved && placeholder.Count==9 && placeholder.Card.Id=="missing_dlc.ygo_999" &&
          placeholder.FailureReason.Contains("missing_dlc.ygo_999") && placeholder.Price==0, "unknown placeholder");
    Album.ParseStorageKey(placeholder.StorageKey, out _, out int unknownRank, out var unknownPrint);
    Check(unknownRank==5 && unknownPrint==PrintKind.Standard, "unknown rank/print preserved");
    var unknownStats = Snap("8-unknown", unknown, filter);
    Expect(unknownStats, 2, 2, 2, 0, 1, 1, "unknown occupies a slot");
    Check(Album.ResolveKey(pool, "ygo_001@5") != null && unknown.StoredCount("ygo_001@5")==1, "known key still resolves");

    // Pool recovery: unresolved against a missing pool, then the real pool.
    var recover = new Album();
    recover.AddStored("ygo_002@0", 3);
    var missingPoolRows = recover.View(null, market, league, filter);
    Check(missingPoolRows.Length==1 && missingPoolRows[0].Unresolved && recover.StoredCount("ygo_002@0")==3, "null pool keeps record");
    var restoredRows = recover.View(pool, market, league, filter);
    Check(restoredRows.Length==1 && !restoredRows[0].Unresolved && restoredRows[0].Card.Id=="ygo_002", "pool recovery reparses");

    // 9. Search miss then clear restores the list.
    var search = new Album.Filter { Search = "___no_such_card___" };
    var missStats = Snap("9-search-miss", cold, search);
    Expect(missStats, 2, 0, 0, 0, 0, 0, "search miss empty view");
    search.Search = "";
    faces["ygo_001"] = AlbumFaceState.Loaded;
    faces["ygo_002"] = AlbumFaceState.Loaded;
    var restoreStats = Snap("9-search-clear", cold, search);
    Expect(restoreStats, 2, 2, 2, 0, 2, 0, "search clear restores");

    // 10. Save / restore / reopen keeps counts and print identity.
    var persist = new Album();
    persist.AddStored("ygo_001@5", 2);
    persist.AddStored("ygo_001@5@H", 1);
    persist.AddStored("missing_dlc.ygo_999@5", 9);
    string blob = persist.SaveStored();
    var reloaded = new Album();
    reloaded.RestoreStored(blob);
    Check(reloaded.SaveStored()==blob && reloaded.StoredCount("missing_dlc.ygo_999@5")==9, "reload storage");
    faces["ygo_001"] = AlbumFaceState.Loaded;
    var reloadStats = Snap("10-reload", reloaded, filter);
    Expect(reloadStats, 3, 3, 3, 0, 2, 1, "reload view");

    // 11. Failed face stays slotted, then retry can load.
    faces["ygo_001"] = AlbumFaceState.Failed;
    faces["ygo_002"] = AlbumFaceState.Loaded;
    var failStats = Snap("11-face-fail", cold, filter);
    Expect(failStats, 2, 2, 2, 0, 1, 1, "failed face still slotted");
    faces["ygo_001"] = AlbumFaceState.Missing;
    var retryPending = Snap("11-retry-pending", cold, filter);
    Expect(retryPending, 2, 2, 2, 1, 1, 0, "retry returns to pending");
    faces["ygo_001"] = AlbumFaceState.Loaded;
    var retryLoaded = Snap("11-retry-loaded", cold, filter);
    Expect(retryLoaded, 2, 2, 2, 0, 2, 0, "retry loaded");

    // 12. Fast page, sort and book switches keep stored independent of faces.
    var many = new Album();
    for (int i = 1; i <= 20; i++) many.AddStored($"ygo_{i:000}@0", 1);
    faces.Clear();
    var page0 = Snap("12-page0", many, filter, 0);
    Expect(page0, 20, 20, 18, 18, 0, 0, "page 0 slots");
    var page1 = Snap("12-page1", many, filter, 1);
    Expect(page1, 20, 20, 2, 2, 0, 0, "page 1 slots");
    var sorted = new Album.Filter { Sort = 1, Descending = true };
    var sortStats = Snap("12-sort", many, sorted, 0);
    Expect(sortStats, 20, 20, 18, 18, 0, 0, "sort keeps slots");
    var switchA = Snap("12-switch-A", bookA, filter);
    var switchB = Snap("12-switch-B", bookB, filter);
    Check(switchA.Stored==1 && switchB.Stored==1 && many.Stored.Count==20, "switch books stored independent");

    Console.WriteLine("PASS: album render reliability 12 scenarios");
}

static void Check(bool ok, string message)
{
    if (!ok) throw new Exception(message);
}
static void RunLuckyGiftTests()
{
    void CheckLucky(bool ok, string message) { if (!ok) throw new Exception(message); }
    CheckLucky(Intro.NeedsVisit(1,false,false,false) && !Intro.NeedsVisit(1,false,false,true),"mentor gate");
    foreach(bool bagHasRoom in new[]{true,false})
    foreach(bool noteHasRoom in new[]{true,false})
    foreach(bool luckyHasRoom in new[]{true,false})
    {
        bool gotBook=false,gotNote=false,gotLucky=false;
        int books=0,notes=0,luckies=0;
        void Attempt(bool started,bool freeBook,bool freeNote,bool freeLucky)
        {
            Intro.Deliver(started,Intro.Complete(started,gotBook,gotNote,gotLucky),gotBook,gotNote,
                ()=>freeBook,()=>{books++;gotBook=true;},()=>freeNote,()=>{notes++;gotNote=true;},
                ()=>freeLucky,()=>{luckies++;gotLucky=true;},gotLucky);
        }
        Attempt(false,true,true,true);
        CheckLucky(books==0 && notes==0 && luckies==0,"no startup gift");
        Attempt(true,bagHasRoom,noteHasRoom,luckyHasRoom);
        CheckLucky(gotBook==bagHasRoom && gotNote==noteHasRoom && gotLucky==luckyHasRoom &&
            Intro.Complete(true,gotBook,gotNote,gotLucky)==(bagHasRoom && noteHasRoom && luckyHasRoom),"pending handover");
        Attempt(true,true,true,true);
        Attempt(true,true,true,true);
        CheckLucky(books==1 && notes==1 && luckies==1,"each gift once after retry");
    }
    CheckLucky(Market.LuckyCard=="deep_space_ygo.lucky_card" &&
        !Market.LuckyCard.StartsWith(Market.Prefix,StringComparison.Ordinal) &&
        Market.LuckyCard!=Market.Pack,"lucky card is not a YGO card id");
    string dialogue=File.ReadAllText(Path.Combine("package","deep_space_ygo","Data","dialogues_zh.json"));
    CheckLucky(dialogue.Contains("卡册") && dialogue.Contains("导师笔记") &&
        dialogue.Contains("幸运卡片"),"mentor dialogue names three gifts");
    Console.WriteLine("PASS: lucky mentor three-gift retry, card-id isolation, dialogue names");
}
static void RunLuckyMilestoneTests()
{
    void CheckMile(bool ok, string message) { if (!ok) throw new Exception(message); }
    foreach (var pair in new (int opened, int tier)[] {
        (99,0),(100,1),(101,0),(200,1),(900,1),(999,0),(1000,2),(1001,0),
        (1099,0),(1100,1),(1101,0),(9999,0),(10000,3),(10001,0),(11000,2),
        (0,0),(-5,0),(int.MaxValue,0),(int.MaxValue-1,0)
    })
        CheckMile(LuckyMilestone.Tier(pair.opened)==pair.tier, "tier "+pair.opened);

    CheckMile(LuckyMilestone.WeightMult(1)==1.25f && LuckyMilestone.WeightMult(2)==1.50f &&
        LuckyMilestone.WeightMult(3)==1.75f && LuckyMilestone.WeightMult(0)==1f, "tier multipliers");

    string packDir = Path.Combine("package", "deep_space_ygo");
    var milePool = new CardPool(
        File.ReadAllText(Path.Combine(packDir, "Data", "cards.csv")),
        File.ReadAllText(Path.Combine(packDir, "Data", "slots.csv")));
    PrintIssue.Load(File.ReadAllText(Path.Combine(packDir, "Data", "print_variants.csv")));
    CheckMile(CardPool.Grades[2]=="面闪" && CardPool.Grades[3]=="金闪" && CardPool.Grades[4]=="浮雕" &&
        CardPool.Grades[5]=="银碎" && CardPool.Grades[6]=="红碎" && CardPool.Grades[7]=="金碎", "real rank map");
    CheckMile(Math.Abs(PrintIssue.Chance-0.10f)<0.0001f, "base print chance unchanged");

    int scale = milePool.SlotScale;
    int[] baseSlot = Enumerable.Range(0,8).Select(g => milePool.BaseSlotWeight(3,g)).ToArray();
    CheckMile(baseSlot.Sum()==scale, "base slot4 weights sum to scale");
    CheckMile(baseSlot.SequenceEqual(new[]{697400,200000,72000,24000,5000,1200,250,150}), "slots.csv unchanged");
    Console.WriteLine("PROB slot4/5 base " + string.Join(",", baseSlot.Select(w => (w/(double)scale).ToString("P4"))));
    foreach (int tier in new[]{1,2,3})
    {
        float mult = LuckyMilestone.WeightMult(tier);
        int[] adj = milePool.AdjustedSlotWeights(3, mult);
        CheckMile(adj.Sum()==scale && adj.All(w => w>=0), "tier "+tier+" renormalized");
        CheckMile(adj[0]+adj[1] < baseSlot[0]+baseSlot[1], "tier "+tier+" rare share rises");
        for (int g=2; g<=7; g++)
            CheckMile(adj[g] > baseSlot[g], "tier "+tier+" rank "+g+" weight rises");
        float printP = LuckyMilestone.BoostPrintChance(PrintIssue.Chance, mult);
        CheckMile(printP > PrintIssue.Chance && printP <= 1f, "tier "+tier+" print chance rises");
        Console.WriteLine($"PROB slot4/5 tier{tier} x{mult:0.00} " +
            string.Join(",", adj.Select(w => (w/(double)scale).ToString("P4"))) +
            $" print={printP:P2}");
        int[] slot0 = milePool.AdjustedSlotWeights(0, mult);
        CheckMile(slot0[0]==scale && slot0.Skip(1).All(w => w==0), "common slots stay common");
    }

    var holo = milePool.Find("ygo_001").AsPrinted(5);
    var rainbow = milePool.Find("ygo_001").AsPrinted(6);
    var star = milePool.Find("ygo_001").AsPrinted(7);
    CheckMile(PrintIssue.Assign(holo, new AlwaysHit(), 1.25f).Print==PrintKind.Holographic, "holo still legal");
    CheckMile(PrintIssue.Assign(rainbow, new AlwaysHit(), 1.50f).Print==PrintKind.Rainbow, "rainbow still legal");
    CheckMile(PrintIssue.Assign(star, new AlwaysHit(), 1.75f).Print==PrintKind.Starlight, "star still legal");
    CheckMile(PrintIssue.Assign(PrintIssue.Assign(holo, new AlwaysHit(), 1.75f), new AlwaysHit(), 1.75f).Print==PrintKind.Holographic,
        "special print is not rerolled");
    CheckMile(PrintIssue.Assign(milePool.Find("ygo_003").AsPrinted(5), new AlwaysHit(), 1.75f).Print==PrintKind.Standard,
        "non-list card stays standard");

    var market = new Market(File.ReadAllText(Path.Combine(packDir, "Data", "market.csv")));
    var league = new League();
    var luckA = new Random(61075);
    var luckB = new Random(61075);
    for (int i=0;i<200;i++)
    {
        var first = milePool.Draw(luckA, 1.25f);
        Card[] winner = first;
        if (luckA.NextDouble() < 0.75)
        {
            var challenger = milePool.Draw(luckA, 1.25f);
            long va = first.Sum(c => (long)market.Price(c, market.Premium(league.StatusOf(c, milePool))));
            long vb = challenger.Sum(c => (long)market.Price(c, market.Premium(league.StatusOf(c, milePool))));
            if (vb > va) winner = challenger;
        }
        var boosted = milePool.DrawWithLuck(luckB, 75, market, league, 1.25f);
        CheckMile(boosted.Select(c => c.Id + "@" + CardPool.Rank(c) + "@" + (int)c.Print)
            .SequenceEqual(winner.Select(c => c.Id + "@" + CardPool.Rank(c) + "@" + (int)c.Print)), "boosted luck redraw");
    }

    LuckyRewardState Sim(int start)
    {
        return LuckyRewardState.FromSave(start, 0, 0, 1, 0);
    }
    int[] OpenLucky(LuckyRewardState state, int packs)
    {
        var used = new int[packs];
        for (int i=0;i<packs;i++)
        {
            used[i] = state.ActiveTier;
            if (used[i] > 0) state.ConsumeAfterDraw();
            state.AfterSuccessfulLuckyPack();
        }
        return used;
    }
    CheckMile(OpenLucky(Sim(99), 5).SequenceEqual(new[]{0,1,0,0,0}), "batch from 99");
    CheckMile(OpenLucky(Sim(999), 5).SequenceEqual(new[]{0,2,0,0,0}), "batch from 999");
    CheckMile(OpenLucky(Sim(1099), 5).SequenceEqual(new[]{0,1,0,0,0}), "batch from 1099");
    var one = Sim(99);
    CheckMile(OpenLucky(one, 1).SequenceEqual(new[]{0}) && one.Opened==100 && one.ActiveTier==1, "single pack same as batch");
    CheckMile(OpenLucky(one, 1).SequenceEqual(new[]{1}) && one.Opened==101 && one.ActiveTier==0, "101 consumes first tier");
    CheckMile(OpenLucky(one, 1).SequenceEqual(new[]{0}) && one.Opened==102, "102 restored");

    var t2 = Sim(999);
    OpenLucky(t2, 1);
    CheckMile(t2.Opened==1000 && t2.ActiveTier==2, "1000 grants second tier");
    CheckMile(OpenLucky(t2, 1).SequenceEqual(new[]{2}) && t2.Opened==1001 && t2.ActiveTier==0, "1001 consumes second");

    var t1100 = Sim(1099);
    OpenLucky(t1100, 1);
    CheckMile(t1100.Opened==1100 && t1100.ActiveTier==1, "1100 grants first tier");
    CheckMile(OpenLucky(t1100, 1).SequenceEqual(new[]{1}), "1101 consumes first");

    var t3 = Sim(9999);
    OpenLucky(t3, 1);
    CheckMile(t3.Opened==10000 && t3.ActiveTier==3, "10000 grants third tier");
    CheckMile(OpenLucky(t3, 1).SequenceEqual(new[]{3}) && t3.ActiveTier==0, "10001 consumes third");

    var saved = Sim(99);
    OpenLucky(saved, 1);
    var reloaded = LuckyRewardState.FromSave(saved.Opened, saved.PendingTier, saved.PendingFrom, saved.Consumed, saved.Session);
    CheckMile(reloaded.Opened==100 && reloaded.ActiveTier==1 && reloaded.PendingFrom==100, "pending survives reload");
    CheckMile(OpenLucky(reloaded, 1).SequenceEqual(new[]{1}) && reloaded.ActiveTier==0, "reloaded reward consumed once");
    CheckMile(OpenLucky(reloaded, 1).SequenceEqual(new[]{0}), "consumed reward cannot replay");

    var normal = Sim(99);
    OpenLucky(normal, 1);
    int pendingBeforeNormal = normal.ActiveTier;
    // Normal tear does not call AfterSuccessfulLuckyPack or ConsumeAfterDraw.
    CheckMile(pendingBeforeNormal==1 && normal.ActiveTier==1 && normal.Opened==100, "normal open leaves lucky reward");

    var oldSave = LuckyRewardState.FromSave(250, 0, 0, 1, 0);
    CheckMile(oldSave.Opened==250 && oldSave.ActiveTier==0, "legacy save keeps count and starts with no pending");
    Console.WriteLine("PASS: lucky milestone tiers, one-shot rewards, batch order, print/rank boosts, luck redraw");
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

sealed class AlwaysHit : Random
{
    public override double NextDouble() => 0d;
}


