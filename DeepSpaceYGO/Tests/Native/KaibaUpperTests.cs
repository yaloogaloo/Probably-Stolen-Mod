using DeepSpaceYGO;
using System.Reflection;

internal static class KaibaUpperTests
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new Exception(message);
    }

    public static void Run()
    {
        Check(Visit.Title(Role.Kaiba) == "海马濑人", "display name");
        Check(!Visit.GuestPool.Contains(Role.Kaiba), "kaiba removed from regular pool");
        Check(Visit.GuestPool.SequenceEqual(new[]
        {
            Role.Duelist, Role.Citizen, Role.Fan, Role.Collector, Role.Bankrupt, Role.Yugi
        }), "regular pool includes yugi");
        Check(Visit.UpperGuestPool.SequenceEqual(new[] { Role.Kaiba }), "upper guest pool");
        Check(Visit.GuestSlotCount == 7, "seven guest slots");
        Check(Visit.GuestWeightTotal == 1000, "guest weights close");

        var data = new[]
        {
            "package/deep_space_ygo/Data",
            "../package/deep_space_ygo/Data",
            "../../package/deep_space_ygo/Data"
        }.Select(Path.GetFullPath).First(System.IO.Directory.Exists);
        var pool = new CardPool(
            File.ReadAllText(Path.Combine(data, "cards.csv")),
            File.ReadAllText(Path.Combine(data, "slots.csv")));
        var catalog = ArchetypeCatalog.Load(File.ReadAllText(Path.Combine(data, "archetypes.json")), pool);

        int guests = 0, kaiba = 0, regularKaibaLeak = 0;
        var counts = Visit.GuestPool.Concat(Visit.UpperGuestPool).ToDictionary(r => r, _ => 0);
        for (int day = 1; day <= 8000; day++)
        {
            var plan = Agenda.Plan(day, 77, pool, catalog);
            var guest = plan.visits.FirstOrDefault(v => v.role != Role.Merchant);
            if (guest == null) continue;
            guests++;
            counts[guest.role]++;
            if (guest.role == Role.Kaiba)
            {
                kaiba++;
                Check(guest.budget is >= 1200 and <= 3000 &&
                      (guest.atkNeed is 2000 or 2500 or 3000) && guest.minRank == 2 &&
                      (string.IsNullOrEmpty(guest.extraType) ||
                       ((guest.extraType == "魔法" || guest.extraType == "陷阱") && guest.extraCount is >= 1 and <= 5)),
                    "kaiba order contract");
            }
            if (Visit.GuestPool.Contains(Role.Kaiba)) regularKaibaLeak++;
        }
        Check(kaiba > 0, "kaiba scheduled through upper path");
        Check(regularKaibaLeak == 0, "regular pool never yields kaiba");
        foreach (var pair in Visit.GuestWeights)
        {
            double share = counts[pair.role] / (double)guests;
            Check(Math.Abs(share - pair.weight / 1000.0) < 0.03, "guest weight " + pair.role + " " + share);
        }
        double kaibaShare = counts[Role.Kaiba] / (double)guests;
        Check(kaibaShare > 0.11 && kaibaShare < 0.18, "kaiba weight " + kaibaShare);
        double yugiShare = counts[Role.Yugi] / (double)guests;
        Check(yugiShare > 0.09 && yugiShare < 0.15, "yugi weight " + yugiShare);

        var luxury = new StoreClient { clientFaction = Entry.UpperFaction, identifier = "upperLowerVisitorLuxury" };
        var regular = new StoreClient { clientFaction = "FACTION_LOWER_LEVEL", identifier = "spacerFood" };
        var collector = new StoreClient { clientFaction = Entry.UpperFaction, identifier = "deep_space_ygo.visit.Collector" };
        var kaibaNpc = new StoreClient
        {
            clientFaction = Entry.UpperFaction,
            identifier = Entry.KaibaId,
            displayName = "海马濑人"
        };
        var staleKaiba = new StoreClient { clientFaction = "FACTION_LOWER_LEVEL", identifier = Entry.KaibaId };
        Check(Entry.IsUpperVisitor(luxury) && !Entry.IsUpperVisitor(kaibaNpc), "vanilla upper gate unchanged");
        Check(Entry.IsUpperAreaNpc(luxury) && Entry.IsUpperAreaNpc(collector) && Entry.IsUpperAreaNpc(kaibaNpc),
            "upper-area registration");
        Check(!Entry.IsUpperAreaNpc(regular) && !Entry.IsUpperAreaNpc(staleKaiba), "lower visitors stay out");
        Check(Entry.CardVisit(kaibaNpc), "kaiba remains a card guest");

        var queue = new List<StoreClient> { regular, kaibaNpc };
        Check(Entry.HasKaiba(queue) && Entry.HasCardGuest(queue), "queued kaiba occupies guest slot");
        Check(queue.Count(c => c.identifier == Entry.KaibaId) == 1, "single kaiba in queue");
        queue.Add(new StoreClient { identifier = Entry.KaibaId, clientFaction = Entry.UpperFaction });
        Check(queue.Count(c => Entry.CardVisit(c) && c.identifier != "deep_space_ygo.visit.Merchant") == 2,
            "duplicate detector sees second kaiba");
        Check(Entry.HasKaiba(queue), "duplicate kaiba still detected");

        var make = typeof(Entry).GetMethod("MakeKaiba", BindingFlags.Instance | BindingFlags.NonPublic, null,
            new[] { typeof(Visit) }, null);
        var template = typeof(Entry).GetMethod("CreateUpperKaibaTemplate", BindingFlags.Static | BindingFlags.NonPublic);
        Check(make != null && template != null, "upper factory wired");
        Check(template.ReturnType == typeof(StoreClient), "upper factory returns StoreClient");

        string root = new[] { ".", "..", "../..", "../../.." }
            .Select(Path.GetFullPath)
            .First(dir => File.Exists(Path.Combine(dir, "KaibaNpc.cs")));
        string kaibaSrc = File.ReadAllText(Path.Combine(root, "KaibaNpc.cs"));
        string visitorSrc = File.ReadAllText(Path.Combine(root, "Visitors.cs"));
        Check(kaibaSrc.Contains("CreateUpperKaibaTemplate()") && !kaibaSrc.Contains("CreateSpacerClientFood()"),
            "kaiba uses upper template");
        Check(kaibaSrc.Contains("visitor.displayName = \"海马濑人\"") &&
              kaibaSrc.Contains("visitor.spriteName = KaibaSpriteKey") &&
              kaibaSrc.Contains("dialogues.kaiba_fail"),
            "name portrait and dismiss line kept");
        Check(visitorSrc.Contains("Role.Collector => StoreClientList.CreateUpperLowerVisitorLuxury()") &&
              visitorSrc.Contains("Role.Kaiba => MakeKaiba(visit)") &&
              visitorSrc.Contains("CreateUpperLowerVisitorLuxury()"),
            "collector and kaiba share upper factory");
        Check(visitorSrc.Contains("visit.role!=Role.Kaiba && plan.upperRoll"),
            "kaiba not replaced by collector");
        Check(visitorSrc.Contains("HasKaiba(queue)"), "queue rejects duplicate kaiba");

        var order = Visit.Create(Role.Kaiba, pool, new Random(9));
        var monster = pool.Find("ygo_001").AsPrinted(2);
        Check(KaibaOrder.QualifiesMonster(monster, new Visit
        {
            role = Role.Kaiba, budget = 1200, atkNeed = 2000, minRank = 2
        }), "monster gate kept");
        Check(order.budget is >= 1200 and <= 3000, "pay range kept");

        Console.WriteLine($"PASS: kaiba upper-area pool, spawn weights, registration, no duplicate. guests={guests} kaiba={kaiba}");
    }
}
