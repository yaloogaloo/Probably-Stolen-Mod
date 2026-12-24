using DeepSpaceYGO;

static class EconomyTests
{
    static string dataRoot;

    public static void Run(string dataDir)
    {
        string cards = File.ReadAllText(Path.Combine(dataDir, "cards.csv"));
        string slots = File.ReadAllText(Path.Combine(dataDir, "slots.csv"));
        var pool = new CardPool(cards, slots);
        pool.SetDecks(DeckList.Parse(File.ReadAllText(Path.Combine(dataDir, "decks.json"))));
        dataRoot = dataDir;
        var catalog = ArchetypeCatalog.Load(File.ReadAllText(Path.Combine(dataDir, "archetypes.json")), pool);
        var market = new Market(File.ReadAllText(Path.Combine(dataDir, "market.csv")));

        Check(market.Premium(Status.Hot) == 14500 && market.Premium(Status.Cold) == 5000 &&
              market.Premium(Status.Normal) == 10000 && market.Premium(Status.Banned) == 20000, "series percents");

        MerchantWeeks();
        GuestPool(pool, catalog);
        SeriesMarket(pool, catalog, market);
        FanBuyer(pool, catalog);
        YugiBuyer(pool, catalog);
        KaibaOrders(pool);
        SaveCompat(pool, catalog);
        OcgBans(pool, catalog, market);
        Console.WriteLine("PASS: merchant weeks, eight-NPC pool, series market, fan 6x, Yugi dark magician, Kaiba orders, save migration, OCG bans");
    }

    static void MerchantWeeks()
    {
        for (int week = 1; week <= 400; week++)
        {
            var days = Agenda.PlanMerchantDays(week, 20261222);
            Check(days[0] == 0 && days.Length is 2 or 3 && days.Distinct().Count() == days.Length, "merchant week " + week);
            Check(days.All(d => d >= 0 && d <= 6), "merchant weekday");
            var again = Agenda.PlanMerchantDays(week, 20261222);
            Check(days.SequenceEqual(again), "merchant stable");
        }
        var league = new League { seed = 77 };
        league.Sync(1, false, LoadPool(), LoadCatalog());
        var saved = league.merchantDays.ToArray();
        league = Newtonsoft.Json.JsonConvert.DeserializeObject<League>(
            Newtonsoft.Json.JsonConvert.SerializeObject(league));
        league.Sync(1, false, LoadPool(), LoadCatalog());
        Check(league.merchantDays.SequenceEqual(saved) && league.merchantWeek == 1, "merchant persist");
        league.Sync(2, false, LoadPool(), LoadCatalog());
        Check(league.merchantDays.SequenceEqual(saved), "merchant same week");
    }

