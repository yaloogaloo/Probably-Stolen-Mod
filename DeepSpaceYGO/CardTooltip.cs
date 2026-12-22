using System.Text;

namespace DeepSpaceYGO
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
            Status.Hot => "冠军卡",
            Status.Cold => "冷门卡",
            Status.Banned => "禁卡",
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
            string cat = string.IsNullOrEmpty(card.Category) ? "效果" : card.Category;
            builder.AddLine($"[标签] {card.DisplayRarity}", true, RenderHandler.ColorPalette.LightCyan);
            builder.AddLine($"[标签] {cat}", true, RenderHandler.ColorPalette.LightCyan);
            string trend = TrendTag(status);
            if (!string.IsNullOrEmpty(trend))
                builder.AddLine($"[标签] {trend}", true, TrendPalette(status));
            string series = string.IsNullOrEmpty(card.Series) ? "深空卡牌" : card.Series;
            builder.AddLine($"系列：{series}", true, RenderHandler.ColorPalette.VeryLightGray);
        }

        /// <summary>
        /// 构建卡册卡槽使用的统一 TMP 富文本 Tooltip，与实体卡原版排版逐行一致。
        /// </summary>
        internal static string BuildRichText(Card card, Status status, int price)
        {
            if (card == null) return "";
            string series = string.IsNullOrEmpty(card.Series) ? "深空卡牌" : card.Series;
            var sb = new StringBuilder(192);
            sb.Append("<color=").Append(TitleWhiteHex).Append('>').Append(card.Name).Append("</color>\n");
            sb.Append("<color=").Append(TypeCyanHex).Append(CardPool.Rank(card)>=4 ? ">[卡牌] [奢侈品]</color>\n" : ">[卡牌]</color>\n");
            sb.Append("<color=").Append(ValueGreenHex).Append(">预估价值：").Append(price)
              .Append("，基础价值：").Append(card.BasePrice).Append("</color>\n");
            string cat = string.IsNullOrEmpty(card.Category) ? "效果" : card.Category;
            sb.Append("<color=").Append(TypeCyanHex).Append(">[标签] ").Append(card.DisplayRarity).Append("</color>\n");
            sb.Append("<color=").Append(TypeCyanHex).Append(">[标签] ").Append(cat).Append("</color>");
            string trend = TrendTag(status);
            if (!string.IsNullOrEmpty(trend))
                sb.Append("\n<color=").Append(TrendHex(status)).Append(">[标签] ").Append(trend).Append("</color>");
            sb.Append("\n<color=").Append(SeriesHex).Append(">系列：").Append(series).Append("</color>");
            if (!string.IsNullOrWhiteSpace(card.Description))
                sb.Append("\n<i><color=").Append(FlavorGrayHex).Append('>').Append(card.Description.Trim()).Append("</color></i>");
            return sb.ToString();
        }
    }
}
