using System.Reflection;
using DeepSpaceTCG;

var managed = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
    .Single(a => a.Key == "GameManagedDir").Value;
AppDomain.CurrentDomain.AssemblyResolve += (_,e) =>
{
    var path = Path.Combine(managed, new AssemblyName(e.Name).Name + ".dll");
    return File.Exists(path) ? Assembly.LoadFrom(path) : null;
};
if(args.Contains("--battle-rules"))
{
    BattleRulesTests.Run();
    return;
}
if(args.Contains("--luckmath"))
{
    double[] Row()
    {
        var row=new double[CardPool.Grades.Length];
        row[0]=70; row[1]=30; row[5]=10; row[7]=3;
        return row;
    }
    foreach(int luck in new[]{0,50,100})
    {
        var w=LuckMath.ApplyWeights(Row(),luck);
        if(Math.Abs(w.Sum()-1d)>1e-12 || w.Any(v=>v<0)) throw new Exception("luck normalize "+luck);
    }
    var a=LuckMath.ApplyWeights(Row(),0);
    var b=LuckMath.ApplyWeights(Row(),50);
    var c=LuckMath.ApplyWeights(Row(),100);
    if(!(b[5]>a[5] && c[5]>b[5] && b[7]>a[7] && c[7]>b[7])) throw new Exception("luck weights");
    Console.WriteLine("PASS: LuckMath 0/50/100 weights rise and normalize to 100%");
    return;
}
if(args.Contains("--committee"))
{
    string Read(string path)=>File.ReadAllText(Path.Combine("package/deep_space_tcg",path));
    LocalizationManager.Load("zh-CN",Read,Console.WriteLine,Console.WriteLine);
    var pool=new CardPool(Read("Data/cards.csv"), Read("Data/slots.csv"));
    var zh=Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string,string>>(Read("Data/i18n/zh-CN/npcs.json"));
    if(zh["committee.name"]!="卡牌委员会的工作人员" ||
       zh["committee_open_1"]!="想不想和我玩一个游戏" ||
       zh["committee_open_2"]!="我这里有九张卡，进行洗切翻面后，第一次花500、第二次花1500选一张拿走，最多选两次。" ||
       zh["committee_play"]!="玩" || zh["committee_refuse"]!="不玩" ||
       zh["committee_no_money"]!="哎，看来你钱还不够啊。" ||
       zh["committee_done"]!="我猜你选到了想要的卡")
        throw new Exception("committee lines");
    var banned=pool.Cards.Where(c=>c.Rarity is "C" or "U" or "R" or "RR" or "AR" or "SR" or "SAR" or "UR").GroupBy(c=>c.Rarity).Select(g=>g.First().Id).ToArray();
    var league=new League{result=new Week{players=new[]{new Player()},order=new[]{0},banned=banned}};
    var rng=new Random(711);
    var hits=Enumerable.Range(0,9).Select(_=>new int[8]).ToArray();
    for(int n=0;n<2000;n++)
    {
        var deal=Visit.BuildCommitteeCards(pool,rng,0,league);
        if(deal.Length!=9 || deal.Any(id=>league.StatusOf(pool.Find(id),pool)==Status.Banned))
            throw new Exception("committee deal");
        for(int s=0;s<9;s++) hits[s][CardPool.Rank(pool.Find(deal[s]))]++;
    }
    if(hits[0][3]<=hits[0][4] || hits[0][4]<=hits[0][5] || hits[1][2]<=hits[1][3] ||
       hits[3][2]<=hits[3][1] || hits[6][0]+hits[6][1]<1900)
        throw new Exception("committee slot weights");
    if(Visit.CommitteePickCost(0)!=500 || Visit.CommitteePickCost(1)!=1500 ||
       Visit.CommitteeCanAfford(499,0) || !Visit.CommitteeCanAfford(500,0) ||
       Visit.CommitteeCanAfford(1499,1) || !Visit.CommitteeCanAfford(1500,1))
        throw new Exception("committee prices");
    var zhUi=Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string,string>>(Read("Data/i18n/zh-CN/ui.json"));
    if(zhUi["Committee.unknown"]!="未知卡牌" || zhUi["Committee.flip500"]!="点击花费 500 信用点翻开" ||
       zhUi["Committee.flip1500"]!="点击花费 1500 信用点翻开")
        throw new Exception("committee back tooltip");
    string src=File.ReadAllText("Committee.cs");
    if(!src.Contains("AddChoice(DirectoryMaster.Item(\"$\")") ||
       !src.Contains("DismissCurrentClient(false,true,true)") ||
       !src.Contains("ClientIntent.DIALOGUE") ||
       !src.Contains("card_back") ||
       !src.Contains("TickCommittee") ||
       !src.Contains("Committee.unknown") ||
       !src.Contains("BeginCommitteeFinale") ||
       src.Contains("CurrentClientLeave") ||
       src.Contains("RichTextBuilder(4)"))
        throw new Exception("committee native chain");
    if(!src.Contains("CommitteeTooltipMinWidth=220") ||
       !src.Contains("CommitteeFinaleHold=1.9f") ||
       !src.Contains("CommitteeCollectDelay=0.22f") ||
       !src.Contains("CommitteeCollectDuration=0.58f") ||
       src.Contains("deck_settle") || src.Contains("gather") ||
       src.Contains("CommitteeShuffleArc") || src.Contains("DSTCG_COMMITTEE_GLOW") ||
       src.Contains("tooltipRichTextFunc=(_,__,___,____,_____)"))
        throw new Exception("committee polish chain");
    Console.WriteLine("PASS: committee lines, 9-slot deals, prices, back tooltip, native dialogue chain");
    return;
}
if(args.Contains("--battler"))
{
    string Read(string path)=>File.ReadAllText(Path.Combine("package/deep_space_tcg",path));
    LocalizationManager.Load("zh-CN",Read,Console.WriteLine,Console.WriteLine);
    var pool=new CardPool(Read("Data/cards.csv"), Read("Data/slots.csv"));
    pool.SetDecks(DeckList.Parse(Read("Data/decks.json")));
    BattleCatalog.Load(Read("Data/battle_cards.csv"));
    EffectCatalog.LoadBase(Read("Data/battle_effects.json"));
    var rng=new Random(75);
    for(int i=0;i<40;i++)
    {
        var deck=Visit.BuildBattlerDeck(pool,rng);
        if(deck.Length!=20 || deck.Any(id=>pool.Find(id)?.Rarity is not ("C" or "U")))
            throw new Exception("battler deck rarity");
    }
    var bannedC=pool.Cards.First(c=>c.Rarity=="C");
    var bannedU=pool.Cards.First(c=>c.Rarity=="U");
    var banLeague=new League{result=new Week{players=new[]{new Player()},order=new[]{0},banned=new[]{bannedC.Id,bannedU.Id}}};
    for(int i=0;i<40;i++)
    {
        var deck=Visit.BuildBattlerDeck(pool,rng,banLeague);
        if(deck.Any(id=>banLeague.StatusOf(pool.Find(id),pool)==Status.Banned))
            throw new Exception("battler banned card");
    }
    var visit=Visit.Create(Role.Battler,pool,rng);
    if(visit.DisplayName("")!="对战党" || visit.Seller || visit.battlerDeck.Length!=20 || visit.battlerReward<0)
        throw new Exception("battler visit");
    var zh=Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string,string>>(Read("Data/i18n/zh-CN/npcs.json"));
    if(zh["battler_open_1"]!="听说你很厉害，愿不愿意和我比一场。" ||
       zh["battler_open_2"]!="当然不会让你白打，赢了我的话会给你{reward}。" ||
       zh["battler_reward_credits"]!="500信用点" || zh["battler_reward_packs"]!="{0}包卡包" ||
       zh["battler_reward_r"]!="两张R卡" || zh["battler_reward_rr"]!="一张RR卡" ||
       zh["battler_fight"]!="对战" || zh["battler_refuse"]!="拒绝" ||
       zh["battler_need_box"]!="请把卡组盒放上来吧。" || zh["battler_not_ready"]!="你的卡组还没准备好呢" ||
       zh["battler_lose"]!="你还挺厉害的嘛，差一点就赢我了。")
        throw new Exception("battler lines");
    var zhUiBack=Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string,string>>(Read("Data/i18n/zh-CN/ui.json"));
    var enUiBack=Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string,string>>(Read("Data/i18n/en/ui.json"));
    var esUiBack=Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string,string>>(Read("Data/i18n/es/ui.json"));
    if(zhUiBack["Battler.cardBack"]!="卡背" || enUiBack["Battler.cardBack"]!="Card Back" || esUiBack["Battler.cardBack"]!="Dorso")
        throw new Exception("battler card back names");
    var announced=Entry.FormatBattlerOpen2(visit);
    if(!announced.StartsWith("当然不会让你白打，赢了我的话会给你") || announced.Contains("{reward}") ||
       !(announced.Contains("500信用点") || announced.Contains("包卡包") || announced.Contains("两张R卡") || announced.Contains("一张RR卡")))
        throw new Exception("battler reward announce "+announced);
    string battlerSrc=File.ReadAllText("Battler.cs");
    if(!battlerSrc.Contains("AddChoice(DirectoryMaster.Item(\"$\")") ||
       !battlerSrc.Contains("DismissCurrentClient(false,true,true)") ||
       !battlerSrc.Contains("ClientIntent.DIALOGUE") ||
       !battlerSrc.Contains("OnArrival") ||
       !battlerSrc.Contains("OpenBattlerBox") ||
       !battlerSrc.Contains("BattlerBackId") ||
       !battlerSrc.Contains("TickBattlerReveal") ||
       !battlerSrc.Contains("card_back") ||
       !battlerSrc.Contains("Battler.cardBack") ||
       !battlerSrc.Contains("contentWindow.IsVisible()") ||
       battlerSrc.Contains("CurrentClientLeave") ||
       battlerSrc.Contains("first.SetEndAction") ||
       battlerSrc.Contains("second.SetStartAction"))
        throw new Exception("battler native choice/leave/dispatch");
    int credits=0,packs=0,rare=0,doubles=0;
    var rewardRng=new Random(750);
    for(int i=0;i<2000;i++)
        switch(Visit.RollBattlerReward(rewardRng))
        {
            case 0: credits++; break;
            case 1: packs++; break;
            case 2: rare++; break;
            default: doubles++; break;
        }
    if(doubles>=rare || rare==0 || credits==0 || packs==0) throw new Exception("battler reward weights");
    var ready=pool.Decks[0].core_cards;
    if(!new DeckCheck(ready,pool,new League()).Legal) throw new Exception("ready deck");
    var match=BattleSimulator.Simulate(ready,visit.battlerDeck,pool,new Random(7));
    if(match==null || match.WinnerIndex is not (0 or 1)) throw new Exception("battler simulate");
    Console.WriteLine($"PASS: battler C/U deck, exact lines, rewards C{credits}/P{packs}/R{rare}/RR{doubles}, simulate {match.WinnerIndex}");
    return;
}
if(args.Contains("--sr-pack") || args.Contains("--christmas"))
{
    string Read(string path)=>File.ReadAllText(Path.Combine("package/deep_space_tcg",path));
    LocalizationManager.Load("zh-CN",Read,Console.WriteLine,Console.WriteLine);
    var pool=new CardPool(Read("Data/cards.csv"), Read("Data/slots.csv"));
    var rng=new Random(74);
    int fifth=0;
    var early=new int[4];
    for(int i=0;i<100;i++)
    {
        var pack=pool.DrawSrPack(rng);
        if(pack.Length!=5) throw new Exception("sr pack size");
        if(pack[4].Rarity=="SR") fifth++;
        for(int s=0;s<4;s++) if(pack[s].Rarity is "C" or "U" or "R" or "RR" or "AR" or "SR" or "SAR" or "UR") early[s]++;
        if(pack.Take(3).Any(c=>c.Rarity is not ("C" or "U"))) throw new Exception("sr slots 1-3");
    }
    if(fifth!=100) throw new Exception("sr fifth "+fifth);
    var slotHits=new[]{new int[8],new int[8],new int[8],new int[8]};
    var grades=CardPool.Grades;
    var rangeRng=new Random(20261224);
    for(int i=0;i<100;i++)
    {
        var pack=pool.DrawSrPack(rangeRng);
        for(int s=0;s<4;s++) slotHits[s][Array.IndexOf(grades,pack[s].Rarity)]++;
    }
    if(slotHits[0][0]<60 || slotHits[0][0]>95 || slotHits[1][0]<55 || slotHits[1][0]>90 ||
       slotHits[2][0]<40 || slotHits[2][0]>80 || slotHits[3][5]+slotHits[3][6]+slotHits[3][7]>5)
        throw new Exception("sr slots 1-4 outside normal pack range");
    var zhUi=Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string,string>>(Read("Data/i18n/zh-CN/ui.json"));
    if(zhUi["Entry.srPack"]!="SR卡包" || zhUi["Entry.srPackHelp"]!="极稀有的卡包，必出一张SR。" || Market.SrPackPrice!=3000)
        throw new Exception("sr pack text/price");
    if(!Entry.IsPackItem(new Model(Market.SrPack))) throw new Exception("sr pack open filter");
    Console.WriteLine($"PASS: 100 SR packs, slot5 SR {fifth}/100, price 3000, text exact");

    ChristmasEvent.Clock=()=>new DateTime(2026,12,23);
    if(ChristmasEvent.TodayKey()!=0 || ChristmasEvent.Due(ChristmasEvent.TodayKey(),false,false))
        throw new Exception("12.23");
    ChristmasEvent.Clock=()=>new DateTime(2026,12,26);
    if(ChristmasEvent.TodayKey()!=0 || ChristmasEvent.Due(0,false,false))
        throw new Exception("12.26");
    ChristmasEvent.Clock=()=>new DateTime(2026,12,24);
    if(ChristmasEvent.TodayKey()!=1224 || !ChristmasEvent.Due(1224,false,false) || ChristmasEvent.Due(1224,true,false))
        throw new Exception("12.24 gate");
    bool sent1224=false, sent1225=false;
    if(!ChristmasEvent.Due(1224,sent1224,sent1225)) throw new Exception("12.24 first");
    sent1224=true;
    if(ChristmasEvent.Due(1224,sent1224,sent1225)) throw new Exception("12.24 repeat");
    if(!ChristmasEvent.Lines(1224).SequenceEqual(new[]{"马上圣诞了，送你的礼物","另外，菜鸟，干的不赖嘛，继续加油。"}))
        throw new Exception("12.24 lines");
    ChristmasEvent.Clock=()=>new DateTime(2026,12,25);
    if(ChristmasEvent.TodayKey()!=1225 || !ChristmasEvent.Due(1225,true,false) || ChristmasEvent.Due(1225,true,true))
        throw new Exception("12.25 gate");
    if(!ChristmasEvent.Due(1225,sent1224,sent1225)) throw new Exception("12.25 first");
    sent1225=true;
    if(ChristmasEvent.Due(1225,sent1224,sent1225)) throw new Exception("12.25 repeat");
    if(!ChristmasEvent.Lines(1225).SequenceEqual(new[]{"圣诞快乐。你可以期待一下里面是什么。"}))
        throw new Exception("12.25 lines");
    if(ChristmasEvent.GiftId!="gift" || XmasHelper.GIFT_ID!="gift")
        throw new Exception("vanilla gift id");
    if(HarmonyLib.AccessTools.Method(typeof(XmasHelper),"OpenGift")==null)
        throw new Exception("OpenGift missing");
    var gift=new Model("gift");
    gift.EnableTag(ChristmasEvent.ContentTag,false);
    if(!ChristmasEvent.IsTaggedGift(gift) || gift.identifier!="gift")
        throw new Exception("tagged vanilla gift");
    var plain=new Model("gift");
    if(ChristmasEvent.IsTaggedGift(plain) || ChristmasEvent.TryOpenTaggedGift(plain))
        throw new Exception("untagged gift stays vanilla");
    Console.WriteLine("PASS: christmas dates, once-per-save flags, exact mentor lines, vanilla gift id");
    ChristmasEvent.Clock=()=>DateTime.Now;
    return;
}
if(args.Contains("--per-item"))
{
    PerItemTests.Run();
    return;
}
if(args.Contains("--startup"))
{
    string Read(string path)=>File.ReadAllText(Path.Combine("package/deep_space_tcg",path));
    var warnings=new List<string>();
    string bad="slot,C,U,R,RR,AR,SR,SAR,UR\n1,0,0,0,0,1000000,0,0,0\n2,0,0,0,0,0,1000000,0,0\n3,0,0,0,0,0,0,1000000,0\n4,0,0,0,0,0,0,0,1000000\n5,0,0,0,0,250000,250000,250000,250000";
    var recovered=Entry.LoadBasePool(p=>p=="Data/slots.csv"?bad:Read(p),false,warnings.Add,out var fallback);
    if(recovered.Count!=531 || warnings.Count!=1 || !warnings[0].Contains("slot 1: invalid AR weight") ||
       fallback!=Read("Data/slots.release.csv")) throw new Exception("slot fallback");
    Console.WriteLine(warnings[0]);
    warnings.Clear();
    LocalizationManager.Load("zh-CN",Read,Console.WriteLine,warnings.Add);
    var cards=Entry.LoadBasePool(Read,false,warnings.Add,out var odds);
    if(cards.Count!=531 || odds!=fallback || cards.ReadNames(Read("card_download_map_zh.csv"))!=531 ||
       warnings.Count!=0) throw new Exception("base startup "+string.Join(",",warnings));
    string zoomSrc=File.ReadAllText("AlbumWindow.cs");
    if(zoomSrc.Contains("Rank == 7 ? CardWidth") || zoomSrc.Contains("rank == 7 ? 0.06f") ||
       zoomSrc.Contains("Rank==7?.085f") || zoomSrc.Contains("0.07f + 0.04f") ||
       !zoomSrc.Contains("float lobeW = CardWidth * .53f") ||
       !zoomSrc.Contains("a.a = 0.22f + 0.12f * Mathf.Sin(4f * age)"))
        throw new Exception("UR zoom outer halo");
    var packs=new List<Expansion>();
    var random=new Random(68);
    if(args.Length>1)
    {
        var index=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(args[1],"packs.json")));
        foreach(string sub in index["packs"])
        {
            var root=Path.Combine(args[1],sub);

            string Text(string path)
            {
                try { return File.ReadAllText(Path.Combine(root,path)); }
                catch(FileNotFoundException) { return null; }
            }
            string meta=Text("pack_meta.json");
            var dlc=Expansion.Parse((string)Newtonsoft.Json.Linq.JObject.Parse(meta)["id"],meta,Text,null,odds,cards,warnings.Add);
            cards.Merge(dlc.Pool);
            packs.Add(dlc);
            if(dlc.Pool.Draw(random).Length!=5) throw new Exception(sub);
        }
        if(cards.Count!=1109 || packs.Count!=5) throw new Exception("expansion count");
    }
    var testBook=new Model(Entry.BinderId);
    var snapshot=BinderStorage.Read(testBook);
    foreach(var c in cards.Cards) snapshot.Cards.AddStored(c.Id);
    if(!snapshot.Commit()) throw new Exception("catalog storage");
    var inventory=BinderStorage.Read(testBook).Cards;
    var prices=new Market();
    var season=new League();
    foreach(var lang in new[]{"en","es","zh-CN"})
    {
        LocalizationManager.Load(lang,Read,Console.WriteLine,warnings.Add);
        foreach(var dlc in packs)
        {
            LocalizationManager.MergeExpansion(dlc,warnings.Add);
            LocalizationManager.MergeExpansionNpcs(dlc,warnings.Add);
        }
        foreach(var c in cards.Cards)
        {
            string localized=LocalizationManager.Get("cards",c.Id,null);
            if(string.IsNullOrWhiteSpace(localized) || !inventory.View(cards,prices,season,
                new Album.Filter{Search=localized,Grade=CardPool.Rank(c)+1}).Any(r=>r.Card==c) ||
                !inventory.View(cards,prices,season,new Album.Filter{Search=c.Id.ToUpperInvariant()}).Any(r=>r.Card==c))
                throw new Exception(lang+" "+c.Id);
        }
        for(int t=1;t<Album.Filter.Types.Length;t++)
            if(inventory.View(cards,prices,season,new Album.Filter{Type=t}).Length!=
                cards.Cards.Count(c=>c.Type==Album.Filter.Types[t])) throw new Exception("type "+t);
        Console.WriteLine($"PASS {lang} search, ID, rarity and type filters x {cards.Count}");
        {
            var localize=typeof(DialogueBook).GetMethod("LocalizeFavorite",BindingFlags.NonPublic|BindingFlags.Static)
                .CreateDelegate<Func<Role,string,string>>();
            string favoriteFallback=L.Npc("favorite.fallback");
            var families=cards.Cards.Where(c=>(c.Rarity=="C" && !c.Name.StartsWith("陈旧的") && !c.Name.StartsWith("陳舊的")) ||
                c.Rarity=="RR" || c.Rarity=="AR" || c.Name.EndsWith("ex",StringComparison.OrdinalIgnoreCase))
                .Select(c=>Visit.Family(c.Name)).Where(n=>n.Length>0).Distinct().ToArray();
            foreach(var family in families)
            {
                string localized=localize(Role.Fan,family);
                if(lang=="zh-CN" && localized!=family) throw new Exception("zh favorite "+family);
                if(string.IsNullOrWhiteSpace(localized) || localized==favoriteFallback)
                    throw new Exception(lang+" favorite "+family);
            }
            int expected=packs.Count==0?146:386;
            if(families.Length!=expected) throw new Exception("base favorite families "+families.Length);
            Console.WriteLine($"PASS {lang} favorite families {families.Length}/{expected}");
        }
    }
    if(warnings.Count!=0) throw new Exception(string.Join(",",warnings));
    var name=cards.Find("dstcg_001").DisplayName;
    LocalizationManager.MergeExpansion(null,warnings.Add);
    LocalizationManager.MergeExpansion(new Expansion{Id="bad",Read=p=>p.EndsWith("/ui.json")?
        throw new FormatException("broken reader"):p.Contains("/en/")?"{\"dstcg_001\":\"bad\",\"bad.one\":\"OK\"}":"{"},warnings.Add);
    if(warnings.Count==0 || name!=cards.Find("dstcg_001").DisplayName ||
       LocalizationManager.Get("cards","bad.one")!="OK" || cards.Draw(random).Any(c=>c.Expansion!=null))
        throw new Exception("locale isolation");
    Console.WriteLine($"PASS {cards.Count} cards, {packs.Count} packs, three locales, isolated invalid JSON and reader exceptions");
    return;
}
if(args.Contains("--favors"))
{
    const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
    var store=(PlayerStore)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PlayerStore));
    typeof(PlayerStore).GetField("instance",BindingFlags.NonPublic|BindingFlags.Static).SetValue(null,store);
    var entry=new Entry();
    typeof(Entry).GetField("id",flags).SetValue(entry,"deep_space_tcg");
    const string retired="deep_space_tcg.order_box";
    var register=typeof(Entry).GetMethod("RegisterWildeFavor",flags);
    foreach(int state in new[]{0,1,2})
    {
        var dict=store.networkUpgrade=new Dictionary<string,NetworkUpgrade>();
        var unrelated=dict["vanilla"]=new NetworkUpgrade("vanilla"){state=2};
        if(state!=0)
        {
            dict[retired]=new NetworkUpgrade(retired){state=state,isRepeatable=true};
            foreach(string key in new[]{Entry.TournamentFavorId,Entry.PremiumMerchantFavorId})
                dict[key]=new NetworkUpgrade(key){state=2};
        }
        for(int i=0;i<2;i++)
        {
            register.Invoke(entry,null);
            entry.RegisterPremiumMerchantFavor();
            if(dict.Count!=3 || dict.ContainsKey(retired) || dict["vanilla"]!=unrelated) throw new Exception("favor migration");
            foreach(string key in new[]{Entry.TournamentFavorId,Entry.PremiumMerchantFavorId})
                if(dict[key].state!=(state==0?1:2) || dict[key].isRepeatable ||
                    dict[key].prerequisite?.Contains(retired)==true) throw new Exception(key);
        }
    }
    Console.WriteLine("PASS: new and legacy favor dictionaries, purchased and available, repeat load, unrelated entry");
    return;
}
if(args.Contains("--album-lock"))
{
    const string regular="dstcg_312", mirror="dstcg_313";
    var book=new Album();
    book.AddStored(regular,3);
    book.AddStored(mirror,1);
    book.ToggleLock(regular);
    if(!book.CanQuickMove(regular) || !book.TakeOneStored(regular)) throw new Exception("3 to 2");
    var loaded=new Album();
    loaded.RestoreStored(book.SaveStored());
    loaded.RestoreLocked(book.SaveLocked());
    for(int n=2;n>=1;n--)
    {
        if(loaded.CanQuickMove(regular) || !loaded.CanQuickMove(mirror) || loaded.StoredCount(regular)!=n)
            throw new Exception("lock at "+n);
        loaded.ToggleLock(regular);
        if(!loaded.CanQuickMove(regular)) throw new Exception("unlock");
        loaded.ToggleLock(regular);
        if(!loaded.TakeOneStored(regular)) throw new Exception("manual removal");
    }
    if(loaded.CanQuickMove(regular)) throw new Exception("empty");
    Console.WriteLine("PASS album lock 3/2/1/0, unlock, manual removal, independent IDs, save/load");
    return;
}
if(args.Contains("--card-price"))
{
    const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
    string Read(string key)=>File.ReadAllText(Path.Combine("package/deep_space_tcg",key));
    var cards=new CardPool(Read("Data/cards.csv"),Read("Data/slots.csv"));
    cards.ReadNames(Read("card_download_map_zh.csv"));
    var entry=Entry.Active=new Entry();
    typeof(Entry).GetField("pool",flags).SetValue(entry,cards);
    var catalog=(Dictionary<string,Card>)typeof(Entry).GetField("catalog",flags).GetValue(entry);
    var league=(League)typeof(Entry).GetField("league",flags).GetValue(entry);
    var market=new Market(Read("Data/market.csv"));
    var compose=typeof(GameItem).GetMethod("ComposeItemValue",flags|BindingFlags.Public);
    var directory=new ModItemDirectory();
    typeof(Directory<GameItem>).GetMethod("Awake",flags).Invoke(directory,null);
    int serial=100;
    foreach(var card in cards.Cards)
    {
        string key=Market.Prefix+card.Id;
        catalog.Add(key,card);
        directory.Add(key,()=>entry.Configure(new Model(key){uniqueId=++serial},card));
        foreach(var status in new[]{Status.Hot,Status.Cold,Status.Banned,Status.Normal})
        {
            string[] Ids(Status s)=>s==status?new[]{card.Id}:Array.Empty<string>();
            league.result=new Week{players=new DeepSpaceTCG.Player[1],order=new[]{0},hot=Ids(Status.Hot),cold=Ids(Status.Cold),banned=Ids(Status.Banned)};
            var item=DirectoryMaster.Item(key,true);
            long expected=market.Price(card,market.Premium(status));
            if(item.GetBaseValue()!=card.BasePrice || item.unitBaseValue!=card.BasePrice ||
               item.GetTagReadonly("deep_space_tcg.price").GetInt()!=expected) throw new Exception(key+" creation");
            if(card.Id=="dstcg_318" && status==Status.Hot)
            {
                if(expected!=540 || card.BasePrice!=180) throw new Exception("Mewtwo");
                item.SetValue(540); item.unitBaseValue=540;
                var nodes=SaveManager.EncodeNodes(item);
                nodes[0].name=nodes[0].shortDescription="";
                item=SaveManager.DecodeNodes(nodes);
                if(item.unitValue!=540) throw new Exception("legacy fixture");
            }
            long estimate=item.unitValue;
            Entry.CardEstimate.Prefix(item,ref estimate);
            Entry.CardEstimate.Prefix(item,ref estimate);
            long quote=(long)compose.Invoke(item,new object[]{estimate,0L,0L,0L,1d,0});
            if(quote!=expected || item.unitValue!=card.BasePrice || item.unitBaseValue!=card.BasePrice ||
               item.GetBaseValue()!=card.BasePrice) throw new Exception(key+" quote "+quote);
            item.SetValue(expected);
            long anchor=0;
            if(Entry.CardBaseValue.Prefix(item,ref anchor) || anchor!=card.BasePrice || item.unitValue!=anchor)
                throw new Exception(key+" base");
        }
    }
    catalog.Add(Market.Pack,null);
    foreach(var key in new[]{Market.Pack,"other"})
    {
        var item=new Model(key);
        long price=143;
        Entry.CardEstimate.Prefix(item,ref price);
        if(!Entry.CardBaseValue.Prefix(item,ref price) || price!=143) throw new Exception(key);
    }
    Console.WriteLine($"PASS {cards.Count} cards x 4 statuses, legacy Mewtwo 540/180, pack and non-card");
    return;
}
if(args.Contains("--card-locale"))
{
    const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
    string Read(string key)=>File.ReadAllText(Path.Combine("package/deep_space_tcg",key));
    void Load(string lang)=>LocalizationManager.Load(lang,Read,Console.WriteLine,msg=>throw new Exception(msg));
    Load("en-US");
    string odds=Read("Data/slots.csv");
    var cards=new CardPool(Read("Data/cards.csv"),odds);
    if(cards.Count!=531 || cards.ReadNames(Read("card_download_map_zh.csv"))!=531) throw new Exception("base map");
    if(args.Length>1)
    {
        string ExpansionText(string path)=>File.ReadAllText(Path.Combine(args[1],path));
        var exp=Expansion.Parse("deep_space_tcg_exp_sv10",ExpansionText("pack_meta.json"),ExpansionText,null,odds,cards,msg=>throw new Exception(msg));
        if(exp.Pool.Count!=132) throw new Exception("SV10 count");
        cards.Merge(exp.Pool);
    }
    var entry=new Entry();
    typeof(Entry).GetField("pool",flags).SetValue(entry,cards);
    var rule=new CommissionRule{mode="single_card",titleKey="Commission.cardTitle",descKey="Commission.cardDesc",progressKey="Commission.cardProgress"};
    var album=new Album();
    var market=new Market();
    var league=new League();
    foreach(var c in cards.Cards) album.AddStored(c.Id);
    bool Found(Card card,string query)=>album.View(cards,market,league,new Album.Filter{Search=query}).Any(row=>row.Card==card);
    foreach(var lang in new[]{"en","es-MX","zh-CN"})
    {
        Load(lang);
        var language=LocalizationManager.Language;
        var names=Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string,string>>(Read($"Data/i18n/{language}/cards.json"));
        foreach(var card in cards.Cards)
        {
            string name=names[card.Id];
            if(string.IsNullOrWhiteSpace(name) || name!=card.DisplayName ||
                (language!="zh-CN" && name.Any(c=>c>='一' && c<='龥')) ||
                !Found(card,name.ToLowerInvariant()) || !Found(card,card.Id.ToUpperInvariant()) ||
                !CardTooltip.BuildRichText(card,Status.Normal,42).Contains(name) ||
                entry.Configure(new Model(Market.Prefix+card.Id),card).name!=name)
                throw new Exception("card name/search "+card.Id+" "+name);
            foreach(string method in new[]{"FormatCommissionTitle","FormatCommissionDesc","FormatCommissionProgress"})
            {
                object[] parameters=method.EndsWith("Progress")?new object[]{rule,card.Id,1}:new object[]{rule,card.Id};
                if(!((string)typeof(Entry).GetMethod(method,flags).Invoke(entry,parameters)).Contains(name))
                    throw new Exception(method+" "+card.Id);
            }
            if(language=="zh-CN" && card.Name!=name) throw new Exception("canonical name drift "+card.Id);
            if(language!="zh-CN" && ((card.Rarity=="C" && !card.Name.StartsWith("陈旧的")) ||
                card.Rarity=="RR" || card.Rarity=="AR" || card.Name.EndsWith("ex")))
            {
                string family=Visit.Family(card.Name);
                string query=L.Npc("favorite."+family);
                if(!new DialogueBook().FormatBuyer(300,Role.Fan,family).Contains(query) || !Found(card,query))
                    throw new Exception("unsearchable request "+family+" "+query);
            }
        }
        if(language=="es" && !Found(cards.Find("dstcg_255"),"agarrador mecanico")) throw new Exception("accent search");
        if(language=="en" && !Found(cards.Find("dstcg_001"),"Bulbasaur")) throw new Exception("EN");
        Console.WriteLine($"PASS {language} {cards.Count} item names, tooltips, searches, requests, commissions");
    }
    return;
}
if(args.Contains("--lucky"))
{
    foreach(var lang in new[]{"zh-CN","en","es"})
    {
        LocalizationManager.Load(lang,p=>File.ReadAllText("package/deep_space_tcg/"+p),Console.WriteLine,Console.WriteLine);
        string count=L.F("BatchOpen.opened", 37);
        if(!count.Contains("37") || (lang=="zh-CN" && count!="已拆包：37包")) throw new Exception(count);
    }
    const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    if(typeof(ItemMultiSelectHandler).GetField("selectedItems",flags)?.FieldType!=typeof(List<GameItemElement>) ||
       typeof(ItemMultiSelectHandler).GetMethod("FinalizeBand",flags)==null ||
       typeof(ItemMultiSelectHandler).GetField("key",flags)?.FieldType!=typeof(UnityEngine.KeyCode) ||
       typeof(ItemSelectHandler).GetMethod("OnEventUpdate",flags)?.ReturnType!=typeof(bool) ||
       typeof(ItemMultiSelectHandler).GetMethod("OnEventUpdate",flags)?.ReturnType!=typeof(bool))
        throw new Exception("native selection contract");
    var entry=new Entry();
    var manager = typeof(InputActionManager);
    if(manager.GetMethod("UpdateKeys",flags)==null ||
       manager.GetField("tempKeysPressed",flags)?.FieldType!=typeof(ISet<UnityEngine.KeyCode>) ||
       manager.GetField("tempKeysReleased",flags)?.FieldType!=typeof(ISet<UnityEngine.KeyCode>))
        throw new Exception("native input dispatch contract");
    var mixed=new HashSet<UnityEngine.KeyCode>{ UnityEngine.KeyCode.Escape, UnityEngine.KeyCode.LeftArrow };
    for(int k=(int)UnityEngine.KeyCode.Mouse0;k<=(int)UnityEngine.KeyCode.Mouse6;k++) mixed.Add((UnityEngine.KeyCode)k);
    var released=new HashSet<UnityEngine.KeyCode>(mixed);
    var expected=mixed.Where(key=>key!=UnityEngine.KeyCode.Mouse0).ToArray();
    Entry.BlockResultLeftClick(mixed,released);
    if(!mixed.SetEquals(expected) || !released.SetEquals(expected))
        throw new Exception("result left-click gate");
    Console.WriteLine("PASS: only Mouse0 blocked on press/release, Mouse1..6 and keyboard preserved");
    var tool=entry.ConfigureLuckyCard(new Model(Market.LuckyCard));
    if(!Entry.PassLuckyInput(tool,true,false) || Entry.PassLuckyInput(tool,false,false) ||
       Entry.PassLuckyInput(tool,true,true) || Entry.PassLuckyInput(null,true,false) ||
       Entry.PassLuckyInput(new Model("another_tool"),true,false))
        throw new Exception("equipped input isolation");
    UISettings.current=(UISettings)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(UISettings));
    UISettings.current.gridSize=16;
    var grid=(TestGrid)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(TestGrid));
    typeof(GameGridInventory).GetField("items",flags).SetValue(grid,new List<GameItem>());
    typeof(GameGridInventory).GetProperty("inventoryShape").SetValue(grid,new GridShapeBuilder(19,3).SetDataFill(0).SetDataOutside(1).Build());
    var slot=grid.TryFindOneValidInventorySlot(tool,true);
    if(slot?.itemGridShape==null || slot.numTransfer!=1 || slot.itemGridShape.minX!=0 || slot.itemGridShape.minY!=0 ||
       slot.itemGridShape.width!=3 || slot.itemGridShape.height!=2) throw new Exception("lucky first slot");
    T Bare<T>() => (T)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(T));
    var store=Bare<EmporiumEntry>();
    if(Entry.OwnsLuckyCard(store,null)) throw new Exception("empty store");
    ModHelper.SetItemOwnerShip(tool,true);
    if(!Entry.OwnsLuckyCard(store,tool)) throw new Exception("equipped");
    if(!Entry.PlaceGift(tool,null,grid)) throw new Exception("tool placement");
    foreach(string name in new[]{"invElement","frontInvinvElement","backInvinvElement","backInvinvElementCounter","showcaseElement","stashHolderElement"})
    {
        var root=typeof(EmporiumEntry).GetProperty(name);
        root.SetValue(store,grid);
        if(!Entry.OwnsLuckyCard(store,null)) throw new Exception(name);
        ModHelper.SetItemOwnerShip(tool,false);
        if(Entry.OwnsLuckyCard(store,null)) throw new Exception("sold "+name);
        ModHelper.SetItemOwnerShip(tool,true);
        root.SetValue(store,null);
    }
    var box=new Model("toolbox");
    var window=Bare<PixelWindow>();
    typeof(PixelWindow).GetProperty("childElement").SetValue(window,grid);
    typeof(GameItem).GetProperty("contentWindow").SetValue(box,window);
    typeof(PixelWindow).GetProperty("parentItems").SetValue(window,new List<GameItem>{box});
    grid.AddParent(window);
    var outer=Bare<TestGrid>();
    typeof(GameGridInventory).GetField("items",flags).SetValue(outer,new List<GameItem>{box});
    typeof(EmporiumEntry).GetProperty("stashHolderElement").SetValue(store,outer);
    ModHelper.SetItemOwnerShip(box,true);
    if(!Entry.OwnsLuckyCard(store,null)) throw new Exception("nested stash");
    ModHelper.SetItemOwnerShip(box,false);
    if(Entry.OwnsLuckyCard(store,null)) throw new Exception("visitor toolbox");
    Console.WriteLine("PASS: merchant ownership, equipped, six roots, sold, nested stash, visitor container");
    string visitorsPath = new[] { "Visitors.cs", Path.Combine("..", "..", "Visitors.cs") }.First(File.Exists);
    string visitors = File.ReadAllText(visitorsPath);
    if (!visitors.Contains("if (!OwnsLuckyCard(EmporiumEntry.Instance, equipped))") ||
        visitors.Contains("random.Next(100) < 35"))
        throw new Exception("merchant lucky listing is not 100% when unowned");
    Console.WriteLine("PASS: merchant lists lucky card at 100% when unowned/unequipped, 0% when owned/equipped");
    if(Entry.IsPackItem(tool) || !Entry.IsPackItem(new Model(Market.Pack)) || !Entry.IsPackItem(new Model(Market.Pack151))
        || !Entry.IsPackItem(new Model(Market.PremiumPack)) || !Entry.IsPackItem(new Model(Market.SrPack))) throw new Exception("pack filter");
    Console.WriteLine("PASS lucky selection contract, three locales, pack filter and 3x2 first slot");
    return;
}
if(args.Contains("--formal"))
{
    string ReadData(string path)=>File.ReadAllText("package/deep_space_tcg/"+path);
    var zhUi=Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string,string>>(ReadData("Data/i18n/zh-CN/ui.json"));
    var enUi=Newtonsoft.Json.JsonConvert.DeserializeObject<Dictionary<string,string>>(ReadData("Data/i18n/en/ui.json"));
    if(zhUi.Count!=enUi.Count || zhUi.Keys.Except(enUi.Keys).Any() || enUi.Keys.Except(zhUi.Keys).Any())
        throw new Exception("i18n key parity mismatch");
    if(zhUi.ContainsKey("Duel.test") || zhUi.ContainsKey("Duel.again") || enUi.ContainsKey("Duel.test") || enUi.ContainsKey("Duel.again"))
        throw new Exception("obsolete duel test keys remain");
    if(enUi["Duel.coin"]!="PokéCoin" || zhUi["Duel.coin"]!="宝可币") throw new Exception("Duel.coin mismatch");
    if(zhUi["Common.listSep"]!="、" || enUi["Common.listSep"]!=", ") throw new Exception("Common.listSep mismatch");
    if(zhUi["Duel.matchRow"]!="{0}. {1}" || enUi["Duel.matchRow"]!="{0}. {1}") throw new Exception("Duel.matchRow mismatch");
    if(typeof(Entry).GetProperty("TestMode",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static)!=null ||
       typeof(Entry).GetField("TournamentTestUnlock",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static)!=null ||
       typeof(Entry).GetMethod("OnPlayAgain",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)!=null ||
       typeof(League).GetMethod("StartNewTestSession",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)!=null)
        throw new Exception("obsolete test unlock/rematch member remains");

    LocalizationManager.Load("en",ReadData,Console.WriteLine,Console.WriteLine);
    var pool=new CardPool(ReadData("Data/cards.csv"),ReadData("Data/slots.csv"));
    pool.ReadNames(ReadData("card_download_map_zh.csv"));
    pool.SetDecks(DeckList.Parse(ReadData("Data/decks.json")));
    var league=new League{seed=7};
    league.Sync(7,false,pool);
    var deck=pool.Decks[0].core_cards;

    // Formal unlock gates: favor + Sunday + closed + not entered this week
    if(Enumerable.Range(1,6).Any(d=>Entry.OpenDay(d,true,true,league.current)) ||
       Entry.OpenDay(7,true,false,league.current) || Entry.OpenDay(7,false,true,league.current) ||
       !Entry.OpenDay(7,true,true,league.current)) throw new Exception("formal gate");

    // Legacy save compatibility: old testMode=true settled session must not block formal week, and legacy testPayouts still drain
    var legacyJson=@"{""seed"":7,""session"":{""weekNumber"":1,""testMode"":true,""active"":false,""settled"":true,""currentIndex"":7,""opponents"":[]},""testPayouts"":[{""week"":1,""rank"":2,""delivered"":0,""credited"":false}]}";
    var legacyLeague=Newtonsoft.Json.JsonConvert.DeserializeObject<League>(legacyJson);
    legacyLeague.Sync(7,false,pool);
    if(legacyLeague.PendingAwards().Count()!=1 || legacyLeague.PendingAwards().Single().Count!=5)
        throw new Exception("legacy testPayouts freeze/drain");
    var resumedFresh=legacyLeague.EnsureArenaSession(pool);
    if(resumedFresh==null || !resumedFresh.active || resumedFresh.settled)
        throw new Exception("leftover settled test session blocked formal week");

    // Unfinished session resume + formal settlement + weekly-once
    var s1=league.EnsureArenaSession(pool);
    if(s1==null || !s1.active || s1.settled) throw new Exception("session start");
    if(league.PlayNextMatch(deck,pool,"MyDeck")==null || !s1.awaitingNext || !league.AdvanceNextOpponent())
        throw new Exception("match 1");
    var savedMid=Newtonsoft.Json.JsonConvert.SerializeObject(league);
    var reloaded=Newtonsoft.Json.JsonConvert.DeserializeObject<League>(savedMid);
    if(!Entry.OpenDay(7,true,true,reloaded.current)) throw new Exception("unfinished session must remain resumable on Sunday");
    var s2=reloaded.EnsureArenaSession(pool);
    if(s2.currentIndex!=1 || s2.playerMatches.Count!=1) throw new Exception("session resume");
    if(!reloaded.QuickFinishRemaining(deck,pool,"MyDeck") || !s2.settled || !reloaded.current.playerEntered)
        throw new Exception("quick finish");
    if(Entry.OpenDay(7,true,true,reloaded.current)) throw new Exception("weekly-once violation");
    if(reloaded.current.players.Last().summary.Contains("、")) throw new Exception("en summary used Chinese separator");
    var sessionAward=reloaded.GetSessionAward();
    if(sessionAward==null || sessionAward.Complete) throw new Exception("pending award missing");
    int cCash=0,cItems=0;
    for(int i=0;i<3;i++) sessionAward.Deliver(cCash,v=>cCash+=v,k=>{cItems++;return true;},()=>{});
    if(!sessionAward.Complete || cCash!=sessionAward.Cash || cItems!=sessionAward.Count) throw new Exception("duplicate claim");
    Console.WriteLine("PASS formal gates, i18n parity, legacy compat, session resume, weekly-once, anti-duplicate claim");
    return;
}
if(args.Contains("--third-place"))
{
    var expectedCounts=new[]{0,3,2,1,9,6,6,4,4,3};
    var expectedCash=new[]{0,3000,2000,1000,900,600,600,400,400,300};
    for(int r=1;r<=9;r++)
    {
        var a=TournamentAward.Create(7,r);
        string expectedItem=r<=3?Market.FoilToken:Market.Pack;
        if(a.Cash!=expectedCash[r] || a.Item!=expectedItem || a.Count!=expectedCounts[r] ||
           a.cashAtSettlement!=expectedCash[r] || a.itemAtSettlement!=expectedItem || a.countAtSettlement!=expectedCounts[r])
            throw new Exception("new reward rank "+r);
    }
    // Multi-FoilToken partial delivery, save/reload, and anti-duplicate verification (Rank 1: 3 coins + 3000c, Rank 2: 2 coins + 2000c)
    foreach(int r in new[]{1,2})
    {
        var a=TournamentAward.Create(7,r);
        int cash=0,coins=0,saves=0;
        int targetCoins=expectedCounts[r], targetCash=expectedCash[r];
        while(!a.Complete)
        {
            int cap=1;
            a.Deliver(cash,v=>cash+=v,k=>{
                if(k!=Market.FoilToken) throw new Exception("expected FoilToken");
                if(cap<=0) return false;
                cap--; coins++; return true;
            },()=>saves++);
            a=Newtonsoft.Json.JsonConvert.DeserializeObject<TournamentAward>(Newtonsoft.Json.JsonConvert.SerializeObject(a));
        }
        // Anti-duplicate re-deliver after completion
        a.Deliver(cash,v=>cash+=v,k=>{coins++;return true;},()=>saves++);
        if(!a.Complete || cash!=targetCash || coins!=targetCoins || saves<targetCoins+1)
            throw new Exception("multi-coin delivery rank "+r);
    }
    // Historical freeze preservation across all legacy save schemas
    var oldV0645Rank1=Newtonsoft.Json.JsonConvert.DeserializeObject<TournamentAward>(@"{""week"":6,""rank"":1,""delivered"":0,""credited"":false}");
    var oldV0645Rank3=Newtonsoft.Json.JsonConvert.DeserializeObject<TournamentAward>(@"{""week"":6,""rank"":3,""delivered"":1,""credited"":false}");
    var oldRank2=Newtonsoft.Json.JsonConvert.DeserializeObject<TournamentAward>(@"{""week"":6,""rank"":2,""delivered"":0,""credited"":false,""cashAtSettlement"":2000}");
    var oldRank4=Newtonsoft.Json.JsonConvert.DeserializeObject<TournamentAward>(@"{""week"":6,""rank"":4,""delivered"":0,""credited"":false,""cashAtSettlement"":1000}");
    var preRevRank2=Newtonsoft.Json.JsonConvert.DeserializeObject<TournamentAward>(@"{""week"":6,""rank"":2,""delivered"":0,""credited"":false,""cashAtSettlement"":2000,""countAtSettlement"":9}");
    var preRevRank3=Newtonsoft.Json.JsonConvert.DeserializeObject<TournamentAward>(@"{""week"":6,""rank"":3,""delivered"":0,""credited"":false,""cashAtSettlement"":1500,""countAtSettlement"":5}");
    if(oldV0645Rank1.Cash!=2000 || oldV0645Rank1.Item!=Market.FoilToken || oldV0645Rank1.Count!=1 ||
       oldV0645Rank3.Cash!=2000 || oldV0645Rank3.Item!=Market.Pack || oldV0645Rank3.Count!=1 ||
       oldRank2.Cash!=2000 || oldRank2.Item!=Market.Pack || oldRank2.Count!=5 ||
       oldRank4.Cash!=1000 || oldRank4.Item!=Market.Pack || oldRank4.Count!=1 ||
       preRevRank2.Cash!=2000 || preRevRank2.Item!=Market.Pack || preRevRank2.Count!=9 ||
       preRevRank3.Cash!=1500 || preRevRank3.Item!=Market.Pack || preRevRank3.Count!=5)
        throw new Exception("historical freeze violated");
    var current3=TournamentAward.Create(7,3);
    foreach(var award in new[]{current3,oldV0645Rank3})
    {
        var saved=Newtonsoft.Json.JsonConvert.SerializeObject(award);
        var restored=Newtonsoft.Json.JsonConvert.DeserializeObject<TournamentAward>(saved);
        int cash=0, items=0;
        for(int n=0;n<2;n++)
            restored.Deliver(cash,v=>cash+=v,k=>{items++;return k==award.Item;},()=>{});
        if(!restored.Complete || cash!=award.Cash || cash!=(award==current3?1000:2000) ||
           items!=(award==current3?1:0)) throw new Exception("Third place payout");
    }
    if(new PrizeNotice{rank=3}.Reward!=1000) throw new Exception("Historical notice");
    Console.WriteLine("PASS rewards 1..9 (1st=3c+3000, 2nd=2c+2000, 3rd=1c+1000, 4th=9p+900, 5-6=6p+600, 7-8=4p+400, 9=3p+300) + multi-coin partial + historical freeze");
    return;
}
Run();