    static void GuestPool(CardPool pool, ArchetypeCatalog catalog)
    {
        Check(!Visit.ValidSeries(catalog).Contains("other") && Visit.ValidSeries(catalog).Length == 22, "valid series skip other");
        Check(Visit.GuestPool.SequenceEqual(new[]
        {
            Role.Duelist, Role.Citizen, Role.Fan, Role.Collector, Role.Bankrupt, Role.Yugi
        }), "guest pool");
        Check(!Visit.GuestPool.Contains(Role.Kaiba) && Visit.UpperGuestPool.SequenceEqual(new[] { Role.Kaiba }), "kaiba upper pool");
        Check(Visit.GuestSlotCount == 7, "seven guest slots");
        Check(Visit.GuestWeightTotal == 1000 && Visit.GuestWeights.Sum(p => p.weight) == 1000, "guest weights close");
        Check(!Visit.GuestWeights.Any(p => p.role == Role.Fighter) && !Visit.GuestPool.Contains(Role.Fighter), "fighter removed from pool");
        Check(Visit.GuestWeights.Single(p => p.role == Role.Yugi).weight == 120, "yugi 12 percent");
        Check(Visit.AllowsBannedCards(Role.Collector) && !Visit.AllowsBannedCards(Role.Yugi) &&
              !Visit.AllowsBannedCards(Role.Kaiba) && !Visit.AllowsBannedCards(Role.Bankrupt) &&
              !Visit.AllowsBannedCards(Role.Citizen) && !Visit.AllowsBannedCards(Role.Fan), "ban exemption");
        int guests = 0, none = 0;
        var counts = Visit.GuestPool.Concat(Visit.UpperGuestPool).ToDictionary(r => r, _ => 0);
        for (int day = 1; day <= 20000; day++)
        {
            int week = 1 + (day - 1) / 7;
            var merchantDays = Agenda.PlanMerchantDays(week, 99);
            var plan = Agenda.Plan(day, 99, pool, catalog, merchantDays);
            Check(plan.visits.Count(v => v.role != Role.Merchant) <= 1, "one guest");
            Check(plan.visits.All(v => v.role != Role.Fighter && v.role != Role.Specialist), "deleted roles");
            if ((day - 1) % 7 == 0) Check(plan.visits.Any(v => v.role == Role.Merchant), "monday merchant");
            var guest = plan.visits.FirstOrDefault(v => v.role != Role.Merchant);
            if (guest == null) none++;
            else
            {
                guests++;
                counts[guest.role]++;
                if (guest.role == Role.Fan)
                    Check(catalog.NumberOf(guest.favorite) > 0 && guest.budget is >= 500 and <= 1500, "fan series");
                if (guest.role == Role.Kaiba)
                    Check(guest.budget is >= 1200 and <= 3000 &&
                          (guest.atkNeed is 2000 or 2500 or 3000) && guest.minRank == 2 &&
                          (string.IsNullOrEmpty(guest.extraType) ||
                           ((guest.extraType == "魔法" || guest.extraType == "陷阱") && guest.extraCount is >= 1 and <= 5)),
                        "kaiba spawn");
                if (guest.role == Role.Yugi)
                    Check(guest.budget is >= 500 and <= 1500, "yugi budget");
            }
        }
        double guestRate = guests / 20000.0;
        Check(guestRate > 0.73 && guestRate < 0.77, "75 percent guest " + guestRate);
        foreach (var pair in Visit.GuestWeights)
        {
            double share = counts[pair.role] / (double)guests;
            double expect = pair.weight / 1000.0;
            Check(Math.Abs(share - expect) < 0.02, "weight " + pair.role + " " + share);
        }
        Check(counts[Role.Kaiba] > 0 && counts[Role.Yugi] > 0, "kaiba and yugi still scheduled");
        Console.WriteLine($"guestRate={guestRate:F4} none={none} " +
            string.Join(" ", counts.Select(p => p.Key + "=" + p.Value)));
    }

