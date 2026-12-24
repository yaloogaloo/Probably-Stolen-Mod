using System;
using HarmonyLib;

namespace DeepSpaceTCG
{
    internal static class ChristmasEvent
    {
        internal const string GiftId = "gift";
        internal const string ContentTag = "deep_space_tcg.sr_christmas_gift";
        internal const string Flag1224 = "christmas_2026_1224_sent";
        internal const string Flag1225 = "christmas_2026_1225_sent";
        internal static Func<DateTime> Clock = () => DateTime.Now;

        internal static int TodayKey()
        {
            var now = Clock();
            if (now.Month != 12) return 0;
            if (now.Day == 24) return 1224;
            if (now.Day == 25) return 1225;
            return 0;
        }

        internal static string Flag(int key) =>
            key == 1224 ? Flag1224 : key == 1225 ? Flag1225 : null;

        internal static bool Due(int key, bool sent1224, bool sent1225) =>
            key == 1224 && !sent1224 || key == 1225 && !sent1225;

        internal static string[] Lines(int key) =>
            key == 1224
                ? new[] { "马上圣诞了，送你的礼物", "另外，菜鸟，干的不赖嘛，继续加油。" }
                : key == 1225
                    ? new[] { "圣诞快乐。你可以期待一下里面是什么。" }
                    : Array.Empty<string>();

        internal static bool IsTaggedGift(GameItem gift) =>
            gift != null && gift.IsTag(ContentTag);

        internal static GameItem MakeGift()
        {
            var gift = DirectoryMaster.Item(GiftId);
            if (gift == null) return null;
            gift.EnableTag(ContentTag, false);
            return gift;
        }

        // Vanilla gifts roll contents inside OpenGift. Tagged mentor gifts keep the
        // original item definition and activate callbacks; only the rolled content
        // of that tagged instance is replaced with one SR booster.
        internal static bool TryOpenTaggedGift(GameItem gift)
        {
            if (!IsTaggedGift(gift)) return false;
            var parent = gift.parentInventory;
            var pack = ModHelper.SpawnItem(Market.SrPack);
            if (pack == null) return true;
            try { PaperUIManager.Instance?.audioSourcePickup?.Play(); } catch (Exception) { }
            gift.Destroy();
            GeneralHelper.SetItemOwned(pack);
            if (parent != null) GraphUtils.EmporiumTryAdd(parent, pack);
            else GraphUtils.EmporiumTryAdd(pack);
            return true;
        }
    }

    public sealed partial class Entry
    {
        [HarmonyPatch(typeof(XmasHelper), "OpenGift")]
        private static class ChristmasGiftOpen
        {
            private static bool Prefix(GameItem __0) =>
                !ChristmasEvent.TryOpenTaggedGift(__0);
        }

        private bool ChristmasSent(int key)
        {
            string flag = ChristmasEvent.Flag(key);
            return flag != null && ModHelper.GetModDataBool(id, flag, false);
        }

        private bool ChristmasDue()
        {
            int key = ChristmasEvent.TodayKey();
            return ChristmasEvent.Due(key, ChristmasSent(1224), ChristmasSent(1225));
        }

        private void MarkChristmasSent(int key)
        {
            string flag = ChristmasEvent.Flag(key);
            if (flag != null) ModHelper.SetModDataBool(id, flag, true);
        }

        internal static Dialogue ChristmasLines(int key, Action<Dialogue, string> setText, Action finish)
        {
            var lines = ChristmasEvent.Lines(key);
            if (lines.Length == 0) return null;
            var first = new Dialogue();
            setText(first, lines[0]);
            Dialogue last = first;
            for (int i = 1; i < lines.Length; i++)
            {
                last = last.NextDialogue();
                setText(last, lines[i]);
            }
            last.SetEndAction(finish);
            return first;
        }

        private bool TryGiveChristmasGift()
        {
            int key = ChristmasEvent.TodayKey();
            if (!ChristmasEvent.Due(key, ChristmasSent(1224), ChristmasSent(1225))) return false;
            var store = EmporiumEntry.Instance;
            if (store == null) return false;
            if (!PlaceGift(ChristmasEvent.MakeGift(), store.invElement, store.frontInvinvElement))
                return false;
            MarkChristmasSent(key);
            log.Log("TCG christmas gift delivered: " + ChristmasEvent.GiftId + " -> " + Market.SrPack);
            return true;
        }
    }
}