static void Run()
{
    var root = Path.GetFullPath("package/deep_space_tcg");
    LocalizationManager.Load("zh",p=>File.ReadAllText(Path.Combine(root,p)),Console.WriteLine,Console.WriteLine);
    if(!CardImages.HasImageHeader(File.ReadAllBytes(Path.Combine(root,"Textures","card_back.png"))))
        throw new Exception("missing packaged card back");
    foreach(string clip in new[]{"zip","flip","rise","bloom","gold_shake","chime","paper"})
        if(new FileInfo(Path.Combine(root,"Sounds",clip+".wav")).Length<=44) throw new Exception(clip);
    var xml = System.Xml.Linq.XDocument.Load(Path.Combine(root, "manifest.xml")).Root;
    var manifest = new ModManifest { ID = xml.Element("ID").Value, Name = xml.Element("Name").Value };
    if (manifest.ID != "deep_space_tcg" || ModHelper.GetModFolder(manifest.ID) != null)
        throw new Exception("Expected the pre-registration state");
    // Exercise the packaged DLL in the same order as LoadModDll, before publishing its folder.
    var dll = Assembly.LoadFrom(Path.Combine(root, xml.Element("Assemblies").Element("Assembly").Value));
    var mod = (IMod)Activator.CreateInstance(dll.GetType("DeepSpaceTCG.Entry", true));
    var gate=dll.GetType("DeepSpaceTCG.Entry+OpeningTooltipGate",true);
    var prefixes=gate.GetMethods(BindingFlags.NonPublic|BindingFlags.Static)
        .Where(m=>m.IsDefined(typeof(HarmonyLib.HarmonyPrefix))).ToArray();
    if(prefixes.Length!=4) throw new Exception("missing tooltip guard");
    foreach(var method in prefixes)
    {
        var info=method.GetCustomAttribute<HarmonyLib.HarmonyPatch>().info;
        if(HarmonyLib.AccessTools.Method(info.declaringType,info.methodName,info.argumentTypes)==null ||
           !(bool)method.Invoke(null,null)) throw new Exception("tooltip guard "+method.Name);
    }
    Console.WriteLine("PASS: 4 native tooltip targets resolved, inactive gate allows original calls");
    mod.Init(manifest);
    mod.OnEnable();
    mod.OnDisable();
    Console.WriteLine("PASS: packaged DLL enabled and disabled without a registered mod folder");
    string Read(string name) => File.ReadAllText("package/deep_space_tcg/Data/" + name + ".csv");
    var pool = new CardPool(Read("cards"), Read("slots"));
    if(pool.ReadNames(File.ReadAllText(Path.Combine(root,"card_download_map_zh.csv")))!=531) throw new Exception("Chinese catalog");
    BattleCatalog.Load(File.ReadAllText(Path.Combine(root,"Data/battle_cards.csv")));
    EffectCatalog.LoadBase(File.ReadAllText(Path.Combine(root,"Data/battle_effects.json")));
    pool.SetDecks(new DeckList{decks=ReserveDecks.Create()});
    pool.SetDecks(DeckList.Parse(File.ReadAllText(Path.Combine(root,"Data/decks.json"))));
    {
        foreach(int fixedSeed in new[]{7,42,644,2026,9001})
        {
            var test=new League{seed=fixedSeed};
            test.Sync(7,false,pool);
            var w=test.current;
            if(Enumerable.Range(1,6).Any(day=>Entry.OpenDay(day,true,true,w)) ||
               Entry.OpenDay(7,false,true,w) || Entry.OpenDay(7,true,false,w) || !Entry.OpenDay(7,true,true,w))
                throw new Exception("Sunday");
            if(!test.SettleWithPlayer(pool,pool.Decks[0].core_cards,true,out int rank)) throw new Exception("entry");
            if(w.playerWins.Length!=8 || w.playerWins.Count(b=>b)!=w.wins[8] || w.wins.Sum()!=36 ||
               test.SettleWithPlayer(pool,pool.Decks[0].core_cards,true,out _) || test.notices.Count!=0 ||
               Entry.OpenDay(7,true,true,w)) throw new Exception("matches");
            var replay=new Random(fixedSeed ^ 486187739 ^ 104729);
            for(int i=0;i<8;i++) for(int j=i+1;j<9;j++)
            {
                var match=BattleSimulator.Simulate(w.players[i].deck,w.players[j].deck,pool,replay);
                if(j==8 && w.playerWins[i]!=(match.WinnerIndex==1)) throw new Exception("match order");
            }
            test.Sync(7,true,pool);
            if(test.result!=w || test.awards.Count!=1) throw new Exception("second settlement");
            Console.WriteLine($"MATCHES {fixedSeed} "+string.Join(" ",w.playerWins.Select((v,i)=>w.players[i].name+(v?"+":"-"))));
            Console.WriteLine($"SEED {fixedSeed} rank={rank} wins={string.Join(",",w.wins)} order={string.Join(",",w.order)} trends={string.Join(",",w.banned.Concat(w.hot).Concat(w.cold))}");
        }

        var blocked=new League{seed=7};
        blocked.Sync(7,false,pool);
        var legal=pool.Decks[0].core_cards;
        blocked.result=new Week{players=blocked.current.players,order=Enumerable.Range(0,8).ToArray(),banned=new[]{legal[0]},hot=Array.Empty<string>(),cold=Array.Empty<string>()};
        if(blocked.SettleWithPlayer(pool,legal,true,out _) || blocked.current.Settled) throw new Exception("ban");
        blocked.result=null;
        blocked.Sync(7,true,pool);
        if(blocked.current.wins.Sum()!=28 || blocked.current.players.Length!=8) throw new Exception("NPC");
        var paid=new League{seed=7};
        paid.Sync(1,false,pool);
        if(!paid.current.PlaceBet(1,2,50,1000) || !paid.SettleWithPlayer(pool,legal,true,out _) ||
           paid.outstanding!=(paid.result.order[0]==2 ? 50*Week.Odds : 0)) throw new Exception("bet");
        paid.current.feePaid=true;
        paid.ConvertPrepayment(7);
        if(paid.refundDue!=0) throw new Exception("finished refund");
        Console.WriteLine("PASS: 36 match replay x5, banned deck rejected, NPC 28, single settlement, bet, historical fee");
        if(new DeckCheck(new[]{"dstcg_038","dstcg_050","dstcg_435"},pool,new League()).Duplicates.Length!=3)
            throw new Exception("alternate names");
        for(int r=1;r<=9;r++)
        {
            var l=new League{seed=644};
            l.Sync(7,false,pool);
            l.current.feePaid=true;
            l.ConvertPrepayment(7);
            if(l.refundDue!=500 || l.current.feePaid) throw new Exception("refund");
            l.refundDue=0;
            l.ConvertPrepayment(7);
            if(l.refundDue!=0) throw new Exception("repeat refund");
            var a=TournamentAward.Create(1,r);
            l.awards.Add(a);
            int money=0,given=0;
            bool Give(string key)
            {
                if(key!=(r<=3?"deep_space_tcg.foil_token":"deep_space_tcg.booster")) throw new Exception(key);
                given++;
                return true;
            }
            a.Deliver(int.MaxValue,_=>throw new Exception(),_=>false,()=>{});
            a.Deliver(0,v=>money+=v,k=>given<2 && Give(k),()=>{});
            l=Newtonsoft.Json.JsonConvert.DeserializeObject<League>(Newtonsoft.Json.JsonConvert.SerializeObject(l));
            l.Sync(8,false,pool);
            for(int i=0;i<3;i++) l.awards.Single().Deliver(money,v=>money+=v,Give,()=>{});
            if(money!=new[]{0,3000,2000,1000,900,600,600,400,400,300}[r] || given!=new[]{0,3,2,1,9,6,6,4,4,3}[r]) throw new Exception("award");
            var old=new PrizeNotice{rank=r};
            int cash=0;
            old.Claim(0,v=>cash+=v);
            old.Claim(0,v=>cash+=v);
            if(cash!=new[]{0,5000,3000,1000,500,500,500,200,100,100}[r]) throw new Exception("legacy");
        }
        Console.WriteLine("PASS: awards 1..9, overflow, partial, reload, rollover, retry, legacy payouts, refund");
        if(dll.GetType("DeepSpaceTCG.DeckCaseInput")!=null || dll.GetType("DeepSpaceTCG.DeckClicks")!=null)
            throw new Exception("custom click component");
        Console.WriteLine("PASS: Sunday gate, match records, alternate names");
    }
    var greetings=new DialogueBook();
    for(int n=0;n<1000;n++)
    {
        var stack=new StoreClientManager().GetClientStack();
        var landlord=new StoreClient{identifier="landlord"};
        var story=new StoreClient{identifier="story"};
        stack.Add(story);
        stack.Add(landlord);
        for(int i=0;i<n%7+1;i++) stack.Add(new StoreClient{identifier=i==0?"deep_space_tcg.showcase.Fan":"deep_space_tcg.visit."+((Role)(i%6))});
        Entry.ProtectRent(stack,false);
        Entry.ProtectRent(stack,false);
        if(stack.Last()!=landlord || stack.First()!=story || !Entry.HasCardGuest(stack) || stack.Count!=3+n%7)
            throw new Exception("Sunday tail");
        stack.Remove(landlord);
        Entry.ProtectRent(stack,true);
        if(stack.Count!=1 || stack.Single()!=story) throw new Exception("post-rent guard");
    }
    Console.WriteLine("PASS: 1000 Sunday queue simulations + post-rent cleanup");
    foreach(bool skipped in new[]{false,true})
    {
        var manager=new StoreClientManager();
        var queue=manager.GetClientStack();
        var original=skipped?null:new StoreClient{identifier="mentor"};
        var merchant=new StoreClient{identifier="deep_space_tcg.visit.Merchant"};
        var visitor=new StoreClient{identifier=Entry.MentorId};
        var native=new StoreClient{identifier="other"};
        queue.Add(native);
        if(!skipped)queue.Add(original);
        queue.Add(merchant);
        queue.Add(visitor);
        Entry.OrderOpeningQueue(queue,skipped);
        Entry.OrderOpeningQueue(queue,skipped);
        if(!queue.SequenceEqual(skipped?new[]{visitor,merchant,native}:new[]{original,visitor,merchant,native}))throw new Exception("intro ordering");
        Console.WriteLine("PASS: skip="+skipped+" "+string.Join(" > ",queue.Select(c=>c.identifier)));
    }
    int completed=0;
    var first=Entry.MentorLines(greetings,(node,line)=>node.plainText=line,()=>completed++);
    var fallback=new DialogueBook();
    var secondLine=first.nextDialogue;
    var third=secondLine.nextDialogue;
    if(first.plainText!=fallback.mentor_tcg_1 || secondLine.plainText!=fallback.mentor_tcg_2 ||
       third.plainText!=fallback.mentor_tcg_3 || third.nextDialogue!=null)throw new Exception("dialogue");
    first.ExecuteEndAction();secondLine.ExecuteEndAction();
    if(completed!=0)throw new Exception("too early");
    third.ExecuteEndAction();third.ExecuteEndAction();
    if(completed!=1)throw new Exception("dialogue replay");
    Console.WriteLine("PASS: three native dialogue nodes, end action once");
    var newcomer=new Visit{role=Role.Citizen};
    const string opening="老板，有什么好卡卖吗，我预算是 274。";
    if(newcomer.DisplayName("星际客")!="刚入坑的萌新" ||
       greetings.FormatBuyer(274,Role.Citizen,null)!=opening ||
       new DialogueBook().FormatBuyer(274,Role.Citizen,null)!=opening)
        throw new Exception("newcomer name or greeting");
    foreach(var role in new[]{Role.Citizen,Role.Fan,Role.Fighter,Role.Collector})
    {
        string line=greetings.FormatBuyer(274,role,"皮卡丘");
        if(role==Role.Collector)
        {
            if(line!="我只收集R及以上的稀有卡，如果你这里有禁卡我也愿意高价收。" ||
               line!=fallback.FormatBuyer(274,role,null) || greetings.duelist_greeting!=fallback.duelist_greeting ||
               greetings.duelist_greeting!="我刚偷...呃，捡了几张卡，想看看吗？") throw new Exception("greetings");
            continue;
        }
        if(line.Split("274").Length!=2 || line.Contains("{") || role==Role.Fan && !line.Contains("皮卡丘"))
            throw new Exception("budget substitution "+role);
    }
    Console.WriteLine("PASS: newcomer standalone name, exact greeting, collector and seller greetings");
    if(new Visit{role=Role.Fan}.DisplayName("星际客")!="卡牌情怀党" ||
       greetings.buyer_fan!=new DialogueBook().buyer_fan || !greetings.buyer_fan.Contains("我愿意加钱") ||
       greetings.buyer_fan.Contains("四成")) throw new Exception("fan dialogue");
    CheckBinder(pool);
    var entry = new Entry();
    var directory = new ModItemDirectory();
    // In Unity this lifecycle method initializes the directory automatically.
    typeof(Directory<GameItem>).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
        .Invoke(directory, null);
    var buyer = new StoreClient();
    buyer.clientBuyingTagList.Add("ALL_TYPE");
    var specialist = new StoreClient();
    specialist.clientBuyingTagList.Add(Entry.Category);
    var picky = new StoreClient { clientIntent = StoreClient.ClientIntent.BUY };
    picky.willAcceptItem = _ => false;
    var preference = picky.willAcceptItem;
    PackPreference.Postfix(picky, ref preference);
    var catalog = pool.Cards.ToDictionary(c => Market.Prefix + c.Id);
    catalog.Add(Market.Pack, null);
    int serial = 100;
    foreach (var (key, card) in catalog)
    {
        directory.Add(key, () => entry.Configure(new Model(key) { uniqueId = ++serial }, card));
        var item = DirectoryMaster.Item(key, true);
        bool accepts = false;
        bool runOriginal = PackAcceptance.Prefix(picky, item, ref accepts);
        if (runOriginal != (card != null) || accepts != (card == null) || preference(item) != (card == null))
            throw new Exception("Pack exception " + key);
        if (card == null) item.SetValue(143); // Simulate a v0.2.0 floating quote.
        bool luxury=card!=null && CardPool.Rank(card)>=5;
        if(item.IsGameItemType(TypeHelper.LUXURY_ITEM)!=luxury ||
            CardTooltip.BuildRichText(card,Status.Normal,123).Contains("[奢侈品]")!=luxury)
            throw new Exception("luxury "+key);
        var nodes = SaveManager.EncodeNodes(item);
        // Localization requires Unity's scene. Only exercise identity, price, tags and ownership here.
        nodes[0].name = nodes[0].shortDescription = "";
        var restored = SaveManager.DecodeNodes(nodes);
        if (restored.GetTagReadonly("deep_space_tcg.price").GetInt() != (card == null ? 100 : item.unitValue) ||
            restored.GetTagReadonly("deep_space_tcg.day").GetInt() != StoreStation.GetDayCounter())
            throw new Exception("Missing saved price " + key);
        // Card onLoaded creates a Unity texture. In this headless process test the decoded model only.
        if(card==null) restored.onLoaded(restored);
        var expected = card == null ? 100 : item.unitValue;
        if(restored.modifiedShape.width!=2 || restored.modifiedShape.height!=3) throw new Exception("Pack shape");
        if (restored.identifier != key || restored.unitValue != expected || (card==null && restored.name != item.name) ||
            restored.GetBaseValue() != expected || restored.unitValue <= 0 ||
            restored.GetTagReadonly("deep_space_tcg.price").GetInt() != expected ||
            !restored.IsGameItemType(Entry.Category) || !GeneralHelper.IsItemOwned(restored) ||
            !buyer.IsClientBuyingThisItem(restored) || !specialist.IsClientBuyingThisItem(restored) ||
            restored.onActivateSlotItemFunc == null)
            throw new Exception(key);
    }
    Entry.Active = entry;
    T Field<T>(string name) => (T)typeof(Entry).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(entry);
    var league = Field<League>("league");
    var profiles = Field<Dictionary<StoreClient, Visit>>("profiles");
    var items = Field<Dictionary<string,Card>>("catalog");
    foreach (var pair in catalog) items.Add(pair.Key, pair.Value);
    league.seed = 123;
    league.Sync(7, true, pool);
    // Production page uses only two photos and the current tournament data.
    typeof(Entry).GetField("pool", BindingFlags.Instance|BindingFlags.NonPublic).SetValue(entry,pool);
    var previous=league.result;
    bool headline=false;
    for(int seed=1;seed<=100 && !headline;seed++)
    {
        var trial=new League{seed=seed};
        trial.Sync(7,false,pool);
        if(!trial.SettleWithPlayer(pool,pool.Decks[0].core_cards,true,out int rank) || rank!=1) continue;
        league.result=trial.result;
        headline=entry.BuildNewspaperPage3Blocks()[0].body.Contains(league.result.players[8].name) &&
            league.result.banned.Length==2 && league.result.hot.Length==10 && league.result.cold.Length==10;
        Console.WriteLine("PLAYER HEADLINE seed="+seed+" "+entry.BuildNewspaperPage3Blocks()[0].body);
    }
    if(!headline) throw new Exception("player headline");
    league.result=previous;
    var news=entry.BuildNewspaperPage3Blocks();
    if(league.result.hot.Length!=10 || league.result.cold.Length!=10 ||
        league.result.hot.Any(key=>!CardTooltip.BuildRichText(pool.Find(key),league.StatusOf(pool.Find(key),pool),100).Contains("冠军卡")) ||
        league.result.cold.Any(key=>!CardTooltip.BuildRichText(pool.Find(key),league.StatusOf(pool.Find(key),pool),100).Contains("冷门卡")))
        throw new Exception("weekly tooltip counts");
    var winner=league.result.players[league.result.order[0]].name;
    if(news.Length!=3 || news[0].body!=$"恭喜{winner}选手夺得冠军。" ||
       news[0].texPath!="Data/NewspaperImages/news_champion.png" || news[2].texPath!="Data/NewspaperImages/news_market.png" ||
       !news[2].body.StartsWith(winner+"选手的主力卡成为热门卡，价格大涨；") ||
       news[1].texPath!=null || news[1].title!="禁卡公告" ||
       league.result.banned.Any(id=>!news[1].body.Contains(pool.Find(id).Name)))
        throw new Exception("newspaper article mapping");
    foreach(string n in new[]{"一","二"})
        if(TcgNewspaperPager.ThreePages($"第{n}版 | 共二版")!=$"第{n}版 | 共三版")
            throw new Exception("newspaper folio");
    Console.WriteLine("PASS: newspaper winner, two images, ban list, both native page totals");
    league.result.banned = new[] {"dstcg_001", "dstcg_041"};
    var banned = DirectoryMaster.Item(Market.Prefix + "dstcg_001", true);
    var expensive = DirectoryMaster.Item(Market.Prefix + "dstcg_050", true);
    var pack = DirectoryMaster.Item(Market.Pack, true);
    var common = DirectoryMaster.Item(Market.Prefix + "dstcg_003", true);
    if (Entry.Decision(picky, banned) != false || banned.unitValue != pool.Find("dstcg_001").BasePrice ||
        banned.GetTagReadonly("deep_space_tcg.price").GetInt() != banned.unitValue*2)
        throw new Exception("Vanilla ban");
    foreach (var role in new[] {Role.Citizen, Role.Fighter, Role.Fan, Role.Collector})
    {
        var visit = Visit.Create(role, pool, new Random(8));
        Entry.ConfigureBuyer(picky, visit);
        profiles[picky] = visit;
        // TypeHelper's static initializer needs Unity ColorUtility even in headless mode.
        var types=new List<string>{TypeHelper.LUXURY_ITEM};
        var added=CardInterests.IncludeCardType(picky,types);
        try
        {
            var visible=picky.clientBuyingTagList.Where(types.Contains).ToArray();
            if(!visible.SequenceEqual(new[]{Entry.Category}))
                throw new Exception("interests "+role);
        }
        finally { CardInterests.Finalizer(added); }
        if(types.Contains(Entry.Category)) throw new Exception("type leak");
        if(role==Role.Collector)
        {
            foreach(var card in pool.Cards)
            {
                var sample=DirectoryMaster.Item(Market.Prefix+card.Id,true);
                sample.SetValue(card.BasePrice);
                bool yes=league.StatusOf(card,pool)==Status.Banned || CardPool.Rank(card)>=2;
                if(Entry.Decision(picky,sample)!=yes || preference(sample)!=yes) throw new Exception("R gate "+card.Id);
            }
            picky.SetClientBudget(2000);
            var snorlax=DirectoryMaster.Item(Market.Prefix+"dstcg_344",true);
            if(!picky.useClientBudget || Entry.Decision(picky,snorlax)!=true || snorlax.IsGameItemType(TypeHelper.LUXURY_ITEM))
                throw new Exception("interest must not depend on 2000 budget");
            picky.SetClientBudget(visit.budget);
            var priorBans=league.result.banned;
            var lows=pool.Cards.Where(c=>CardPool.Rank(c)<2).GroupBy(c=>c.Rarity).Select(g=>g.First().Id).ToArray();
            foreach(bool ban66 in new[]{false,true}){
                league.result.banned=ban66?lows:Array.Empty<string>();
                foreach(var id66 in lows){
                    var low66=DirectoryMaster.Item(Market.Prefix+id66,true);
                    if(Entry.Decision(picky,low66)!=ban66 || preference(low66)!=ban66) throw new Exception("low gate "+id66);
                }
            }
            league.result.banned=priorBans;
            Console.WriteLine("531 collector checks + C/U regular & banned OK");
            Console.WriteLine("PASS: collector interest for 531 real prices; AR 344 accepted at budget 2000; luxury SR+ only");
        }
        if (picky.GetBudget() != visit.budget || Entry.Decision(picky, pack) != (role!=Role.Collector) ||
            Entry.Decision(picky, common) != (role!=Role.Collector) || Entry.Decision(picky, expensive) != (league.StatusOf(pool.Find("dstcg_050"),pool)!=Status.Banned || role==Role.Collector) ||
            Entry.Decision(picky, banned) != (role==Role.Collector) ||
            preference(banned)!=(role==Role.Collector)) throw new Exception(role.ToString());
    }
    var favorite=DirectoryMaster.Item(Market.Prefix+"dstcg_013",true);
    var other=DirectoryMaster.Item(Market.Prefix+"dstcg_003",true);
    var fan=new Visit{role=Role.Fan,favorite="皮卡丘"};
    var stages=typeof(GameItem).GetMethod("AccumulateFeatureStages",BindingFlags.NonPublic|BindingFlags.Instance);
    var compose=typeof(GameItem).GetMethod("ComposeStagedValue",BindingFlags.NonPublic|BindingFlags.Static);
    var section=typeof(NegociationUIManager).GetMethod("AddFeatureSection",BindingFlags.NonPublic|BindingFlags.Static);
    foreach(var cardId613 in new[]{"dstcg_002","dstcg_038","dstcg_344","dstcg_041","dstcg_046","dstcg_050"})
    foreach(var status613 in new[]{Status.Normal,Status.Banned})
    foreach(bool withTip in new[]{true,false})
    {
        if(cardId613=="dstcg_002" && status613==Status.Normal) continue;
        long input613=status613==Status.Banned?24L:100L;
        var saleItem=DirectoryMaster.Item(Market.Prefix+cardId613,true);
        var collector613=new Visit{role=Role.Collector};
        int rate=collector613.OfferPercent(catalog[saleItem.identifier],status613);
        if(withTip)saleItem.AddItemFeature(new ItemFeature(ItemFeature.FeatureType.ClientTemporary)
            {identifier="tip",valueStage=ItemFeature.ValueStage.Market}
            .SetPublicDisplay("小费").SetPreExposedValueMod(15,true));
        var detail=new List<(string,List<ItemFeature>)>();
        section.Invoke(null,new object[]{saleItem,ItemFeature.ValueStage.Market,"市场与商人",detail});
        FanSettlement.AppendPremium("市场与商人",detail,0,status613);
        FanSettlement.AppendPremium("市场与商人",detail,20,null);
        if(detail.Count!=(withTip?1:0)) throw new Exception("unrelated premium");
        FanSettlement.AppendPremium("市场与商人",detail,rate-100,status613);
        FanSettlement.AppendPremium("市场与商人",detail,rate-100,status613);
        string shown=string.Join("|",detail.Single().Item2.Select(f=>f.GetPublicDisplay()));
        object[] calc={0L,0L,1d,false};
        stages.Invoke(saleItem,calc);
        long net=(long)compose.Invoke(null,new object[]{input613,calc[0],calc[1],calc[2],0,0});
        long actual=Visit.Quote(net,rate);
        Console.WriteLine($"collector premium: {shown}, {input613} -> {net} -> {actual}");
        if(shown!=(withTip?"-小费 (+15%)|":"")+(status613==Status.Banned?"-禁卡溢价 (+100%)":"-收藏加成 (+20%)") ||
           actual!=(status613==Status.Banned?(withTip?56:48):(withTip?138:120)) || saleItem.itemFeatures.Count!=(withTip?1:0))
            throw new Exception("collector breakdown or price");
    }
    long Quote(GameItem item,bool retail,bool match,bool strength=false)
    {
        var retailFeature=new ItemFeature(ItemFeature.FeatureType.ClientTemporary){identifier="retailMarkupBuy",valueStage=ItemFeature.ValueStage.Market}
            .SetPublicDisplay("零售加价").SetPreExposedValueMod(15,true);
        if(retail)item.AddItemFeature(retailFeature);
        var buyer=strength?new Visit{role=Role.Fighter}:fan;
        var bonus=buyer.OfferPercent(catalog[item.identifier],strength?Status.Hot:Status.Normal)>100?FanBonusFeature.Attach(item,strength):null;
        if((bonus!=null)!=match || (match && FanBonusFeature.Attach(item,strength)!=null))throw new Exception("matching or duplicate");
        var rows=new List<(string,List<ItemFeature>)>();
        section.Invoke(null,new object[]{item,ItemFeature.ValueStage.Market,"市场与商人",rows});
        object[] args={0L,0L,1d,false};
        stages.Invoke(item,args);
        FanBonusFeature.Remove(item,bonus);
        if(retail)item.RemoveItemFeature(retailFeature);
        var lines=rows.SelectMany(r=>r.Item2).Select(f=>f.GetPublicDisplay()).ToArray();
        if(lines.Count(l=>l==(strength?"-强度加成 (+40%)":"-情怀加成 (+900%)"))!=(match?1:0) ||
           (retail && lines.First()!="-零售加价 (+15%)") || item.itemFeatures.Count!=0)
            throw new Exception("breakdown "+string.Join("|",lines));
        return (long)compose.Invoke(null,new object[]{strength?300L:100L,args[0],args[1],args[2],0,0});
    }
    if(Quote(other,false,true,true)!=420 || Quote(other,true,true,true)!=465) throw new Exception("fighter quote");
    Console.WriteLine("PASS: strength 300 -> 420, retail -> 465, no leaked modifier");
    if(Quote(favorite,false,true)!=1000 || Quote(favorite,true,true)!=1015 ||
       Quote(favorite,true,true)+Quote(other,true,false)!=1130 || Quote(other,false,false)!=100)
        throw new Exception("market pricing");
    Console.WriteLine("PASS: native interests, native section and pricing 100 -> 1000 / 1015, mixed 1130, no feature leak");
    Entry.Active = null;
    Console.WriteLine($"PASS: {catalog.Count} native save node round trips, prices, 4 buyer budgets and filters");
    directory.Add(Entry.PrizeId,()=>entry.ConfigurePrize(new Model(Entry.PrizeId){uniqueId=++serial}));
    var slip=DirectoryMaster.Item(Entry.PrizeId,true);
    void AssertNotice(GameItem notice)
    {
        var noticeShape=notice.modifiedShape;
        if(noticeShape.width!=2 || noticeShape.height!=1 || noticeShape.Get(0,0)!=1 ||
            noticeShape.Get(1,0)!=1)throw new Exception("notice size");
    }
    AssertNotice(slip);
    slip.SetShape(new GridShapeBuilder(2,3).SetDataFill(1).Build());
    slip.ModifyTag(Entry.PrizeWeek,t=>t.Enable().SetInt(7),false);
    var nodes66=SaveManager.EncodeNodes(slip);
    nodes66[0].name=nodes66[0].shortDescription="";
    var slip66=SaveManager.DecodeNodes(nodes66);
    slip66.onLoaded(slip66);
    AssertNotice(slip66);
    if(slip66.ReadTagInt(Entry.PrizeWeek)!=7 || slip66.onActivateSlotItemFunc==null) throw new Exception("notice load");
    Console.WriteLine("Prize week=7 native save roundtrip OK, new and legacy notice 2x1");
    directory.Add(Entry.BinderId,()=>entry.ConfigureBinder(new Model(Entry.BinderId){uniqueId=++serial}));
    var book=DirectoryMaster.Item(Entry.BinderId,true);
    var savedBook=SaveManager.EncodeNodes(book);
    savedBook[0].name=savedBook[0].shortDescription="";
    var loadedBook=SaveManager.DecodeNodes(savedBook);
    loadedBook.onLoaded(loadedBook);
    Entry.Active=entry;
    typeof(Entry).GetField("pool",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(entry,pool);
    var storage=BinderStorage.Read(loadedBook);
    var binder=storage.Cards;
    league.result=null;
    long estimate=150;
    Entry.BinderEstimate.Postfix(loadedBook,true,ref estimate);
    if(estimate!=150 || loadedBook.GetBaseValue()!=150) throw new Exception("empty price");
    binder.AddStored("dstcg_001",12);
    binder.AddStored("dstcg_050",2);
    storage.Commit();
    Entry.BinderEstimate.Postfix(loadedBook,true,ref estimate);
    if(estimate!=150+12*pool.Find("dstcg_001").BasePrice+2*pool.Find("dstcg_050").BasePrice || loadedBook.GetBaseValue()!=150) throw new Exception("loaded price");
    estimate=150;
    Entry.BinderEstimate.Postfix(loadedBook,false,ref estimate);
    if(estimate!=150) throw new Exception("without children");
    Entry.Active=null;
    Console.WriteLine("PASS: base 150, 12 common + 2 UR at catalog prices, save round trip");
    foreach(var b in new[]{book,loadedBook})
    {
        var shape=b.modifiedShape;
        if(b.identifier!=Entry.BinderId || b.name!="宝可梦卡册" || !b.IsGameItemType(TypeHelper.TOOL) || shape.width!=4 || shape.height!=3 ||
            shape.Get(0,0)!=1 || shape.Get(0,1)!=1 || shape.Get(1,0)!=1 || shape.Get(1,1)!=1 ||
            b.onActivateSlotItemFunc==null || !GeneralHelper.IsItemOwned(b))
            throw new Exception("Binder not restored");
        for(int y=0;y<3;y++) for(int x=0;x<4;x++)
            if(shape.Get(x,y)!=1) throw new Exception("empty cell");
    }
    // Skip Unity scene allocation. Eligibility reads parent identity and inventory locks.
    GameGridInventory Empty() => (GameGridInventory)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(TestGrid));
    if(!Entry.IsUpperVisitor(new StoreClient{clientFaction="FACTION_UPPER_LEVEL",identifier="upperLowerVisitorLuxury"}) ||
        Entry.IsUpperVisitor(new StoreClient{clientFaction="FACTION_UPPER_LEVEL",identifier="other"})) throw new Exception("visitor gate");
    UISettings.current=(UISettings)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(UISettings));
    UISettings.current.gridSize=32;
    GameGridInventory Grid(int w,int h)
    {
        var g=Empty();
        typeof(GameGridInventory).GetField("items",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).SetValue(g,new List<GameItem>());
        typeof(GameGridInventory).GetProperty("inventoryShape").SetValue(g,new GridShapeBuilder(w,h).SetDataFill(0).SetDataOutside(1).Build());
        return g;
    }
    {
        var deck68=Grid(Entry.DeckWidth,Entry.DeckHeight);
        T Bare69<T>() => (T)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(T));
        deck68.mayInventoryAddItemFunc=entry.AcceptDeckCard;
        int updates68=0;
        deck68.onSlotAddItemLateFunc+=(item,src,slot)=>{
            if(!src.childItems.Contains(item)) throw new Exception("callback before add");
            updates68++;
        };
        GameItem Spawn68(string key) => DirectoryMaster.Item(Market.Prefix+key,true);
        var foreign68=Spawn68("dstcg_001");
        ModHelper.SetItemOwnerShip(foreign68,false);
        if(deck68.MayHaveValidInventorySlot(pack) || deck68.MayHaveValidInventorySlot(book) ||
            deck68.MayHaveValidInventorySlot(foreign68)) throw new Exception("deck filter");

        PixelWindow ContainerWindow(GameGridInventory grid)
        {
            var win=Bare69<PixelWindow>();
            typeof(PixelWindow).GetProperty("parentItems").SetValue(win,new List<GameItem>());
            typeof(PixelWindow).GetProperty("childElement").SetValue(win,grid);
            grid.AddParent(win);
            return win;
        }
        typeof(GraphHandler).GetProperty("windowGraphNodeRoots").SetValue(null,new List<GraphNodeWindow>());
        directory.Add(Entry.BoxId,()=>{
            var grid=Grid(10,12);
            return entry.ConfigureBox(new Model(Entry.BoxId){uniqueId=++serial},ContainerWindow(grid),grid);
        });
        var furniture=DirectoryMaster.Item(Entry.BoxId,true);
        var wall610=(GameGridInventory)furniture.contentWindow.child;
        var held610=Spawn68("dstcg_038");
        var binder610=new Album();
        binder610.AddStored("dstcg_038",2);
        if(!ContainerHelper.IsNestableDevice(furniture) || furniture.IsGameItemType(Entry.Category) ||
           !Entry.PlaceOwned(furniture,Grid(3,2)) || !furniture.MayRemove()) throw new Exception("portable");
        var slot610=furniture.TryFindOneValidInventorySlot(held610);
        if(!BinderTransfer.Commit(binder610,pool.Find("dstcg_038"),slot610) ||
            binder610.StoredCount("dstcg_038")!=1 || held610.parentInventory!=wall610)
            throw new Exception("wall drop");
        // GameGridInventory.Expel marks the scene overlay dirty.
        OverlayHandler.current=(OverlayHandler)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(OverlayHandler));
        var physical=Spawn68("dstcg_039");
        if(!Entry.PlaceGift(physical,null,Grid(2,3))) throw new Exception("physical staging");
        var intake=furniture.TryFindOneValidInventorySlot(physical);
        if(intake?.TryAcceptOnce(1)!=1 || physical.parentInventory!=wall610 ||
            furniture.TryFindOneValidInventorySlot(pack)?.numTransfer>0 ||
            furniture.TryFindOneValidInventorySlot(foreign68)?.numTransfer>0)
            throw new Exception("native case transfer");
        Console.WriteLine("PASS: box auto placement from binder x2 -> x1, native container physical transfer + rejects");
        var legacy68=pool.Decks[0].core_cards;
        for(int i68=0;i68<Entry.DeckLimit;i68++)
        {
            var item68=Spawn68(legacy68[i68]);
            var slot68=Entry.RestoreSlot(deck68,item68,i68);
            if(!BinderTransfer.Valid(slot68,item68) || slot68.TryAcceptOnce(1)!=1 || item68.parentInventory!=deck68)
                throw new Exception("native deck restore "+i68);
        }
        if(updates68!=20 || !deck68.childItems.Select(i=>i.identifier).SequenceEqual(legacy68.Select(k=>Market.Prefix+k)) ||
            BinderTransfer.QuickSlot(deck68,Spawn68("dstcg_002"))!=null) throw new Exception("deck capacity or cards");
        foreach(int count in new[]{0,7,20})
        {
            var ids=Entry.ParseLegacy(Newtonsoft.Json.JsonConvert.SerializeObject(legacy68.Take(count)),pool);
            var box=DirectoryMaster.Item(Entry.BoxId,true);
            var g=(GameGridInventory)box.contentWindow.child;
            for(int i=0;i<count;i++)
                if(Entry.RestoreSlot(g,Spawn68(ids[i]),i).TryAcceptOnce(1)!=1) throw new Exception("fill");
            if(Entry.PlaceOwned(box,Grid(1,1),Grid(1,1)) || !Entry.PlaceOwned(box,Grid(1,1),Grid(3,2))) throw new Exception("delivery");
            for(int j=0;j<2;j++)
            {
                var nodes=SaveManager.EncodeNodes(box);
                foreach(var node in nodes) node.name=node.shortDescription="";
                box=SaveManager.DecodeNodes(nodes);
                g=(GameGridInventory)box.contentWindow.child;
                if(nodes.Count!=count+1 || !g.childItems.Select(c=>c.identifier).Order().SequenceEqual(ids.Select(k=>Market.Prefix+k).Order()))
                    throw new Exception("restore "+nodes.Count);
            }
            if(wall610.childItems.Count!=2) throw new Exception("shared");
            Console.WriteLine($"PASS: box {count} saved twice, IDs conserved, both full + fallback");
        }
        foreach(string raw in new[]{"{","null","[null]","[123]","['unknown']"})
        {
            try { Entry.ParseLegacy(raw,pool); }
            catch(Exception) { continue; }
            throw new Exception("bad JSON");
        }
        var out68=Grid(2,3);
        var moved68=deck68.childItems[6];
        int removed68=0;
        deck68.onSlotRemoveItemLateFunc+=(item,src,slot)=>{
            if(src.childItems.Contains(item)) throw new Exception("callback before removal");
            removed68++;
        };
        if(out68.TryFindOneValidInventorySlot(moved68)?.TryAcceptOnce(1)!=1 || moved68.parentInventory!=out68 ||
            removed68!=1 || deck68.childItems.Count!=19) throw new Exception("grid extract");
        var return68=deck68.TryFindOneValidInventorySlot(moved68);
        if(return68==null || return68.TryAcceptOnce(1)!=1 || moved68.parentInventory!=deck68 ||
            updates68!=21 || deck68.childItems.Count!=20) throw new Exception("grid return");
        Console.WriteLine("PASS: native grid 20->19->20 transfer, same entity and late callbacks");
        Console.WriteLine("PASS: native 10x12 grid 20/20 old IDs, 20 add events, reject 21st, pack, book and unowned card");
    }
    // Headless tutorial_page fixture mirrors the atlas-dependent MiscItemDirectory factory.
    directory.Add("tutorial_page",()=>{
        var page=new Model("tutorial_page"){uniqueId=++serial};
        page.SetShape(new GridShapeBuilder(1,1).SetDataFill(1).Build());
        page.SetGameItemType(TypeHelper.DOCUMENT);
        page.EnableTag("IMPORTANT_TAG",false);
        page.EnableTag("TUTORIAL_PAPER_TAG",false);
        IntelHelper.InitTutorialPage(page,"交易","交易正文","——导师");
        return page;
    });
    var page=DirectoryMaster.Item("tutorial_page",true);
    Entry.WriteMentorNote(page,page.ReadTagString("TUTORIAL_PAGE_SIGNATURE"));
    var noteNodes=SaveManager.EncodeNodes(page);
    noteNodes[0].name=noteNodes[0].shortDescription="";
    var restoredPage=SaveManager.DecodeNodes(noteNodes);
    if(restoredPage.identifier!="tutorial_page" || !restoredPage.IsGameItemType(TypeHelper.DOCUMENT) ||
        restoredPage.ReadTagString("TUTORIAL_PAGE_TITLE")!=Entry.NoteTitle ||
        restoredPage.ReadTagString("TUTORIAL_PAGE_BODY")!=Entry.NoteBody ||
        restoredPage.ReadTagString("TUTORIAL_PAGE_SIGNATURE")!="——导师")throw new Exception("native tutorial page tags");
    var manual=Grid(10,10);
    ContainerHelper.AllowOnlyTaggedItem(manual,"TUTORIAL_PAPER_TAG",false,false);
    if(manual.mayInventoryAddItemFunc(book,manual) || !manual.mayInventoryAddItemFunc(restoredPage,manual) ||
       !Entry.PlaceGift(restoredPage,manual,null) || restoredPage.parentInventory!=manual)throw new Exception("manual admission");
    var bagGrid=Grid(4,3);var counter=Grid(4,3);
    var giftFront=Grid(8,4);
    var note=DirectoryMaster.Item("tutorial_page",true);
    var album=DirectoryMaster.Item(Entry.BinderId,true);
    if(!Entry.PlaceGift(album,bagGrid,giftFront) || !Entry.PlaceGift(note,bagGrid,giftFront) ||
        album.parentInventory!=giftFront || note.parentInventory!=giftFront || bagGrid.childItems.Any())
        throw new Exception("mentor gifts must both prefer the negotiation counter");
    if(!Entry.PlaceGift(book,bagGrid,counter) || book.parentInventory!=counter ||
       !Entry.PlaceGift(loadedBook,bagGrid,counter) || loadedBook.parentInventory!=bagGrid ||
       Entry.PlaceGift(DirectoryMaster.Item(Entry.BinderId,true),bagGrid,counter)) throw new Exception("capacity fallback");
    Console.WriteLine("PASS: native tutorial tags round trip, manual filter and grid admission, counter first for both gifts, bag fallback, both full");
    {
        var legacyStore=(EmporiumEntry)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(EmporiumEntry));
        bool HasBook()=>Entry.OwnsBinder(Entry.GiftItems(legacyStore));
        var stack611=new StoreClientManager().GetClientStack();
        int admitted611=0;
        bool claimed611=false;
        void Load611(bool closed=false,bool active=false)
        {
            claimed611=Intro.AlreadyReceived(0,claimed611,HasBook());
            Entry.ReconcileMentorQueue(stack611,28,false,Intro.NeedsVisit(28,false,claimed611,claimed611),
                closed,active,()=>{admitted611++;stack611.Add(new StoreClient{identifier=Entry.MentorId});});
        }
        var rent611=new StoreClient{identifier="landlord"};
        stack611.Add(rent611);
        Load611(); Load611();
        if(admitted611!=1 || stack611.Count!=2 || stack611.First().identifier!=Entry.MentorId ||
            stack611.Last()!=rent611) throw new Exception("legacy Sunday order");
        Load611(active:true); Load611(closed:true);
        if(stack611.Count!=1 || admitted611!=1) throw new Exception("active/rent guard");
        var stash611=typeof(EmporiumEntry).GetProperty("stashHolderElement");
        stash611.SetValue(legacyStore,bagGrid);
        Load611();
        stash611.SetValue(legacyStore,null);
        Load611();
        if(!claimed611 || admitted611!=1 || stack611.Count!=1)throw new Exception("owned then sold");
        foreach(string field611 in new[]{"invElement","frontInvinvElement","backInvinvElement","backInvinvElementCounter","showcaseElement"})
        {
            var prop611=typeof(EmporiumEntry).GetProperty(field611);
            prop611.SetValue(legacyStore,bagGrid);
            if(!HasBook())throw new Exception("missed "+field611);
            prop611.SetValue(legacyStore,null);
        }
        var holder611=new Model("holder");
        var win611=(PixelWindow)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PixelWindow));
        typeof(PixelWindow).GetProperty("childElement").SetValue(win611,bagGrid);
        typeof(GameItem).GetProperty("contentWindow").SetValue(holder611,win611);
        var outer611=Grid(4,3);
        holder611.SetShape(new GridShapeBuilder(1,1).SetDataFill(1).Build());
        if(!Entry.PlaceGift(holder611,null,outer611)) throw new Exception("holder placement");
        typeof(PixelWindow).GetProperty("parentItems").SetValue(win611,new List<GameItem>());
        win611.parentItems.Add(holder611);
        bagGrid.AddParent(win611);
        ModHelper.SetItemOwnerShip(holder611,true);
        stash611.SetValue(legacyStore,outer611);
        if(!HasBook()) throw new Exception("nested binder");
        ModHelper.SetItemOwnerShip(holder611,false);
        if(HasBook()) throw new Exception("visitor container");
        bagGrid.RemoveParent(win611);
        Console.WriteLine("PASS: legacy owned skip, sold skip, missing once, Sunday before landlord, closed, active, nested inventories");
    }
    var store=(EmporiumEntry)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(EmporiumEntry));
    foreach(var (key,move) in new[]{("quick_move_storage",BinderMove.Trade),("quick_move_showcase",BinderMove.Showcase),("trash_item",BinderMove.Trash)})
    {
        var grid=Empty();
        if(ModReflect.Method<Func<UnityEngine.Vector2,GridShape,GridShape>>(grid,"GetGridPosition")==null)
            throw new Exception("native grid mapping unavailable");
        var expectedKey=move switch{BinderMove.Trade=>UnityEngine.KeyCode.LeftAlt,BinderMove.Showcase=>UnityEngine.KeyCode.LeftShift,_=>UnityEngine.KeyCode.Delete};
        if(KeyBindHelper.GetDefault(key)!=expectedKey) throw new Exception("default key "+key);
        typeof(GameGridInventory).GetField("items",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance).SetValue(grid,new List<GameItem>());
        typeof(GameGridInventory).GetProperty("inventoryShape").SetValue(grid,new GridShapeBuilder(2,3).SetDataFill(0).SetDataOutside(1).Build());
        if(BinderTransfer.ReadKeys(k=>k==key)!=move || BinderTransfer.Target(move,store)!=null) throw new Exception("key target "+key);
        if(move!=BinderMove.Trash){
            typeof(EmporiumEntry).GetProperty(move==BinderMove.Trade?"backInvinvElement":"showcaseElement").SetValue(store,grid);
            if(BinderTransfer.Target(move,store)!=grid)throw new Exception("wrong target");
        }
        else {
            var trash=new Model("trashcan");
            var window=(PixelWindow)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(PixelWindow));
            typeof(PixelWindow).GetProperty("childElement").SetValue(window,grid);
            typeof(GameItem).GetProperty("contentWindow").SetValue(trash,window);
            typeof(EmporiumEntry).GetProperty("trashcan").SetValue(store,trash);
            if(BinderTransfer.Target(move,store)!=grid)throw new Exception("wrong trash");
        }
        var card=pool.Find("dstcg_003");
        var held=DirectoryMaster.Item(Market.Prefix+card.Id,true);
        var inventory=new Album();
        inventory.AddStored(card.Id,2);
        grid.overrideLockInsert=true;
        if(BinderTransfer.QuickSlot(grid,held)!=null || BinderTransfer.Commit(inventory,card,null))throw new Exception("locked");
        grid.overrideLockInsert=false;
        var invalid=grid.TryInventorySlot(held,new GridShapeBuilder(held.modifiedShape).SetPosition(1,0).Build(),null);
        if(BinderTransfer.Commit(inventory,card,invalid) || inventory.StoredCount(card.Id)!=2) throw new Exception("outside");
        var slot=BinderTransfer.QuickSlot(grid,held);
        if(slot==null || !BinderTransfer.Commit(inventory,card,slot) || held.parentInventory!=grid ||
            BinderTransfer.Commit(inventory,card,slot)) throw new Exception("move "+key);
        var second=DirectoryMaster.Item(Market.Prefix+card.Id,true);
        var conflict=grid.TryInventorySlot(second,second.modifiedShape,null);
        if(BinderTransfer.Commit(inventory,card,conflict) || BinderTransfer.QuickSlot(grid,second)!=null ||
            inventory.StoredCount(card.Id)!=1) throw new Exception("full "+key);
        Console.WriteLine("PASS: "+key+" -> "+move+" missing, locked, accepted once, full");
    }
    var bag=Empty();
    var front=Empty();
    var parent=typeof(GameItem).GetProperty("parentInventory");
    foreach(var location in new[]{bag,front})
    {
        parent.SetValue(pack,location);
        if(!Entry.EligibleAt(pack,bag,front)) throw new Exception("owned pack unavailable");
        location.overrideLockRemove=true;
        if(Entry.EligibleAt(pack,bag,front)) throw new Exception("locked");
        location.overrideLockRemove=false;
        parent.SetValue(pack,null);
        ModHelper.SetItemOwnerShip(pack,false);
        parent.SetValue(pack,location);
        if(Entry.EligibleAt(pack,bag,front)) throw new Exception("unpaid");
        parent.SetValue(pack,null);
        ModHelper.SetItemOwnerShip(pack,true);
        parent.SetValue(pack,location);
    }
    if(Entry.EligibleAt(pack,bag,bag)) throw new Exception("unrelated inventory");
    Console.WriteLine("PASS: 4x3 album and 2x3 pack, round trip, bag and counter ownership guards");
}