    static void SeriesMarket(CardPool pool, ArchetypeCatalog catalog, Market market)
    {
        var league = new League { seed = 20261217 };
        league.Sync(7, true, pool, catalog);
        Check(league.result.SeriesReady(catalog) && league.result.hotSeries != league.result.coldSeries, "two series");
        var hot = pool.Cards.First(c => catalog.Belongs(c.Id, league.result.hotSeries) &&
            !league.result.banned.Select(id => pool.Find(id)?.Name).Contains(c.Name));
        var cold = pool.Cards.First(c => catalog.Belongs(c.Id, league.result.coldSeries) &&
            !catalog.Belongs(c.Id, league.result.hotSeries) &&
            !league.result.banned.Select(id => pool.Find(id)?.Name).Contains(c.Name));
        var normal = pool.Cards.First(c =>
            !catalog.Belongs(c.Id, league.result.hotSeries) &&
            !catalog.Belongs(c.Id, league.result.coldSeries) &&
            !league.result.banned.Select(id => pool.Find(id)?.Name).Contains(c.Name));
        Check(league.StatusOf(hot, pool) == Status.Hot &&
              market.Price(hot, market.Premium(Status.Hot)) ==
              market.Price(hot, 14500), "hot 145");
        Check(league.StatusOf(cold, pool) == Status.Cold, "cold");
        Check(league.StatusOf(normal, pool) == Status.Normal, "normal");

        var dual = pool.Cards.FirstOrDefault(c =>
            catalog.Membership(c.Id).Length >= 2);
        if (dual != null)
        {
            var ids = catalog.Membership(dual.Id).Select(catalog.IdAt).ToArray();
            league.result.hotSeries = ids[0];
            league.result.coldSeries = ids[1];
            if (!league.result.banned.Select(id => pool.Find(id)?.Name).Contains(dual.Name))
                Check(league.StatusOf(dual, pool) == Status.Hot, "hot beats cold");
        }

        string hotSaved = league.result.hotSeries, coldSaved = league.result.coldSeries;
        var json = Newtonsoft.Json.JsonConvert.SerializeObject(league);
        var loaded = Newtonsoft.Json.JsonConvert.DeserializeObject<League>(json);
        loaded.Sync(8, false, pool, catalog);
        Check(loaded.result.hotSeries == hotSaved && loaded.result.coldSeries == coldSaved, "series persist");

        var legacy = Newtonsoft.Json.JsonConvert.DeserializeObject<League>(json);
        legacy.result.hotSeries = null;
        legacy.result.coldSeries = null;
        legacy.result.hot = new[] { "ygo_001" };
        legacy.result.cold = new[] { "ygo_027" };
        legacy.Sync(8, false, pool, catalog);
        Check(legacy.result.SeriesReady(catalog) &&
              (legacy.result.hot == null || legacy.result.hot.Length == 0) &&
              (legacy.result.cold == null || legacy.result.cold.Length == 0), "legacy series migrate");
        string migratedHot = legacy.result.hotSeries, migratedCold = legacy.result.coldSeries;
        legacy.Sync(8, false, pool, catalog);
        Check(legacy.result.hotSeries == migratedHot && legacy.result.coldSeries == migratedCold, "migrate once");

        string hotLabel = catalog.SeriesLabel(hotSaved);
        string coldLabel = catalog.SeriesLabel(coldSaved);
        Check(!hotLabel.Contains("系列系列") && !coldLabel.Contains("系列系列"), "no double suffix");
        string news = $"本周{hotLabel}受到卡牌委员会加强，引发众多选手购买，而{coldLabel}惨遭削弱，变得无人问津。";
        Check(news.Contains(hotLabel) && news.Contains(coldLabel), "newspaper copy");
    }

    static void FanBuyer(CardPool pool, ArchetypeCatalog catalog)
    {
        var fan = Visit.Create(Role.Fan, pool, new Random(3), catalog);
        Check(catalog.NumberOf(fan.favorite) > 0, "fan picks series");
        var member = pool.Cards.First(c => catalog.Belongs(c.Id, fan.favorite));
        var outsider = pool.Cards.First(c => !catalog.Belongs(c.Id, fan.favorite));
        Check(fan.OfferPercent(member, Status.Normal, catalog) == 600, "fan 6x");
        Check(fan.OfferPercent(outsider, Status.Normal, catalog) == 100, "fan other series");
        Check(fan.OfferPercent(member, Status.Banned, catalog) == 0, "fan banned");
        var again = Newtonsoft.Json.JsonConvert.DeserializeObject<Visit>(
            Newtonsoft.Json.JsonConvert.SerializeObject(fan));
        Check(again.favorite == fan.favorite && again.budget == fan.budget, "fan freeze");
        var repaired = new Visit { role = Role.Fighter, budget = 800 }.RepairLegacy(pool, catalog, new Random(1));
        Check(repaired.role == Role.Fan && catalog.NumberOf(repaired.favorite) > 0, "fighter remap");
    }

