# 替换 Foil 贴图说明（零改代码）

**本机仓库未找到外部开源 Foil/Glitter PNG**；当前文件由 `generate_foil_textures.py` 生成。
把更好的开源 / 实卡扫描 PNG **同名覆盖**到：

`DeepSpaceYGO/UnityFoilBuilder/Assets/Textures/Foil/`

然后用 Unity `2021.3.45f2` 重新执行 `BuildYgoFoilBundle.BuildBatch`。

| 文件 | 用途 | 建议规格 |
|------|------|----------|
| `foil_secret_cross.png` | Rank 6/7 十字箔膜 | 无缝 1024²+，细密 0°+90°，Wrap=Repeat |
| `foil_secret_diag.png` | Rank 5 银碎斜箔 | 无缝 1024²+，±45°，Wrap=Repeat |
| `foil_sparkle_noise.png` | 碎钻星点（RGB=三相） | 高对比离散亮点，勿糊成灰噪 |
| `foil_rainbow_lut.png` | 薄膜干涉彩虹 LUT | 宽色带（如 1024×16），**禁止**整卡斜光柱图 |
| `stamp_20th.png` / `stamp_25th.png` | 可选钢印 | 透明底；删除则不画 |