static void CheckBinder(CardPool pool)
{
    void Assert(bool pass,string area){if(!pass)throw new Exception(area);}
    var positions=Enumerable.Range(0,Album.Filter.PageSize).Select(BinderLayout.Pocket).ToArray();
    Assert(positions.Length==18 && positions.Distinct().Count()==18,"count");
    foreach(var q in positions)
        Assert(q.x>=51 && q.x+118<=869 && q.y>=43 && q.y+165<=593 &&
            positions.All(p=>p==q || Math.Abs(p.x-q.x)>=118 || Math.Abs(p.y-q.y)>=165),"sleeves");
    var book=new Album();
    foreach(var c in pool.Cards.Reverse())book.AddStored(c.Id);
    var clone=new Album();
    clone.RestoreStored(book.SaveStored());
    var rows=clone.Snapshot(pool,pool.Cards,new Market(),new League());
    var filter=new Album.Filter{Sort=3};
    Assert(filter.Apply(rows,clone.Sequence)[0].Card.Id==pool.Cards.Last().Id,"order restored");
    for(int g=0;g<=8;g++) for(int s=0;s<4;s++) foreach(bool desc in new[]{true,false})
    {
        filter.Grade=g;filter.Sort=s;filter.Descending=desc;
        var list=filter.Apply(rows,clone.Sequence);
        Assert(list.Length>0 && list.Length==rows.Count(r=>g==0 || CardPool.Rank(r.Card)==g-1),"grade filter");
        int Key(Album.Row r)=>s==1?CardPool.Rank(r.Card):s==2?r.Price:s==3?clone.Sequence(r.Card.Id):int.Parse(r.Card.Id.Split('_')[1]);
        Assert(list.Zip(list.Skip(1),(a,b)=>desc?Key(a)>=Key(b):Key(a)<=Key(b)).All(x=>x),"sort");
    }
    foreach(var (w,h) in new[]{(2,3),(8,6),(18,25)})
    for(int y=0;y<h;y++)for(int x=0;x<w;x++)
    {
        int col=x,row=y;
        var shape=new GridShapeBuilder(2,3).SetPosition(col,row).SetDataFill(1).Build();
        for(int i=0;i<6;i++) Assert(shape.ForwardTransform(i%2,i/2)==(col+i%2,row+i/2),"grid transform");
    }
    var gate=new PackAudio();
    Assert(gate.Pull(.06f,0) && !gate.Pull(-.2f,.05f) && !gate.Pull(0,.11f) && gate.Pull(-.01f,.12f),"audio gate");
    Assert(Enumerable.Range(0,8).Select(PackAudio.Cue).Distinct().Count()==7,"audio groups");
    Console.WriteLine("PASS: 531 mapped, 18 sleeves, 72 filter/sort combinations, 504 shape transforms, audio gate");
}

// Omit Unity rendering and supply IDs because the store scene is absent.
sealed class Model(string id) : GameItem(id, null)
{
    public override void Destroy() {}
    public override void Validate() {}
}


sealed class TestGrid() : GameGridInventory(2,3)
{
    public override void Validate() {}
}
