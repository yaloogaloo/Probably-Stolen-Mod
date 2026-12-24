using DeepSpaceTCG;

internal static class BattleRulesTests
{
    sealed class FakeBoard : IEffectBoard
    {
        public Random Rng { get; set; } = new Random(1);
        public int AttackDamage { get; set; } = 40;
        public bool LastHeads { get; set; }
        public int Draws, Heals, Searches, Switches, Gusts, Energy, Discards, DamageDone, Statuses;
        public void Draw(int count) => Draws += count;
        public void Heal(int amount, string target) => Heals += amount;
        public void Search(string category, string stage) => Searches++;
        public void SwitchSelf() => Switches++;
        public void GustSwitch() => Gusts++;
        public void AddEnergy(int count, string target) => Energy += count;
        public void DiscardEnergy(int count, string target) => Discards += count;
        public void Damage(int amount, string target) => DamageDone += amount;
        public void ApplyStatus(string status, string target) => Statuses++;
        public bool EvalCond(string cond) => cond == "self_damaged" || cond == "foe_bench" || LastHeads;
    }

    internal static void Run()
    {
        string root = "package/deep_space_tcg";
        string Read(string path) => File.ReadAllText(Path.Combine(root, path));
        LocalizationManager.Load("zh-CN", Read, Console.WriteLine, Console.WriteLine);
        var pool = new CardPool(Read("Data/cards.csv"), Read("Data/slots.csv"));
        if (pool.ReadNames(Read("card_download_map_zh.csv")) != 531) throw new Exception("Chinese catalog");
        int loaded = BattleCatalog.Load(Read("Data/battle_cards.csv"));
        if (loaded != 531) throw new Exception("battle_cards count " + loaded);
        int effects = EffectCatalog.LoadBase(Read("Data/battle_effects.json"));
        if (effects < 75) throw new Exception("battle_effects count " + effects);
        pool.SetDecks(DeckList.Parse(Read("Data/decks.json")));

        string simulatorPath = new[] { "BattleSimulator.cs", Path.Combine("..", "..", "BattleSimulator.cs") }
            .First(File.Exists);
        string simulator = File.ReadAllText(simulatorPath);
        string battleCsv = Read("Data/battle_cards.csv").Split('\n')[0].Trim();
        if (battleCsv.Contains("effect_key") || battleCsv.Contains("effect_val"))
            throw new Exception("battle_cards.csv still carries effect fields");
        if (simulator.Contains("effect_key") || simulator.Contains("EffectKey") || simulator.Contains("case \"draw_n\"") ||
            simulator.Contains("ApplyEffect("))
            throw new Exception("legacy effect_key branch still present");
        if (!simulator.Contains("EffectVM.Execute"))
            throw new Exception("BattleSimulator does not call EffectVM");

        var trainer = BattleSimulator.Resolve(pool.Find("dstcg_483"));
        var energy = BattleSimulator.Resolve(pool.Find("dstcg_371"));
        var supporter = BattleSimulator.Resolve(pool.Find("dstcg_271"));
        if (trainer.IsPokemon || energy.IsPokemon || supporter.IsPokemon)
            throw new Exception("trainer resolved as pokemon");
        if (trainer.MaxHp >= 100 || energy.Atk >= 50)
            throw new Exception("trainer kept combat stats");

        if (EffectCatalog.HasDedicated("dstcg_001", "on_attack"))
            throw new Exception("plain pokemon should use default attack DSL");
        var defaultAttack = EffectCatalog.Resolve("dstcg_001", "pokemon", "on_attack");
        if (defaultAttack.Id != "__default_pokemon_attack")
            throw new Exception("default attack resolve " + defaultAttack.Id);
        var dedicated = EffectCatalog.Resolve("dstcg_271", "supporter", "on_play");
        if (dedicated.Id != "dstcg_271") throw new Exception("dedicated supporter DSL missing");

        BattleCatalog.Clear();
        var fallbackTrainer = BattleSimulator.Resolve(pool.Find("dstcg_405"));
        if (fallbackTrainer.IsPokemon || fallbackTrainer.IsAce || fallbackTrainer.MaxHp > 0)
            throw new Exception("fallback trainer became a fighter");
        var fallbackMon = BattleSimulator.Resolve(pool.Find("dstcg_002"));
        if (!fallbackMon.IsPokemon || fallbackMon.MaxHp < 70)
            throw new Exception("fallback pokemon lost combat specs");
        BattleCatalog.Load(Read("Data/battle_cards.csv"));

        var board = new FakeBoard();
        void RunOp(string json)
        {
            EffectCatalog.RegisterPackEffects("vm_probe", json);
        }
        RunOp("{\"effects\":[" +
              "{\"id\":\"probe_damage\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"damage\",\"amount\":15}]}," +
              "{\"id\":\"probe_heal\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"heal\",\"amount\":12}]}," +
              "{\"id\":\"probe_draw\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"draw\",\"count\":2}]}," +
              "{\"id\":\"probe_search\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"search\",\"category\":\"pokemon\",\"stage\":\"basic\"}]}," +
              "{\"id\":\"probe_switch\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"switch_self\"}]}," +
              "{\"id\":\"probe_gust\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"gust_switch\"}]}," +
              "{\"id\":\"probe_energy\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"add_energy\",\"count\":1}]}," +
              "{\"id\":\"probe_discard\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"discard_energy\",\"count\":1}]}," +
              "{\"id\":\"probe_status\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"apply_status\",\"status\":\"poison\"}]}," +
              "{\"id\":\"probe_coin\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"coin\",\"on_heads\":[{\"op\":\"draw\",\"count\":1}],\"on_tails\":[{\"op\":\"heal\",\"amount\":5}]}]}," +
              "{\"id\":\"probe_coin_multi\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"coin\",\"per_heads\":true,\"on_heads\":[{\"op\":\"draw\",\"count\":1}],\"on_tails\":[]}]}," +
              "{\"id\":\"probe_if\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"if_cond\",\"cond\":\"self_damaged\",\"then\":[{\"op\":\"draw\",\"count\":1}],\"else\":[{\"op\":\"heal\",\"amount\":1}]}]}" +
              "]}");
        foreach (var id in new[] { "probe_damage", "probe_heal", "probe_draw", "probe_search", "probe_switch", "probe_gust", "probe_energy", "probe_discard", "probe_status", "probe_coin", "probe_coin_multi", "probe_if" })
            EffectVM.Execute(EffectCatalog.Resolve(id, "item", "on_play"), board);
        if (board.DamageDone < 15 || board.Heals < 12 || board.Draws < 2 || board.Searches < 1 ||
            board.Switches < 1 || board.Gusts < 1 || board.Energy < 1 || board.Discards < 1 || board.Statuses < 1)
            throw new Exception("atomic ops did not execute");

        int registered = EffectCatalog.RegisterPackEffects("temp_expansion",
            "{\"effects\":[{\"id\":\"temp_expansion.fx1\",\"trigger\":\"on_play\",\"actions\":[{\"op\":\"draw\",\"count\":3}]}]}");
        if (registered != 1) throw new Exception("pack register failed");
        var injected = EffectCatalog.Resolve("temp_expansion.fx1", "item", "on_play");
        if (injected.Id != "temp_expansion.fx1" || injected.Actions[0].Count != 3)
            throw new Exception("pack DSL did not take effect");
        var injectedBoard = new FakeBoard();
        EffectVM.Execute(injected, injectedBoard);
        if (injectedBoard.Draws != 3) throw new Exception("pack DSL draw");

        var commission = Newtonsoft.Json.JsonConvert.DeserializeObject<CommissionConfigFile>(Read("Data/commissions.json"));
        if (commission == null || Math.Abs(commission.dailyChance - 0.75) > 0.0001)
            throw new Exception("dailyChance " + commission?.dailyChance);
        if (commission.commissions.Count(r => r != null && r.enabled) != 3 ||
            commission.minDays != 3 || commission.maxDays != 3)
            throw new Exception("commission rules drifted");
        Console.WriteLine("PASS: commissions.json dailyChance=0.75, three enabled rules, 3-day duration");

        string expansionRoot = Path.GetFullPath(Path.Combine("..", "DeepSpaceTCG_Expansion"));
        if (!File.Exists(Path.Combine(expansionRoot, "packs.json")))
            expansionRoot = Path.GetFullPath(Path.Combine("..", "..", "DeepSpaceTCG_Expansion"));
        var packsIndex = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Path.Combine(expansionRoot, "packs.json")));
        int expansionDedicated = 0;
        foreach (string sub in packsIndex["packs"])
        {
            string packRoot = Path.Combine(expansionRoot, sub);
            string meta = File.ReadAllText(Path.Combine(packRoot, "pack_meta.json"));
            string packId = (string)Newtonsoft.Json.Linq.JObject.Parse(meta)["id"];
            string json = File.ReadAllText(Path.Combine(packRoot, "Data", "battle_effects.json"));
            int added = EffectCatalog.RegisterPackEffects(packId, json);
            if (added <= 0) throw new Exception(packId + " effects not registered");
            var effectsJson = Newtonsoft.Json.Linq.JObject.Parse(json);
            foreach (var entry in effectsJson["effects"])
            {
                string id = (string)entry["id"];
                if (string.IsNullOrEmpty(id) || id.StartsWith("__default_")) continue;
                string trigger = (string)entry["trigger"] ?? "on_play";
                var resolved = EffectCatalog.Resolve(id, "item", trigger);
                if (resolved.Id != id) throw new Exception("expansion DSL unresolved " + id);
                expansionDedicated++;
            }
        }
        if (expansionDedicated <= 0) throw new Exception("expansion dedicated DSL missing");
        var expansionPokemon = EffectCatalog.Resolve("deep_space_tcg_expansion_sv10.sv10_001", "pokemon", "on_attack");
        if (expansionPokemon.Id != "__default_pokemon_attack")
            throw new Exception("expansion pokemon should use default attack DSL");
        Console.WriteLine("PASS: expansion battle_effects auto-register and EffectCatalog resolve, dedicated=" + expansionDedicated);

        var trainerDeck = Repeat("dstcg_002", 8).Concat(Repeat("dstcg_483", 2))
            .Concat(Repeat("dstcg_271", 2)).Concat(Repeat("dstcg_370", 2))
            .Concat(Repeat("dstcg_253", 2)).Concat(Repeat("dstcg_261", 2))
            .Concat(Repeat("dstcg_267", 2)).ToArray();
        if (trainerDeck.Length != 20) throw new Exception("trainer deck size");
        int evolutions = 0, draws = 0, heals = 0, searches = 0, switches = 0, boosts = 0, items = 0, blocked = 0, defaults = 0;
        for (int seed = 1; seed <= 40; seed++)
        {
            var match = BattleSimulator.Simulate(trainerDeck, trainerDeck, pool, new Random(seed));
            if (match.Turns <= 0 || match.Turns > 40) throw new Exception("trainer match turns");
            if (BattleDebug.FieldedNonPokemon != 0) throw new Exception("trainer entered the field");
            if (BattleDebug.MaxSupportersInTurn > 1) throw new Exception("supporter limit");
            draws += BattleDebug.DrawEffects;
            heals += BattleDebug.HealEffects;
            searches += BattleDebug.SearchEffects;
            switches += BattleDebug.SwitchEffects;
            boosts += BattleDebug.BoostEffects;
            items += BattleDebug.ItemsPlayed;
            blocked += BattleDebug.FirstTurnAttacksBlocked;
            defaults += EffectVM.DefaultResolves;
        }
        if (draws == 0 || heals == 0 || switches == 0 || boosts == 0 || items == 0)
            throw new Exception($"trainer effects draw={draws} heal={heals} switch={switches} boost={boosts} item={items}");
        if (blocked == 0) throw new Exception("first turn attack ban missing");
        if (defaults == 0) throw new Exception("default DSL never executed");

        var searchDeck = Repeat("dstcg_002", 6).Concat(Repeat("dstcg_020", 4))
            .Concat(Repeat("dstcg_038", 2)).Concat(Repeat("dstcg_450", 2))
            .Concat(Repeat("dstcg_417", 2)).Concat(Repeat("dstcg_008", 4)).ToArray();
        for (int seed = 1; seed <= 30; seed++)
        {
            BattleSimulator.Simulate(searchDeck, searchDeck, pool, new Random(100 + seed));
            if (BattleDebug.FieldedNonPokemon != 0) throw new Exception("search deck fielded trainer");
            searches += BattleDebug.SearchEffects;
            evolutions += BattleDebug.Evolutions;
        }
        if (searches == 0) throw new Exception("search effects missing");
        if (evolutions == 0) throw new Exception("evolution never triggered");

        var evoDeck = Repeat("dstcg_002", 8).Concat(Repeat("dstcg_020", 6)).Concat(Repeat("dstcg_038", 6)).ToArray();
        int evoHits = 0;
        for (int seed = 1; seed <= 24; seed++)
        {
            BattleSimulator.Simulate(evoDeck, evoDeck, pool, new Random(200 + seed));
            evoHits += BattleDebug.Evolutions;
            if (BattleDebug.EvolvePreserved != BattleDebug.Evolutions)
                throw new Exception("evolution lost damage or energy");
            if (BattleDebug.FieldedNonPokemon != 0) throw new Exception("evo deck fielded non-pokemon");
        }
        if (evoHits == 0) throw new Exception("charmander line did not evolve");
        Console.WriteLine($"PASS: trainers stay in hand, supporter<=1, items/search/heal/switch/boost, evolutions={evoHits}");
        Console.WriteLine("PASS: EffectVM defaults, pack register, atomic ops, first-turn attack ban");

        var wins = new int[pool.Decks.Length];
        var games = new int[pool.Decks.Length];
        var rng = new Random(20261224);
        for (int i = 0; i < pool.Decks.Length; i++)
        for (int j = i + 1; j < pool.Decks.Length; j++)
        {
            var match = BattleSimulator.Simulate(pool.Decks[i].core_cards, pool.Decks[j].core_cards, pool, rng);
            if (match.WinnerIndex != 0 && match.WinnerIndex != 1) throw new Exception("winner");
            if (match.Turns <= 0 || match.Turns > 40) throw new Exception("round robin turns");
            if (BattleDebug.FieldedNonPokemon != 0) throw new Exception("preset fielded trainer");
            games[i]++; games[j]++;
            if (match.WinnerIndex == 0) wins[i]++; else wins[j]++;
        }
        var rank = Enumerable.Range(0, pool.Decks.Length)
            .OrderByDescending(i => wins[i])
            .ThenBy(i => pool.Decks[i].deck_id)
            .ToArray();
        Console.WriteLine("ROUND_ROBIN 26 decks, 325 matches");
        for (int n = 0; n < 10; n++)
        {
            int i = rank[n];
            double rate = games[i] == 0 ? 0 : 100.0 * wins[i] / games[i];
            Console.WriteLine($"TOP {n + 1} {pool.Decks[i].deck_id} wins={wins[i]}/{games[i]} rate={rate:0.0}%");
        }
        Console.WriteLine("PASS: 26 preset decks round-robin completed");
    }

    private static IEnumerable<string> Repeat(string id, int n) => Enumerable.Repeat(id, n);
}
