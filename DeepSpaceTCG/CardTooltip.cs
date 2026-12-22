using System.Text;

namespace DeepSpaceTCG
{
    /// <summary>
    /// 统一实体卡（ModHook.OnCreateTooltipLate + flavorText）、卡册卡槽的原生 Tooltip 排版与配色。
    /// 色值严格对齐原版 RenderHandler.ColorPalette。
    /// </summary>
    internal static class CardTooltip
    {
        private const string TitleWhiteHex = "#ffffff";
        private const string TypeCyanHex = "#42a2aa";     // RenderHandler.ColorPalette.LightCyan
        private const string ValueGreenHex = "#42a28b";   // RenderHandler.ColorPalette.LightTurquoise
        private const string HotHex = "#b8855a";          // RenderHandler.ColorPalette.LightOrange
        private const string ColdHex = "#429cbd";         // RenderHandler.ColorPalette.LightBlue
        private const string BannedHex = "#c07d7d";       // RenderHandler.ColorPalette.LightRed
        private const string SeriesHex = "#a8becf";       // RenderHandler.ColorPalette.VeryLightGray
        private const string FlavorGrayHex = "#88948a";   // RenderHandler.ColorPalette.Gray

        internal static string TrendTag(Status status) => status switch
        {
            Status.Hot => L.Ui("CardTooltip.hot"),
            Status.Cold => L.Ui("CardTooltip.cold"),
            Status.Banned => L.Ui("CardTooltip.banned"),
            _ => null
        };

        private static RenderHandler.ColorPalette TrendPalette(Status status) => status switch
        {
            Status.Hot => RenderHandler.ColorPalette.LightOrange,
            Status.Cold => RenderHandler.ColorPalette.LightBlue,
            Status.Banned => RenderHandler.ColorPalette.LightRed,
            _ => RenderHandler.ColorPalette.LightCyan
        };

        private static string TrendHex(Status status) => status switch
        {
            Status.Hot => HotHex,
            Status.Cold => ColdHex,
            Status.Banned => BannedHex,
            _ => TypeCyanHex
        };

        /// <summary>
        /// 为实体卡原生 Tooltip（第 1-3 行已由原版绘制：卡名、[卡牌]、预估价值/基础价值）追加第 4 行起的多标签与收录系列；
        /// 描述文本由 item.flavorText 交原版以灰字斜体自动渲染在最底部。
        /// </summary>
        internal static void AppendEntityLines(RichTextBuilder builder, Card card, Status status)
        {
            if (builder == null || card == null) return;
            builder.AddLine(L.F("CardTooltip.gradeTag",L.Grade(card.Rarity)), true, RenderHandler.ColorPalette.LightCyan);
            string trend = TrendTag(status);
            if (!string.IsNullOrEmpty(trend))
                builder.AddLine(L.F("CardTooltip.trendTag",trend), true, TrendPalette(status));
            string series = string.IsNullOrEmpty(card.DisplaySeries) ? L.Ui("CardTooltip.fallback") : card.DisplaySeries;
            builder.AddLine(L.F("CardTooltip.series",series), true, RenderHandler.ColorPalette.VeryLightGray);
        }

        /// <summary>
        /// 构建卡册卡槽使用的统一 TMP 富文本 Tooltip，与实体卡原版排版逐行一致。
        /// </summary>
        internal static string BuildRichText(Card card, Status status, int price)
        {
            if (card == null) return "";
            string series = string.IsNullOrEmpty(card.DisplaySeries) ? L.Ui("CardTooltip.fallback") : card.DisplaySeries;
            var sb = new StringBuilder(192);
            sb.Append("<color=").Append(TitleWhiteHex).Append('>').Append(card.DisplayName).Append("</color>\n");
            sb.Append("<color=").Append(TypeCyanHex).Append(CardPool.Rank(card)>=5 ? ">"+L.Ui("CardTooltip.luxury")+ "</color>\n" : ">"+L.Ui("CardTooltip.card")+ "</color>\n");
            sb.Append("<color=").Append(ValueGreenHex).Append(">"+L.Ui("CardTooltip.estimated")).Append(price)
              .Append(L.Ui("CardTooltip.base")).Append(card.BasePrice).Append("</color>\n");
            sb.Append("<color=").Append(TypeCyanHex).Append(">"+L.Ui("CardTooltip.tag")).Append(L.Grade(card.Rarity)).Append("</color>");
            string trend = TrendTag(status);
            if (!string.IsNullOrEmpty(trend))
                sb.Append("\n<color=").Append(TrendHex(status)).Append(">"+L.Ui("CardTooltip.tag")).Append(trend).Append("</color>");
            sb.Append("\n<color=").Append(SeriesHex).Append(">"+L.Ui("CardTooltip.seriesPrefix")).Append(series).Append("</color>");
            if (!string.IsNullOrWhiteSpace(card.DisplayDescription))
                sb.Append("\n<i><color=").Append(FlavorGrayHex).Append('>').Append(card.DisplayDescription.Trim()).Append("</color></i>");
            return sb.ToString();
        }
    }
}
