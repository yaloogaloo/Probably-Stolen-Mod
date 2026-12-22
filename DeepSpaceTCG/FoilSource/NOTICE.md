Foil assets and CSS © 2022 Simon Goellner (@simeydotme), GPL-3.0, see LICENSE.
https://github.com/simeydotme/pokemon-cards-css/tree/acb1197633e749a1fba4412231db2f6581586d00/public
Original img files, css/cards.css and selected css/cards/*.css included. grain.png is an RGB24 conversion of grain.webp via FFmpeg.
PtcgFoilUI.shader is a modified Unity UI implementation. Build.ps1 and BuildFoil.cs.txt build the Win64 material and its dependencies from the project root. Requires Unity 2021.3.45f2 and Textures/cards/dstcg_033.png for the GPU check.
R uses a conservative fixed artwork rectangle. SR–UR approximate embossing with luminance gradients. No per-print foil masks. Color strengths, scales and compositing order are adapted for single-pass UI. Reverse and HR are absent from the current card pool.