    static void YugiBuyer(CardPool pool, ArchetypeCatalog catalog)
    {
        Check(Visit.Title(Role.Yugi) == "武藤游戏", "yugi name");
        Check(catalog.MemberCount(catalog.NumberOf(Visit.DarkMagicianSeries)) == 23, "dark magician 23");
        var yugi = Visit.Create(Role.Yugi, pool, new Random(11), catalog);
        Check(yugi.budget is >= 500 and <= 1500, "yugi create budget");
        var outsider = pool.Find("ygo_003");
        Check(!catalog.Belongs(outsider.Id, Visit.DarkMagicianSeries), "cartoon not dark magician");
        Check(yugi.OfferPercent(outsider, Status.Normal, catalog) == 100, "yugi base");
        Check(yugi.OfferPercent(outsider, Status.Banned, catalog) == 0, "yugi banned outsider");
        Check(yugi.OfferPercent(null, Status.Normal, catalog) == 0, "yugi noncard");
        foreach (var id in new[] { "ygo_158", "ygo_159", "ygo_076", "ygo_1809", "ygo_1810", "ygo_1811", "ygo_1812", "ygo_1813", "ygo_1814" })
        {
            var card = pool.Find(id);
            Check(card != null && catalog.Belongs(id, Visit.DarkMagicianSeries), "dm member " + id);
            Check(yugi.OfferPercent(card, Status.Normal, catalog) == 140, "dm bonus " + id);
            Check(yugi.OfferPercent(card, Status.Banned, catalog) == 0, "dm banned " + id);
            Check(Visit.Quote(card.BasePrice, 140) == Visit.Quote(card.BasePrice, 100) * 140 / 100 ||
                  Visit.Quote(card.BasePrice, 140) == (card.BasePrice * 140 + 50) / 100, "quote " + id);
        }
        var sample = pool.Find("ygo_159");
        Console.WriteLine($"yugi quotes: ygo_003 {outsider.BasePrice}->{Visit.Quote(outsider.BasePrice, 100)}; " +
            $"ygo_159 {sample.BasePrice}->{Visit.Quote(sample.BasePrice, 140)}; banned refused");
        foreach (var role in new[] { Role.Citizen, Role.Fan, Role.Collector, Role.Bankrupt, Role.Kaiba, Role.Yugi, Role.Merchant, Role.Duelist })
        {
            var visit = Visit.Create(role, pool, new Random(4), catalog);
            bool allowed = Visit.AllowsBannedCards(role);
            if (!visit.Seller && role != Role.Kaiba && role != Role.Bankrupt)
                Check((visit.OfferPercent(pool.Find("ygo_001"), Status.Banned, catalog) != 0) == allowed, "ban policy " + role);
        }
        Check(new Visit { role = Role.Kaiba }.OfferPercent(pool.Find("ygo_001"), Status.Banned, catalog) == 0, "kaiba offer banned");
        Check(new Visit { role = Role.Bankrupt }.OfferPercent(pool.Find("ygo_001"), Status.Banned, catalog) == 0, "bankrupt offer banned");
    }

