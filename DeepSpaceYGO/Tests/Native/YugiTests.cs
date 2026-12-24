using DeepSpaceYGO;
using System.Reflection;

internal static class YugiTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static void Run()
    {
        var root = Path.GetFullPath("package/deep_space_ygo");
        var pool = new CardPool(
            File.ReadAllText(Path.Combine(root, "Data", "cards.csv")),
            File.ReadAllText(Path.Combine(root, "Data", "slots.csv")));
        pool.SetDecks(DeckList.Parse(File.ReadAllText(Path.Combine(root, "Data", "decks.json"))));
        var catalog = ArchetypeCatalog.Load(File.ReadAllText(Path.Combine(root, "Data", "archetypes.json")), pool);
        var greetings = Newtonsoft.Json.JsonConvert.DeserializeObject<DialogueBook>(
            File.ReadAllText(Path.Combine(root, "Data", "dialogues_zh.json")));
        Check(Visit.Title(Role.Yugi) == "武藤游戏", "yugi title");
        Check(greetings.FormatBuyer(274, Role.Yugi, null) == "我有274，你这里都有什么卡，如果是黑魔导系列我愿意加钱。",
            "yugi budget placeholder");
        Check(greetings.buyer_citizen == "老板，我有{budget}，你这里都有什么卡啊，拿出来看一看。", "yuma greeting budget");
        Check(greetings.FormatBuyer(274, Role.Citizen, null) == "老板，我有274，你这里都有什么卡啊，拿出来看一看。",
            "yuma budget placeholder");
        Check(Visit.GuestWeightTotal == 1000 && Visit.GuestWeights.Sum(p => p.weight) == 1000, "weights close");
        Check(Visit.AllowsBannedCards(Role.Collector) && !Visit.AllowsBannedCards(Role.Yugi), "ban exemption");

        var entry = new Entry();
        typeof(Entry).GetField("pool", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(entry, pool);
        typeof(Entry).GetField("archetypes", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(entry, catalog);
        var league = (League)typeof(Entry).GetField("league", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(entry)!;
        league.seed = 123;
        league.Sync(7, true, pool, catalog);
        league.result.banned = new[] { "ygo_001", "ygo_041" };
        var items = (Dictionary<string, Card>)typeof(Entry).GetField("catalog", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(entry)!;
        foreach (var card in pool.Cards) items[Market.Prefix + card.Id] = card;
        items[Market.Pack] = null;
        Entry.Active = entry;

        var directory = new ModItemDirectory();
        typeof(Directory<GameItem>).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(directory, null);
        int serial = 100;
        foreach (var id in new[] { "ygo_001", "ygo_003", "ygo_050", "ygo_076", "ygo_158", "ygo_159", "ygo_1809", "ygo_1814" })
        {
            var card = pool.Find(id);
            directory.Add(Market.Prefix + id, () => entry.Configure(new Model(Market.Prefix + id) { uniqueId = ++serial }, card));
        }
        directory.Add(Market.Pack, () => entry.Configure(new Model(Market.Pack) { uniqueId = ++serial }, null));

        var buyer = new StoreClient
        {
            identifier = "deep_space_ygo.visit.Yugi",
            clientIntent = StoreClient.ClientIntent.BUY
        };
        var visit = Visit.Create(Role.Yugi, pool, new Random(8), catalog);
        Entry.ConfigureBuyer(buyer, visit);
        var profiles = (Dictionary<StoreClient, Visit>)typeof(Entry).GetField("profiles", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(entry)!;
        profiles[buyer] = visit;

        var pack = DirectoryMaster.Item(Market.Pack, true);
        var common = DirectoryMaster.Item(Market.Prefix + "ygo_003", true);
        var banned = DirectoryMaster.Item(Market.Prefix + "ygo_001", true);
        var dm = DirectoryMaster.Item(Market.Prefix + "ygo_159", true);
        var junk = new Model("small_raw_meat") { uniqueId = ++serial };
        Check(Entry.Decision(buyer, pack) == false, "yugi refuses pack");
        Check(Entry.Decision(buyer, junk) == false, "yugi refuses junk");
        Check(Entry.Decision(buyer, common) == true, "yugi buys common single");
        Check(Entry.Decision(buyer, banned) == false, "yugi refuses banned");
        Check(Entry.Decision(buyer, dm) == true, "yugi buys dark magician");
        Check(visit.OfferPercent(pool.Find("ygo_003"), Status.Normal, catalog) == 100, "base percent");
        Check(visit.OfferPercent(pool.Find("ygo_159"), Status.Normal, catalog) == 140, "dm percent");
        Check(visit.OfferPercent(pool.Find("ygo_158"), Status.Normal, catalog) == 140, "ygo_158");
        Check(visit.OfferPercent(pool.Find("ygo_076"), Status.Normal, catalog) == 140, "ygo_076");
        Check(visit.OfferPercent(pool.Find("ygo_1809"), Status.Normal, catalog) == 140, "ygo_1809");
        Check(visit.OfferPercent(pool.Find("ygo_1814"), Status.Normal, catalog) == 140, "ygo_1814");
        Check(visit.OfferPercent(pool.Find("ygo_001"), Status.Banned, catalog) == 0, "banned percent");
        Check(entry.YugiOfferLine(common) == greetings.yugi_normal, "normal line");
        Check(entry.YugiOfferLine(dm) == greetings.yugi_dark_magician, "dm line");
        Check(entry.YugiOfferLine(banned) == greetings.yugi_banned, "banned line");
        Check(entry.YugiOfferLine(pack) == greetings.yugi_noncard, "noncard line");
        Check(entry.ResolveKaibaCard(banned) == null, "kaiba banned filter");
        Check(entry.ResolveKaibaCard(common) != null, "kaiba keeps legal card");
        Check(!entry.BankruptAccepts(banned) && entry.BankruptAccepts(common), "bankrupt ban gate");

        var yumaVisit = new Visit { role = Role.Citizen };
        var fanVisit = new Visit { role = Role.Fan };
        var yuma = new StoreClient { identifier = "deep_space_ygo.visit.Citizen", spriteName = "vanilla_a" };
        var other = new StoreClient { identifier = "deep_space_ygo.visit.Fan", spriteName = "vanilla_b" };
        Check(Entry.IsYugiVisit(buyer, visit) && !Entry.IsYumaVisit(buyer, visit), "yugi visit keys");
        Check(Entry.IsYumaVisit(yuma, yumaVisit) && !Entry.IsYugiVisit(yuma, yumaVisit), "yuma visit keys");
        Check(!Entry.IsYugiVisit(other, fanVisit) && !Entry.IsYumaVisit(other, fanVisit), "other visit keys");
        Check(yuma.spriteName == "vanilla_a" && other.spriteName == "vanilla_b", "no portrait leak");
        Check(Visit.Title(Role.Yugi) == "武藤游戏" && Visit.Title(Role.Citizen) == "九十九游马", "exclusive names");

        Entry.Active = null;
        Console.WriteLine("PASS: yugi buy gate, dark magician bonus, ban refuse, dialogue lines, portrait isolation");
    }
}
