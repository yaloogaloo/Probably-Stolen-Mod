using System.Reflection;
using DeepSpaceYGO;

var managed = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>()
    .Single(a => a.Key == "GameManagedDir").Value;
AppDomain.CurrentDomain.AssemblyResolve += (_,e) =>
{
    var path = Path.Combine(managed, new AssemblyName(e.Name).Name + ".dll");
    return File.Exists(path) ? Assembly.LoadFrom(path) : null;
};
if(args.Contains("--per-item"))
{
    PerItemTests.Run();
    return;
}
if(args.Contains("--kaiba-upper"))
{
    KaibaUpperTests.Run();
    return;
}
if(args.Contains("--yugi"))
{
    YugiTests.Run();
    return;
}
Run();

static void Run()
{
    var root = Path.GetFullPath("package/deep_space_ygo");
    if(!CardImages.HasImageHeader(File.ReadAllBytes(Path.Combine(root,"Textures","card_back.png"))))
        throw new Exception("missing packaged card back");
    foreach(string clip in new[]{"zip","flip","rise","bloom","gold_shake","chime"})
        if(new FileInfo(Path.Combine(root,"Sounds",clip+".wav")).Length<=44) throw new Exception(clip);
    var xml = System.Xml.Linq.XDocument.Load(Path.Combine(root, "manifest.xml")).Root;
    var manifest = new ModManifest { ID = xml.Element("ID").Value, Name = xml.Element("Name").Value };
    if (manifest.ID != "deep_space_ygo" || ModHelper.GetModFolder(manifest.ID) != null)
        throw new Exception("Expected the pre-registration state");
    // Exercise the packaged DLL in the same order as LoadModDll, before publishing its folder.
    var dll = Assembly.LoadFrom(Path.Combine(root, xml.Element("Assemblies").Element("Assembly").Value));
    var mod = (IMod)Activator.CreateInstance(dll.GetType("DeepSpaceYGO.Entry", true));
    var gate=dll.GetType("DeepSpaceYGO.Entry+OpeningTooltipGate",true);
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
    string Read(string name) => File.ReadAllText("package/deep_space_ygo/Data/" + name + ".csv");
    var pool = new CardPool(Read("cards"), Read("slots"));
    if(Environment.GetCommandLineArgs().Contains("--lucky"))
    {
        RunLuckyNative(pool);
        return;
    }
    if(pool.ReadNames(File.ReadAllText(Path.Combine(root,"card_download_map_zh.csv")))!=pool.Count) throw new Exception("Chinese catalog");
    pool.SetDecks(new DeckList{decks=ReserveDecks.Create()});
    pool.SetDecks(DeckList.Parse(File.ReadAllText(Path.Combine(root,"Data/decks.json"))));
    {
        if(Entry.FavorDescription!="解锁决斗大赛报名资格，每周交一笔报名费，就可以带着自己的卡组参加比赛")
            throw new Exception("favor description");
        var statusLeague=new League{current=new Week()};
        string State(string[] ids,bool closed=false)=>Entry.DeckStatus(ids,pool,statusLeague,closed).text;
        if(State(Array.Empty<string>())!="卡牌：0/20 · 未缴费") throw new Exception("wall count");
        statusLeague.current.feePaid=true;
        if(!State(new[]{"ygo_001","ygo_001","ygo_001"}).Contains("同名违规") ||
           !State(pool.Decks[0].core_cards,true).Contains("已就绪") ||
           State(pool.Decks[0].core_cards).Contains("已就绪")) throw new Exception("wall status");
        if(dll.GetType("DeepSpaceYGO.DeckCaseInput")!=null || dll.GetType("DeepSpaceYGO.DeckClicks")!=null)
            throw new Exception("custom click component");
        Console.WriteLine("PASS: favor exact, native deck status, no wall input component");
    }
    var greetings=Newtonsoft.Json.JsonConvert.DeserializeObject<DialogueBook>(File.ReadAllText(Path.Combine(root,"Data/dialogues_zh.json")));
    for(int n=0;n<1000;n++)
    {
        var stack=new StoreClientManager().GetClientStack();
        var landlord=new StoreClient{identifier="landlord"};
        var story=new StoreClient{identifier="story"};
        stack.Add(story);
        stack.Add(landlord);
        for(int i=0;i<n%7+1;i++) stack.Add(new StoreClient{identifier=i==0?"deep_space_ygo.showcase.Fan":"deep_space_ygo.visit."+((Role)(i%6))});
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
        var merchant=new StoreClient{identifier="deep_space_ygo.visit.Merchant"};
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
    if(first.plainText!=fallback.mentor_ygo_1 || secondLine.plainText!=fallback.mentor_ygo_2 ||
       third.plainText!=fallback.mentor_ygo_3 || third.nextDialogue!=null)throw new Exception("dialogue");
    first.ExecuteEndAction();secondLine.ExecuteEndAction();
    if(completed!=0)throw new Exception("too early");
    third.ExecuteEndAction();third.ExecuteEndAction();
    if(completed!=1)throw new Exception("dialogue replay");
    Console.WriteLine("PASS: three native dialogue nodes, end action once");
    var newcomer=new Visit{role=Role.Citizen};
    const string opening="老板，我有{budget}，你这里都有什么卡啊，拿出来看一看。";
    const string openingRendered="老板，我有274，你这里都有什么卡啊，拿出来看一看。";
    if(newcomer.DisplayName("星际客")!="九十九游马" ||
       greetings.FormatBuyer(274,Role.Citizen,null)!=openingRendered ||
       new DialogueBook().FormatBuyer(274,Role.Citizen,null)!=openingRendered)
        throw new Exception("newcomer name or greeting");
    Console.WriteLine("YUMA_GREETING "+greetings.FormatBuyer(274,Role.Citizen,null));
    foreach(var role in new[]{Role.Citizen,Role.Fan,Role.Fighter,Role.Collector})
    {
        string line=greetings.FormatBuyer(274,role,"皮卡丘");
        if(role==Role.Citizen)
        {
            if(line!=openingRendered || line.Split("274").Length!=2 || line.Contains("{"))
                throw new Exception("citizen greeting");
            continue;
        }
        if(role==Role.Collector)
        {
            if(line!="我只收集银字及以上的稀有卡，如果你这里有禁卡我也愿意高价收。" ||
               line!=fallback.FormatBuyer(274,role,null) || greetings.duelist_greeting!=fallback.duelist_greeting ||
               greetings.duelist_greeting!="我刚…呃，捡了几张决斗卡，想看看吗？") throw new Exception("greetings");
            continue;
        }
        if(line.Split("274").Length!=2 || line.Contains("{") || role==Role.Fan && !line.Contains("皮卡丘"))
            throw new Exception("budget substitution "+role);
    }
    Console.WriteLine("PASS: newcomer standalone name, exact greeting, collector and seller greetings");
    const string yugiOpening="我有{budget}，你这里都有什么卡，如果是黑魔导系列我愿意加钱。";
    if(Visit.Title(Role.Yugi)!="武藤游戏" ||
       greetings.FormatBuyer(274,Role.Yugi,null)!="我有274，你这里都有什么卡，如果是黑魔导系列我愿意加钱。" ||
       new DialogueBook().FormatBuyer(274,Role.Yugi,null)!="我有274，你这里都有什么卡，如果是黑魔导系列我愿意加钱。" ||
       greetings.buyer_yugi!=yugiOpening ||
       greetings.buyer_citizen!=opening)
        throw new Exception("yugi name or greeting");
    Console.WriteLine("YUGI_GREETING "+greetings.FormatBuyer(274,Role.Yugi,null));
    Console.WriteLine("PASS: yugi name, budget placeholder 274, yuma budget greeting");
    if(new Visit{role=Role.Fan}.DisplayName("星际客")!="卡牌情怀党" ||
       greetings.buyer_fan!=new DialogueBook().buyer_fan || !greetings.buyer_fan.Contains("六倍价钱") ||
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
        if (restored.GetTagReadonly("deep_space_ygo.price").GetInt() != (card == null ? 100 : item.unitValue) ||
            restored.GetTagReadonly("deep_space_ygo.day").GetInt() != StoreStation.GetDayCounter())
            throw new Exception("Missing saved price " + key);
        // Card onLoaded creates a Unity texture. In this headless process test the decoded model only.
        if(card==null) restored.onLoaded(restored);
        var expected = card == null ? 100 : item.unitValue;
        if(restored.modifiedShape.width!=2 || restored.modifiedShape.height!=3) throw new Exception("Pack shape");
        if (restored.identifier != key || restored.unitValue != expected || (card==null && restored.name != item.name) ||
            restored.GetBaseValue() != expected || restored.unitValue <= 0 ||
            restored.GetTagReadonly("deep_space_ygo.price").GetInt() != expected ||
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
    var news=entry.BuildNewspaperPage3Blocks();
    if(league.result.hot.Length!=10 || league.result.cold.Length!=10 ||
        league.result.hot.Any(key=>!CardTooltip.BuildRichText(pool.Find(key),league.StatusOf(pool.Find(key),pool),100).Contains("冠军卡")) ||
        league.result.cold.Any(key=>!CardTooltip.BuildRichText(pool.Find(key),league.StatusOf(pool.Find(key),pool),100).Contains("冷门卡")))
        throw new Exception("weekly tooltip counts");
    var winner=league.result.players[league.result.order[0]].name;
    if(news.Length!=3 || news[0].body!=$"恭喜{winner}选手夺得冠军。" ||
       news[0].texPath!="Textures/news_champion.png" || news[2].texPath!="Textures/news_market.png" ||
       !news[2].body.StartsWith(winner+"选手的主力卡成为热门卡，价格大涨；") ||
       news[1].texPath!=null || news[1].title!="禁卡公告" ||
       league.result.banned.Any(id=>!news[1].body.Contains(pool.Find(id).Name)))
        throw new Exception("newspaper article mapping");
    foreach(string n in new[]{"一","二"})
        if(TcgNewspaperPager.ThreePages($"第{n}版 | 共二版")!=$"第{n}版 | 共三版")
            throw new Exception("newspaper folio");
    Console.WriteLine("PASS: newspaper winner, two images, ban list, both native page totals");
    league.result.banned = new[] {"ygo_001", "ygo_041"};
    var banned = DirectoryMaster.Item(Market.Prefix + "ygo_001", true);
    var expensive = DirectoryMaster.Item(Market.Prefix + "ygo_050", true);
    var pack = DirectoryMaster.Item(Market.Pack, true);
    var common = DirectoryMaster.Item(Market.Prefix + "ygo_003", true);
    if (Entry.Decision(picky, banned) != false || banned.unitValue != pool.Find("ygo_001").BasePrice*2)
        throw new Exception("Vanilla ban");
    foreach (var role in new[] {Role.Citizen, Role.Fighter, Role.Fan, Role.Collector, Role.Yugi})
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
                bool yes=league.StatusOf(card,pool)==Status.Banned || CardPool.Rank(card)>=3;
                if(Entry.Decision(picky,sample)!=yes || preference(sample)!=yes) throw new Exception("RR gate "+card.Id);
            }
            picky.SetClientBudget(2000);
            var snorlax=DirectoryMaster.Item(Market.Prefix+"ygo_344",true);
            if(!picky.useClientBudget || Entry.Decision(picky,snorlax)!=true || snorlax.IsGameItemType(TypeHelper.LUXURY_ITEM))
                throw new Exception("interest must not depend on 2000 budget");
            picky.SetClientBudget(visit.budget);
            var priorBans=league.result.banned;
            var lows=pool.Cards.Where(c=>CardPool.Rank(c)<3).GroupBy(c=>c.Rarity).Select(g=>g.First().Id).ToArray();
            foreach(bool ban66 in new[]{false,true}){
                league.result.banned=ban66?lows:Array.Empty<string>();
                foreach(var id66 in lows){
                    var low66=DirectoryMaster.Item(Market.Prefix+id66,true);
                    if(Entry.Decision(picky,low66)!=ban66 || preference(low66)!=ban66) throw new Exception("low gate "+id66);
                }
            }
            league.result.banned=priorBans;
            Console.WriteLine("531 collector checks + C/U/R regular & banned OK");
            Console.WriteLine("PASS: collector interest for 531 real prices; AR 344 accepted at budget 2000; luxury SR+ only");
        }
        bool exclusive = role==Role.Collector || role==Role.Yugi;
        if (picky.GetBudget() != visit.budget || Entry.Decision(picky, pack) != !exclusive ||
            Entry.Decision(picky, common) != (role!=Role.Collector) || Entry.Decision(picky, expensive) != true ||
            Entry.Decision(picky, banned) != (role==Role.Collector) ||
            preference(banned)!=(role==Role.Collector)) throw new Exception(role.ToString());
    }
    var favorite=DirectoryMaster.Item(Market.Prefix+"ygo_013",true);
    var other=DirectoryMaster.Item(Market.Prefix+"ygo_003",true);
    var fan=new Visit{role=Role.Fan,favorite="皮卡丘"};
    var stages=typeof(GameItem).GetMethod("AccumulateFeatureStages",BindingFlags.NonPublic|BindingFlags.Instance);
    var compose=typeof(GameItem).GetMethod("ComposeStagedValue",BindingFlags.NonPublic|BindingFlags.Static);
    var section=typeof(NegociationUIManager).GetMethod("AddFeatureSection",BindingFlags.NonPublic|BindingFlags.Static);
    foreach(var cardId613 in new[]{"ygo_002","ygo_038","ygo_344","ygo_041","ygo_046","ygo_050"})
    foreach(var status613 in new[]{Status.Normal,Status.Banned})
    foreach(bool withTip in new[]{true,false})
    {
        if(cardId613=="ygo_002" && status613==Status.Normal) continue;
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
        var bonus=buyer.OfferPercent(catalog[item.identifier],strength?Status.Hot:Status.Normal)>100?FanBonusFeature.Attach(item,buyer.role):null;
        if((bonus!=null)!=match || (match && FanBonusFeature.Attach(item,buyer.role)!=null))throw new Exception("matching or duplicate");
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
    directory.Add(Market.LuckyCard,()=>entry.ConfigureLuckyCard(new Model(Market.LuckyCard){uniqueId=++serial}));
    var book=DirectoryMaster.Item(Entry.BinderId,true);
    var savedBook=SaveManager.EncodeNodes(book);
    savedBook[0].name=savedBook[0].shortDescription="";
    var loadedBook=SaveManager.DecodeNodes(savedBook);
    loadedBook.onLoaded(loadedBook);
    Entry.Active=entry;
    typeof(Entry).GetField("pool",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(entry,pool);
    league.result=null;
    long estimate=150;
    Entry.BinderEstimate.Postfix(loadedBook,true,ref estimate);
    if(estimate!=150 || loadedBook.GetBaseValue()!=150) throw new Exception("empty price");
    var storedBook=BinderStorage.Read(loadedBook);
    storedBook.Cards.AddStored("ygo_001",12);
    storedBook.Cards.AddStored("ygo_050",2);
    if(!storedBook.Commit()) throw new Exception("book write");
    Entry.BinderEstimate.Postfix(loadedBook,true,ref estimate);
    if(estimate!=2000294 || loadedBook.GetBaseValue()!=150) throw new Exception("loaded price");
    estimate=150;
    Entry.BinderEstimate.Postfix(loadedBook,false,ref estimate);
    if(estimate!=150) throw new Exception("without children");
    Entry.Active=null;
    Console.WriteLine("PASS: base 150, 12x12+2x1000000 = 2000144, estimated 2000294, save round trip");
    foreach(var b in new[]{book,loadedBook})
    {
        var shape=b.modifiedShape;
        if(b.identifier!=Entry.BinderId || b.name!="游戏王卡册" || !b.IsGameItemType(TypeHelper.TOOL) || shape.width!=4 || shape.height!=3 ||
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
        // Native storage discovery must still return the grid through the two presentation rows.
        T Bare69<T>() => (T)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(T));
        var window69=Bare69<PixelWindow>();
        var stack69=Bare69<MachineryStack>();
        typeof(MachineryStack).GetField("children",BindingFlags.Instance|BindingFlags.NonPublic)
            .SetValue(stack69,new List<PixelElement>{Bare69<MachineryText>(),deck68,Bare69<MachineryText>()});
        typeof(PixelWindow).GetProperty("childElement").SetValue(window69,stack69);
        if(window69.child!=deck68) throw new Exception("native storage unreachable through deck rows");
        int Style69(string name)=>(int)typeof(PixelWindow).Assembly.GetType("MachineryStyle")
            .GetField(name,BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public).GetRawConstantValue();
        int header69=Style69("HEADER_H"), pad69=Style69("PANEL_PAD")+Style69("INTAKE_PAD");
        int status69=Style69("TOP_PADDING")+pad69, gap69=Style69("STACK_GAP");
        int top69=status69+Entry.StatusHeight+gap69;
        if(header69!=20 || status69!=29 || top69!=47 || status69<=header69 || gap69<=0)
            throw new Exception("native deck vertical separation");
        Console.WriteLine($"PASS: native deck storage, header={header69}, status y={status69} h={Entry.StatusHeight}, grid y={top69}");
        deck68.mayInventoryAddItemFunc=entry.AcceptDeckCard;
        int updates68=0;
        deck68.onSlotAddItemLateFunc+=(item,src,slot)=>{
            if(!src.childItems.Contains(item)) throw new Exception("callback before add");
            updates68++;
        };
        GameItem Spawn68(string key) => DirectoryMaster.Item(Market.Prefix+key,true);
        var foreign68=Spawn68("ygo_001");
        ModHelper.SetItemOwnerShip(foreign68,false);
        if(deck68.MayHaveValidInventorySlot(pack) || deck68.MayHaveValidInventorySlot(book) ||
            deck68.MayHaveValidInventorySlot(foreign68)) throw new Exception("deck filter");
        var wall610=Grid(Entry.DeckWidth,Entry.DeckHeight);
        wall610.mayInventoryAddItemFunc=entry.AcceptDeckCard;
        var held610=Spawn68("ygo_038");
        var binder610=new Album();
        binder610.AddStored("ygo_038",2);
        // No Unity canvas in the harness. Attach the real content graph and use
        // the same container lookup that ItemMouseDragHandler.EndDrag calls.
        var wallWindow=Bare69<PixelWindow>();
        typeof(PixelWindow).GetProperty("parentItems").SetValue(wallWindow,new List<GameItem>());
        typeof(PixelWindow).GetProperty("childElement").SetValue(wallWindow,wall610);
        typeof(GraphHandler).GetProperty("windowGraphNodeRoots").SetValue(null,new List<GraphNodeWindow>{wallWindow});
        wall610.AddParent(wallWindow);
        var furniture=new Model("deep_space_ygo.deck_case"){uniqueId=++serial};
        furniture.SetShape(new GridShapeBuilder(3,2).SetDataFill(1).Build());
        Entry.ConfigureWallCase(furniture,wallWindow);
        if(furniture.contentWindow!=wallWindow || !wallWindow.parentItems.Contains(furniture) ||
           !furniture.IsTag("CONTAINER_TAG") || !GeneralHelper.IsItemOwned(furniture) ||
           furniture.soundContainerOpen!="open_dossier" || furniture.soundContainerClose!="close_dossier" ||
           furniture.mayInventoryRemoveItemFunc(furniture,null) || furniture.unitValue!=0)
            throw new Exception("native deck furniture");
        var fixture=Bare69<GameSlotInventory>();
        // UncheckedAccept invokes Unity rendering. Test native admission first,
        // then link the same parent/child graph without creating a scene.
        var admission=fixture.TryFindOneValidInventorySlot(furniture);
        if(admission?.numTransfer!=1 || admission.inventory!=fixture || GeneralHelper.IsDisplayOnly(furniture))
            throw new Exception("wall fixture admission");
        typeof(GameSlotInventory).GetField("currentItem",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance)
            .SetValue(fixture,furniture);
        furniture.AddParent(fixture);
        if(furniture.MayRemove())throw new Exception("movable wall case");
        Console.WriteLine("PASS: native deck wall slot admission, immovable and not display-only");
        var slot610=furniture.TryFindOneValidInventorySlot(held610);
        if(!BinderTransfer.Commit(binder610,pool.Find("ygo_038"),slot610) ||
            binder610.StoredCount("ygo_038")!=1 || held610.parentInventory!=wall610)
            throw new Exception("wall drop");
        // GameGridInventory.Expel marks the scene overlay dirty.
        OverlayHandler.current=(OverlayHandler)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(OverlayHandler));
        var physical=Spawn68("ygo_039");
        if(!Entry.PlaceGift(physical,null,Grid(2,3))) throw new Exception("physical staging");
        var intake=furniture.TryFindOneValidInventorySlot(physical);
        if(intake?.TryAcceptOnce(1)!=1 || physical.parentInventory!=wall610 ||
            furniture.TryFindOneValidInventorySlot(pack)?.numTransfer>0 ||
            furniture.TryFindOneValidInventorySlot(foreign68)?.numTransfer>0)
            throw new Exception("native case transfer");
        Console.WriteLine("PASS: wall auto placement from binder x2 -> x1, native container physical transfer + rejects");
        var legacy68=pool.Decks[0].core_cards;
        for(int i68=0;i68<Entry.DeckLimit;i68++)
        {
            var item68=Spawn68(legacy68[i68]);
            var slot68=Entry.RestoreSlot(deck68,item68,i68);
            if(!BinderTransfer.Valid(slot68,item68) || slot68.TryAcceptOnce(1)!=1 || item68.parentInventory!=deck68)
                throw new Exception("native deck restore "+i68);
        }
        if(updates68!=20 || !deck68.childItems.Select(i=>i.identifier).SequenceEqual(legacy68.Select(k=>Market.Prefix+k)) ||
            BinderTransfer.QuickSlot(deck68,Spawn68("ygo_002"))!=null) throw new Exception("deck capacity or cards");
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
    var luckyGift=DirectoryMaster.Item(Market.LuckyCard,true);
    if(!Entry.PlaceGift(album,bagGrid,giftFront) || !Entry.PlaceGift(note,bagGrid,giftFront) ||
        !Entry.PlaceGift(luckyGift,bagGrid,giftFront) ||
        album.parentInventory!=giftFront || note.parentInventory!=giftFront ||
        luckyGift.parentInventory!=giftFront || bagGrid.childItems.Any())
        throw new Exception("mentor gifts must all prefer the negotiation counter");
    if(!Entry.PlaceGift(book,bagGrid,counter) || book.parentInventory!=counter ||
       !Entry.PlaceGift(loadedBook,bagGrid,counter) || loadedBook.parentInventory!=bagGrid ||
       Entry.PlaceGift(DirectoryMaster.Item(Entry.BinderId,true),bagGrid,counter)) throw new Exception("capacity fallback");
    Console.WriteLine("PASS: native tutorial tags round trip, manual filter and grid admission, counter first for three gifts, bag fallback, both full");
    {
        var tool=DirectoryMaster.Item(Market.LuckyCard,true);
        if(tool.identifier!=Market.LuckyCard || !tool.IsGameItemType(TypeHelper.TOOL) ||
           tool.IsGameItemType(Entry.Category) || entry.ResolveCard(tool)!=null ||
           tool.unitValue!=Entry.LuckyCardValue || tool.modifiedShape.width!=3 || tool.modifiedShape.height!=2 ||
           Entry.IsPackItem(tool) || !Entry.PassLuckyInput(tool,true,false) ||
           Entry.PassLuckyInput(tool,false,false) || Entry.PassLuckyInput(tool,true,true))
            throw new Exception("lucky card tool contract");
        var drawn=pool.Draw(new Random(7));
        var packPage=entry.MakePackPage(drawn);
        long sum=drawn.Sum(c=>entry.CardMarketPrice(c));
        int max=drawn.Max(c=>CardPool.Rank(c));
        if(packPage.Cards!=drawn || packPage.TotalValue!=sum || packPage.MaxRank!=max ||
           packPage.Cards.Select(c=>c.DisplayRarity).SequenceEqual(drawn.Select(c=>c.DisplayRarity))==false)
            throw new Exception("batch page must reuse the rolled cards");
        Console.WriteLine("PASS: lucky card is TOOL not a YGO card, 3x2 shape, batch page reuses rolled cards");
    }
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
        var card=pool.Find("ygo_003");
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
    foreach(var c in pool.Cards.Reverse())book.AddStored(c);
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
        if(s==0)
            Assert(list.Zip(list.Skip(1),(a,b)=>desc?string.CompareOrdinal(a.Card.Id,b.Card.Id)>=0:string.CompareOrdinal(a.Card.Id,b.Card.Id)<=0).All(x=>x),"sort");
        else
        {
            int Key(Album.Row r)=>s==1?CardPool.Rank(r.Card):s==2?r.Price:clone.Sequence(r.StorageKey);
            Assert(list.Zip(list.Skip(1),(a,b)=>desc?Key(a)>=Key(b):Key(a)<=Key(b)).All(x=>x),"sort");
        }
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

static void RunLuckyNative(CardPool pool)
{
    var entry = new Entry();
    typeof(Entry).GetField("pool", BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(entry, pool);
    pool.SetDecks(new DeckList { decks = ReserveDecks.Create() });
    var league = (League)typeof(Entry).GetField("league", BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(entry)!;
    league.seed = 7;
    league.Sync(7, true, pool);
    var directory = new ModItemDirectory();
    typeof(Directory<GameItem>).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(directory, null);
    int serial = 9000;
    directory.Add(Market.LuckyCard, () => entry.ConfigureLuckyCard(new Model(Market.LuckyCard) { uniqueId = ++serial }));
    var tool = DirectoryMaster.Item(Market.LuckyCard, true);
    if (tool.identifier != Market.LuckyCard || !tool.IsGameItemType(TypeHelper.TOOL) ||
        tool.IsGameItemType(Entry.Category) || entry.ResolveCard(tool) != null ||
        tool.unitValue != Entry.LuckyCardValue || tool.modifiedShape.width != 3 || tool.modifiedShape.height != 2 ||
        Entry.IsPackItem(tool) || !Entry.PassLuckyInput(tool, true, false) ||
        Entry.PassLuckyInput(tool, false, false) || Entry.PassLuckyInput(tool, true, true))
        throw new Exception("lucky card tool contract");
    var drawn = pool.Draw(new Random(7));
    var packPage = entry.MakePackPage(drawn);
    long sum = drawn.Sum(c => entry.CardMarketPrice(c));
    int max = drawn.Max(c => CardPool.Rank(c));
    if (packPage.Cards != drawn || packPage.TotalValue != sum || packPage.MaxRank != max ||
        !packPage.Cards.Select(c => c.DisplayRarity).SequenceEqual(drawn.Select(c => c.DisplayRarity)))
        throw new Exception("batch page must reuse the rolled cards");
    Console.WriteLine("PASS: lucky card is TOOL not a YGO card, 3x2 shape, batch page reuses rolled cards");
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

sealed class TestSlot() : GameSlotInventory()
{
    public override void Validate() {}
}