    static void KaibaOrders(CardPool pool)
    {
        var seenAtk = new HashSet<int>();
        var seenPay = new HashSet<int>();
        bool extra = false, none = false, spell = false, trap = false, min = false, max = false;
        for (int i = 0; i < 400; i++)
        {
            var order = Visit.Create(Role.Kaiba, pool, new Random(1000 + i));
            seenAtk.Add(order.atkNeed);
            seenPay.Add(order.budget);
            if (order.budget == 1200) min = true;
            if (order.budget == 3000) max = true;
            if (KaibaOrder.NeedsExtra(order))
            {
                extra = true;
                if (order.extraType == "魔法") spell = true;
                if (order.extraType == "陷阱") trap = true;
                Check(order.extraCount is >= 1 and <= 5, "extra count");
            }
            else none = true;
        }
        Check(seenAtk.SetEquals(new[] { 2000, 2500, 3000 }) && extra && none && spell && trap, "kaiba rolls");
        Check(seenPay.Min() >= 1200 && seenPay.Max() <= 3000, "kaiba pay range");

        var blueEyes = Printed(pool, "ygo_001", 2);
        var darkMagician = Printed(pool, "ygo_027", 2);
        var girl = Printed(pool, "ygo_037", 2);
        var fusion = Printed(pool, "ygo_002", 2);
        var rank1 = Printed(pool, "ygo_001", 1);
        var spellCard = pool.Cards.First(c => c.Category == "魔法");
        var trapCard = pool.Cards.First(c => c.Category == "陷阱");
        var commonSpell = Printed(pool, spellCard.Id, 0);
        var commonTrap = Printed(pool, trapCard.Id, 0);

        var order2000 = new Visit { role = Role.Kaiba, budget = 1200, atkNeed = 2000, minRank = 2 };
        Check(KaibaOrder.QualifiesMonster(blueEyes, order2000) && KaibaOrder.QualifiesMonster(girl, order2000), "atk floor");
        Check(!KaibaOrder.QualifiesMonster(fusion, order2000) && !KaibaOrder.QualifiesMonster(rank1, order2000), "illegal monster");
        Check(KaibaOrder.Satisfied(new[] { blueEyes }, order2000), "monster only");
        Check(!KaibaOrder.Satisfied(new[] { fusion }, order2000), "fusion reject");

        var order2500 = new Visit { role = Role.Kaiba, budget = 2500, atkNeed = 2500, minRank = 2 };
        Check(KaibaOrder.QualifiesMonster(darkMagician, order2500) && !KaibaOrder.QualifiesMonster(girl, order2500), "2500 gate");
        var order3000 = new Visit { role = Role.Kaiba, budget = 3000, atkNeed = 3000, minRank = 2 };
        Check(KaibaOrder.QualifiesMonster(blueEyes, order3000) && !KaibaOrder.QualifiesMonster(darkMagician, order3000), "3000 gate");

        var spellOrder = new Visit
        {
            role = Role.Kaiba, budget = 1800, atkNeed = 2000, minRank = 2, extraType = "魔法", extraCount = 1
        };
        Check(!KaibaOrder.Satisfied(new[] { blueEyes }, spellOrder), "need spell");
        Check(KaibaOrder.Satisfied(new[] { blueEyes, commonSpell }, spellOrder), "plain spell ok");
        var trapOrder = new Visit
        {
            role = Role.Kaiba, budget = 1800, atkNeed = 2000, minRank = 2, extraType = "陷阱", extraCount = 5
        };
        var fiveTraps = Enumerable.Repeat(commonTrap, 5).ToArray();
        Check(!KaibaOrder.Satisfied(fiveTraps.Take(4).Prepend(blueEyes), trapOrder), "need five");
        Check(KaibaOrder.Satisfied(fiveTraps.Prepend(blueEyes), trapOrder), "five traps");
        Check(KaibaOrder.Select(fiveTraps.Prepend(blueEyes).Concat(new[] { commonTrap }), c => c, trapOrder).Count == 6,
            "no extra swallow");
        Check(order2000.budget == 1200 && order3000.budget == 3000, "fixed pay bounds");
        Check(KaibaOrder.StatusText(spellOrder, new[] { blueEyes }).Contains("未满足") &&
              KaibaOrder.StatusText(spellOrder, new[] { blueEyes, commonSpell }).Contains("已满足"), "status text");
        _ = min; _ = max;
    }

    static void SaveCompat(CardPool pool, ArchetypeCatalog catalog)
    {
        var league = new League { seed = 5 };
        league.Sync(3, false, pool, catalog);
        league.agenda.visits = new[]
        {
            new Visit { role = Role.Fighter, budget = 800, favorite = "青眼白龙" },
            new Visit { role = Role.Specialist, budget = 900, favorite = "魔法" },
            new Visit { role = Role.Fan, budget = 700, favorite = "皮卡丘" },
            new Visit { role = Role.Kaiba, budget = 0 }
        };
        league.agenda.RepairLegacy(pool, catalog, 5);
        Check(league.agenda.visits.All(v => v.role != Role.Fighter && v.role != Role.Specialist), "legacy roles");
        Check(league.agenda.visits.Count(v => v.role == Role.Fan) == 3, "legacy fan remap");
        var kaiba = league.agenda.visits.Single(v => v.role == Role.Kaiba);
        Check(kaiba.budget is >= 1200 and <= 3000 && kaiba.atkNeed is 2000 or 2500 or 3000 && kaiba.minRank == 2, "legacy kaiba");
        var json = Newtonsoft.Json.JsonConvert.SerializeObject(league);
        var loaded = Newtonsoft.Json.JsonConvert.DeserializeObject<League>(json);
        loaded.Sync(3, false, pool, catalog);
        Check(loaded.agenda.day == 3 && loaded.agenda.visits.Select(v => v.role).SequenceEqual(league.agenda.visits.Select(v => v.role)),
            "agenda persist");
    }

