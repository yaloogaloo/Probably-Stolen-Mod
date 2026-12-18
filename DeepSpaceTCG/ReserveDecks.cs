namespace DeepSpaceTCG
{
    // Four quick-format decks for recovery if the user-edited JSON is missing or corrupt.
    internal static class ReserveDecks
    {
        public static Deck[] Create() => new Deck[]
        {
            new Deck { deck_id="phantom_curse", name="多龍巴魯托ex · 耿鬼咒擊", archetype="分散傷害", tier_weight=1.24f, core_cards=new[]{"dstcg_396","dstcg_400","dstcg_483","dstcg_121","dstcg_217","dstcg_282","dstcg_318","dstcg_294","dstcg_039","dstcg_371","dstcg_259","dstcg_255","dstcg_269","dstcg_405","dstcg_414","dstcg_432","dstcg_396","dstcg_400","dstcg_483","dstcg_121"}, key_cards_summary="多龍巴魯托ex ×2、月月熊 赫月ex ×2、夜間擔架 ×2", source="https://limitlesstcg.com/decks/list/18917" },
            new Deck { deck_id="bolt_pon", name="猛雷鼓ex · 碧草增幅", archetype="棄能爆發", tier_weight=1.23f, core_cards=new[]{"dstcg_397","dstcg_373","dstcg_523","dstcg_253","dstcg_374","dstcg_427","dstcg_475","dstcg_402","dstcg_438","dstcg_439","dstcg_255","dstcg_370","dstcg_267","dstcg_490","dstcg_271","dstcg_484","dstcg_397","dstcg_373","dstcg_523","dstcg_253"}, key_cards_summary="猛雷鼓ex ×2、厄鬼椪 碧草面具ex ×2、古劍豹 ×2", source="https://limitlesstcg.com/decks/list/18918" },
            new Deck { deck_id="charizard_pidgeot", name="噴火龍ex · 大比鳥檢索", archetype="逆轉進化", tier_weight=1.21f, core_cards=new[]{"dstcg_435","dstcg_437","dstcg_002","dstcg_008","dstcg_020","dstcg_009","dstcg_456","dstcg_314","dstcg_473","dstcg_433","dstcg_418","dstcg_259","dstcg_268","dstcg_270","dstcg_272","dstcg_405","dstcg_435","dstcg_437","dstcg_002","dstcg_008"}, key_cards_summary="噴火龍ex ×2、大比鳥ex ×2、皮寶寶 ×1", source="https://limitlesstcg.com/decks/list/18919" },
            new Deck { deck_id="gholdengo_kiss", name="賽富豪ex · 波克基斯", archetype="手牌爆發", tier_weight=1.22f, core_cards=new[]{"dstcg_395","dstcg_477","dstcg_483","dstcg_460","dstcg_436","dstcg_456","dstcg_326","dstcg_262","dstcg_257","dstcg_269","dstcg_271","dstcg_439","dstcg_417","dstcg_449","dstcg_408","dstcg_490","dstcg_395","dstcg_477","dstcg_483","dstcg_460"}, key_cards_summary="賽富豪ex ×2、波克基斯 ×2、夜間擔架 ×2", source="https://limitlesstcg.com/decks/list/18922" },
        };
    }
}