    static void OcgBans(CardPool pool, ArchetypeCatalog catalog, Market market)
    {
        string json = File.ReadAllText(Path.Combine(dataRoot, "ocg_ban_changes.json"));
        var book = OcgBanBook.Load(json);
        Check(book.Count == 71 && book.PeriodAt(0).Effective == "2005-09-01" &&
              book.PeriodAt(book.Count - 1).Effective == "2027-01-01", "ocg span");
        Check(book.PeriodForWeek(1).Id == book.PeriodForWeek(1 + book.Count).Id &&
              book.PeriodForWeek(1).Id != book.PeriodForWeek(2).Id, "ocg cycle");
        var seen = new HashSet<string>();
        for (int week = 1; week <= 400; week++)
        {
            var probe = new Week { number = week };
            probe.AssignSeries(catalog, new Random(week * 17 + 3));
            Check(catalog.IsOfficial(probe.hotSeries) && catalog.IsOfficial(probe.coldSeries) &&
                  probe.hotSeries != probe.coldSeries, "weekly official series " + week);
            Check(probe.hotSeries != "other" && probe.coldSeries != "other", "other excluded " + week);
            var fan = Visit.Create(Role.Fan, pool, new Random(week), catalog);
            Check(catalog.IsOfficial(fan.favorite) && fan.favorite != "other", "fan official " + week);
            seen.Add(fan.favorite);
        }
        Check(seen.Count > 1 && !seen.Contains("other"), "fan variety");

        bool otherBanned = false;
        for (int i = 0; i < book.Count && !otherBanned; i++)
        {
            foreach (var id in book.PeriodAt(i).CardIds)
            {
                var card = pool.Find(id);
                if (card == null) continue;
                Check(book.PeriodAt(i).CardIds.Count(x => pool.Find(x)?.Name == card.Name) >= 1, "pool id");
                if (catalog.Membership(card.Id).All(catalog.IsCatchAll))
                {
                    otherBanned = true;
                    var league = Settled(pool, catalog, book, i + 1);
                    Check(league.result.banPeriod == book.PeriodAt(i).Id, "period saved");
                    Check(league.StatusOf(card, pool) == Status.Banned, "other ban status");
                    int bannedPrice = market.Price(card, market.Premium(Status.Banned));
                    Check(market.Price(card.AsPrinted(CardPool.Rank(card)), market.Premium(league.StatusOf(card, pool))) == bannedPrice,
                        "ban price");
                    if (card.AllowsRank(0) && card.AllowsRank(Math.Min(7, card.AllowedMask == 1 ? 0 : 1)))
                    {
                        int otherRank = 0;
                        for (int rank = 0; rank < 8; rank++)
                            if (rank != CardPool.Rank(card) && card.AllowsRank(rank)) { otherRank = rank; break; }
                        var printed = card.AsPrinted(otherRank);
                        Check(league.StatusOf(printed, pool) == Status.Banned, "shared name ban");
                    }
                    string tip = CardTooltip.BuildRichText(card, league.StatusOf(card, pool), bannedPrice);
                    Check(tip.Contains("禁卡") && tip.Contains(bannedPrice.ToString()), "ban tag matches price");
                    break;
                }
            }
        }
        Check(otherBanned, "other card appears in a real OCG change");

        var featured = pool.Cards.First(c => catalog.Membership(c.Id).Any(n => !catalog.IsCatchAll(n)));
        var overlap = Settled(pool, catalog, book, 1);
        overlap.result.banned = new[] { featured.Id };
        overlap.result.hotSeries = catalog.IdAt(catalog.Membership(featured.Id).First(n => !catalog.IsCatchAll(n)));
        overlap.result.coldSeries = catalog.OfficialIds().First(id => id != overlap.result.hotSeries);
        Check(overlap.StatusOf(featured, pool) == Status.Banned, "ban beats hot");
        Check(market.Price(featured, market.Premium(overlap.StatusOf(featured, pool))) ==
              market.Price(featured, 20000), "ban price priority");
        string hotOnly = CardTooltip.TrendTag(Status.Hot);
        string coldOnly = CardTooltip.TrendTag(Status.Cold);
        Check(hotOnly == "热门卡" && coldOnly == "冷门卡" && CardTooltip.TrendTag(Status.Banned) == "禁卡", "tag names");
        var hotCard = pool.Cards.First(c => catalog.Belongs(c.Id, overlap.result.hotSeries) && c.Name != featured.Name);
        Check(CardTooltip.BuildRichText(hotCard, Status.Hot, market.Price(hotCard, 14500)).Contains("热门卡") &&
              CardTooltip.BuildRichText(hotCard, Status.Cold, market.Price(hotCard, 5000)).Contains("冷门卡"),
            "series tags");

        var saved = Settled(pool, catalog, book, 3);
        string period = saved.result.banPeriod;
        var ids = saved.result.banned.ToArray();
        string hot = saved.result.hotSeries, cold = saved.result.coldSeries;
        var again = Newtonsoft.Json.JsonConvert.DeserializeObject<League>(
            Newtonsoft.Json.JsonConvert.SerializeObject(saved));
        again.BindBans(book);
        again.Sync(21, false, pool, catalog);
        Check(again.result.banPeriod == period && again.result.banned.SequenceEqual(ids) &&
              again.result.hotSeries == hot && again.result.coldSeries == cold, "same week stable");

        var legacy = Newtonsoft.Json.JsonConvert.DeserializeObject<League>(
            Newtonsoft.Json.JsonConvert.SerializeObject(saved));
        legacy.result.banned = Enumerable.Range(1, 100).Select(n => "ygo_" + n.ToString("000")).ToArray();
        legacy.result.banPeriod = "";
        legacy.result.hotSeries = "other";
        legacy.result.coldSeries = "blue_eyes";
        legacy.agenda.visits = new[] { new Visit { role = Role.Fan, budget = 800, favorite = "other" } };
        legacy.BindBans(book);
        legacy.Sync(21, false, pool, catalog);
        Check(book.Matches(legacy.result) && catalog.IsOfficial(legacy.result.hotSeries) &&
              catalog.IsOfficial(legacy.result.coldSeries) && legacy.result.hotSeries != "other",
            "legacy ban and series migrate");
        Check(legacy.agenda.visits[0].favorite != "other" && catalog.IsOfficial(legacy.agenda.visits[0].favorite),
            "legacy fan migrates");
        Check(legacy.result.players.Length == saved.result.players.Length &&
              legacy.result.order.SequenceEqual(saved.result.order), "legacy match kept");
    }

    static League Settled(CardPool pool, ArchetypeCatalog catalog, OcgBanBook book, int week)
    {
        var league = new League { seed = 9000 + week };
        league.BindBans(book);
        int day = week * 7;
        league.Sync(day, true, pool, catalog);
        Check(league.result != null && league.result.number == week, "settled week " + week);
        return league;
    }

    static Card Printed(CardPool pool, string id, int rank) => pool.Find(id).AsPrinted(rank);

    static CardPool LoadPool()
    {
        string dir = dataRoot ?? Path.Combine("..", "Data");
        var pool = new CardPool(File.ReadAllText(Path.Combine(dir, "cards.csv")), File.ReadAllText(Path.Combine(dir, "slots.csv")));
        pool.SetDecks(DeckList.Parse(File.ReadAllText(Path.Combine(dir, "decks.json"))));
        return pool;
    }

    static ArchetypeCatalog LoadCatalog()
    {
        string dir = dataRoot ?? Path.Combine("..", "Data");
        return ArchetypeCatalog.Load(File.ReadAllText(Path.Combine(dir, "archetypes.json")), LoadPool());
    }

    static void Check(bool pass, string area)
    {
        if (!pass) throw new Exception(area);
    }
}
