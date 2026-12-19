Shader "DeepSpaceYGO/YgoFoilUI"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        _Rank ("Rank", Float) = 0
        // 0=normal craft, 1=CR Collector's Rare, 2=HR Holographic Rare
        _FinishType ("Finish Type", Float) = 0
        _Tilt ("Tilt", Vector) = (0,0,0,0)
        _TimeParam ("Time", Float) = 0
        // Tightened art window (BL UV): raised yMin so grain never hits grey frame.
        _ArtRect ("Art Rect", Vector) = (0.110, 0.289, 0.890, 0.826)
        _NameRect ("Name Rect", Vector) = (0.075, 0.875, 0.835, 0.945)

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            Name "Default"
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0

            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP

            struct appdata_t
            {
                float4 vertex   : POSITION;
                float4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 vertex   : SV_POSITION;
                fixed4 color    : COLOR;
                float2 texcoord : TEXCOORD0;
                float4 worldPosition : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            fixed4 _Color;
            fixed4 _TextureSampleAdd;
            float4 _ClipRect;
            float4 _MainTex_ST;

            float _Rank;
            float _FinishType;
            float4 _Tilt;
            float _TimeParam;
            float4 _ArtRect;
            float4 _NameRect;

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float Luma(float3 c)
            {
                return dot(c, float3(0.299, 0.587, 0.114));
            }

            float3 ColorDodge(float3 baseCol, float3 blend, float w)
            {
                float3 d = saturate(baseCol / max(1e-3, 1.0 - blend * 0.92));
                return lerp(baseCol, d, saturate(w));
            }

            float3 ScreenBlend(float3 baseCol, float3 blend, float w)
            {
                float3 s = 1.0 - (1.0 - saturate(baseCol)) * (1.0 - saturate(blend));
                return lerp(baseCol, s, saturate(w));
            }

            // Narrow smoothstep AA so foil stops cleanly inside the art/name window.
            float RectMaskAA(float2 uv, float4 r, float feather)
            {
                float fx = max(1e-5, feather);
                float mx = smoothstep(0.0, fx, uv.x - r.x) * smoothstep(0.0, fx, r.z - uv.x);
                float my = smoothstep(0.0, fx, uv.y - r.y) * smoothstep(0.0, fx, r.w - uv.y);
                return mx * my;
            }

            float SoftBand(float x, float center, float width)
            {
                return saturate(1.0 - abs(x - center) / max(1e-4, width));
            }

            // Extract name-bar glyph strokes: dark (or bright) ink vs local title-bar background.
            float NameStrokeMask(float2 uv, float region)
            {
                float2 texel = max(_MainTex_TexelSize.xy, float2(1.0 / 1024.0, 1.0 / 1024.0));
                float3 c0 = tex2D(_MainTex, uv).rgb;
                float3 cL = tex2D(_MainTex, uv + float2(-texel.x * 1.25, 0)).rgb;
                float3 cR = tex2D(_MainTex, uv + float2( texel.x * 1.25, 0)).rgb;
                float3 cD = tex2D(_MainTex, uv + float2(0, -texel.y * 1.25)).rgb;
                float3 cU = tex2D(_MainTex, uv + float2(0,  texel.y * 1.25)).rgb;

                float lum = Luma(c0);
                float lumL = Luma(cL);
                float lumR = Luma(cR);
                float lumD = Luma(cD);
                float lumU = Luma(cU);
                float localAvg = (lum + lumL + lumR + lumD + lumU) * 0.2;
                float grad = abs(lumL - lumR) + abs(lumU - lumD);
                float contrast = abs(lum - localAvg) + grad * 0.55;
                float chroma = length(c0 - lum);

                // Typical YGO title: dark ink on lighter yellow/silver bar.
                float darkStroke = smoothstep(0.58, 0.18, lum) * smoothstep(0.018, 0.11, contrast);
                // Occasional light glyphs / already-foiled letters on darker bars.
                float brightStroke = smoothstep(0.42, 0.78, lum)
                    * smoothstep(0.025, 0.14, contrast)
                    * smoothstep(0.62, 0.32, localAvg);
                // Prefer structured ink over flat wash (slight chroma helps kill bar fill).
                float structure = smoothstep(0.01, 0.06, contrast + chroma * 0.35);

                return saturate(max(darkStroke, brightStroke * 0.9) * structure) * region;
            }

            // ±45° secret grain — Rank 5 银碎 (call-site can densify via UV scale).
            float SecretGrain(float2 uv, float2 tilt, float t)
            {
                float2 p = uv * float2(118.0, 164.0); // denser than prior 92×128
                float a = p.x + p.y;
                float b = p.x - p.y;
                float la = 1.0 - abs(frac(a * 0.52) - 0.5) * 22.0; // thinner strokes
                float lb = 1.0 - abs(frac(b * 0.52) - 0.5) * 22.0;
                float stroke = saturate(max(la, lb));
                stroke = stroke * stroke; // hairline emphasis
                float brk = Hash21(floor(p * 0.5) + tilt * 3.0);
                if (brk < 0.28) stroke *= 0.08; // more breaks → less mesh look
                float spark = step(0.986, Hash21(floor(p * float2(6, 11)) + t * 0.7 + tilt));
                return saturate(stroke * 0.55 + spark);
            }

            // Denser ±45° shatter for full-card SER (brighter sparks, fewer breaks).
            float SecretGrainLoud(float2 uv, float2 tilt, float t)
            {
                float2 p = uv * float2(148.0, 204.0);
                float a = p.x + p.y;
                float b = p.x - p.y;
                float la = 1.0 - abs(frac(a * 0.58) - 0.5) * 26.0;
                float lb = 1.0 - abs(frac(b * 0.58) - 0.5) * 26.0;
                float stroke = saturate(max(la, lb));
                stroke = pow(stroke, 1.35);
                float brk = Hash21(floor(p * 0.55) + tilt * 2.5);
                if (brk < 0.18) stroke *= 0.12;
                float spark = step(0.972, Hash21(floor(p * float2(7.5, 13.0)) + t * 0.85 + tilt));
                float micro = step(0.988, Hash21(floor(p * float2(19.0, 27.0)) - t * 0.4));
                return saturate(stroke * 0.72 + spark * 1.15 + micro * 0.85);
            }

            // Hairline 0°+90° cross (20th secret): dense + thin; returns line mask only.
            // Frequency ~2.4× prior; line width ~hair (was coarse “wire mesh”).
            float CleanCrossGrain(float2 uv, float2 tilt)
            {
                float2 p = (uv + tilt * 0.022) * float2(100.0, 134.0); // was 42×56
                // Wider multiplier → thinner AA hairlines (was *26).
                float hx = saturate(1.0 - abs(frac(p.x) - 0.5) * 58.0);
                float hy = saturate(1.0 - abs(frac(p.y) - 0.5) * 58.0);
                float stroke = max(hx, hy);
                // Soften so lines are glints, not solid bars.
                stroke = stroke * stroke;
                return stroke;
            }

            // Diagonal light sheet that tracks tilt + time — gates Rank-7 sparkle.
            float CrossLightSheet(float2 uv, float2 tilt, float t)
            {
                float axis = uv.x * 0.78 + uv.y * 0.62;
                float center = saturate(0.34 + tilt.x * 0.38 - tilt.y * 0.24 + frac(t * 0.16) * 0.55);
                float core = SoftBand(axis, center, 0.085);
                float halo = SoftBand(axis, center, 0.175);
                // Second faint band for richer “sweep” without always-on fill.
                float c2 = saturate(frac(center + 0.42));
                float echo = SoftBand(axis, c2, 0.10) * 0.35;
                return saturate(core * 0.78 + halo * 0.28 + echo);
            }

            // Micro diamond sparks near cross intersections (tilt/time phase).
            float CrossMicroStars(float2 uv, float2 tilt, float t)
            {
                float2 p = (uv + tilt * 0.03) * float2(100.0, 134.0);
                float2 cell = floor(p);
                float2 f = frac(p) - 0.5;
                // Near grid crossings only.
                float nearX = 1.0 - saturate(abs(f.x) * 14.0);
                float nearY = 1.0 - saturate(abs(f.y) * 14.0);
                float crossPt = nearX * nearY;
                float h = Hash21(cell + float2(17.1, 9.7));
                float phase = sin(t * (3.2 + h * 5.5) + h * 40.0 + tilt.x * 6.0 - tilt.y * 5.0);
                float twinkle = saturate(phase * 0.5 + 0.5);
                twinkle = pow(twinkle, 3.2);
                float gate = step(0.62, h); // sparse cells only
                return saturate(crossPt * twinkle * gate * (0.55 + 0.45 * Hash21(cell.yx + t)));
            }

            // Art-luminance Sobel pseudo-normal (no periodic stripes → no moiré).
            float3 ArtPseudoNormal(float2 uv)
            {
                float2 texel = max(_MainTex_TexelSize.xy, float2(1.0 / 1024.0, 1.0 / 1024.0)) * 1.6;
                float lL = Luma(tex2D(_MainTex, uv + float2(-texel.x, 0)).rgb);
                float lR = Luma(tex2D(_MainTex, uv + float2( texel.x, 0)).rgb);
                float lD = Luma(tex2D(_MainTex, uv + float2(0, -texel.y)).rgb);
                float lU = Luma(tex2D(_MainTex, uv + float2(0,  texel.y)).rgb);
                // Height scale: stronger contour response without noise amplification.
                float dx = (lR - lL) * 3.2;
                float dy = (lU - lD) * 3.2;
                return normalize(float3(-dx, -dy, 1.0));
            }

            float3 Rainbow(float2 uv, float2 tilt, float t)
            {
                float phase = uv.x * 1.15 + uv.y * 0.55 + tilt.x * 0.25 - tilt.y * 0.15 + t * 0.05;
                float hue = frac(phase * 0.55);
                float3 rgb = saturate(float3(
                    abs(hue * 6.0 - 3.0) - 1.0,
                    2.0 - abs(hue * 6.0 - 2.0),
                    2.0 - abs(hue * 6.0 - 4.0)));
                return lerp(float3(1, 1, 1), rgb, 0.42);
            }

            // High-sat spectral iridescence for secret rares (survives dark frames).
            float3 HotRainbow(float2 uv, float2 tilt, float t)
            {
                float phase = uv.x * 2.55 + uv.y * 1.85 + tilt.x * 1.05 - tilt.y * 0.72 + t * 0.14;
                float hue = frac(phase * 0.92);
                float3 rgb = saturate(float3(
                    abs(hue * 6.0 - 3.0) - 1.0,
                    2.0 - abs(hue * 6.0 - 2.0),
                    2.0 - abs(hue * 6.0 - 4.0)));
                // Keep chroma hot; slight value lift so blacks still explode.
                return saturate(rgb * 1.22 + 0.04);
            }

            // Low-sat iridescence for clean 20th cross (cold silver dominant).
            float3 ColdPrism(float2 uv, float2 tilt, float t)
            {
                float3 rb = Rainbow(uv, tilt, t);
                float3 silver = float3(0.90, 0.94, 1.0);
                return lerp(silver, rb, 0.28);
            }

            float FrameEdge(float2 uv, float width)
            {
                float e = min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y));
                return saturate(1.0 - e / max(1e-4, width));
            }

            // Full-card secret foil coverage: art 100%, frame 70–85%, text box 25–35%.
            // Does not alter _ArtRect / _NameRect — only derives weights from them.
            float CardSecretCoverage(float2 uv, float artM, float nameRegion)
            {
                float frameBand = FrameEdge(uv, 0.075);
                float cover = lerp(0.78, 0.85, saturate(frameBand * 1.4)); // outer / stars / borders
                cover = max(cover, artM); // art window = 1.0
                // Effect-text reading zone (below art, BL UV).
                float textBox = RectMaskAA(uv, float4(0.12, 0.055, 0.88, 0.285), 0.012);
                cover = lerp(cover, 0.30, textBox * (1.0 - artM));
                // Name bar: keep room for nameMask metal; mild foil wash only.
                cover = lerp(cover, 0.42, nameRegion * (1.0 - artM));
                return saturate(cover);
            }

            // Procedural tilted "20th" anniversary stamp in effect-box center.
            float Stamp20th(float2 uv, float2 tilt, float t)
            {
                // Target region ~ x:0.30–0.70, y:0.14–0.28
                float2 c = float2(0.50, 0.210);
                float2 p = uv - c;
                float ang = 0.32; // ~18°
                float ca = cos(ang), sa = sin(ang);
                p = float2(p.x * ca + p.y * sa, -p.x * sa + p.y * ca);
                p /= float2(0.175, 0.058);

                float ell = length(p * float2(1.0, 1.12));
                float oval = 1.0 - smoothstep(0.92, 1.08, ell);
                float rim = 1.0 - smoothstep(0.035, 0.095, abs(ell - 0.98));
                if (oval < 1e-3 && rim < 1e-3) return 0.0;

                // Digit "2" (left) — segment SDF
                float2 p2 = (p - float2(-0.38, 0.0)) * float2(3.6, 2.9);
                float d2 = 1e3;
                d2 = min(d2, abs(p2.y - 0.62) + step(0.55, abs(p2.x)) * 10.0); // top bar
                d2 = min(d2, abs(p2.y + 0.62) + step(0.55, abs(p2.x)) * 10.0); // bottom bar
                d2 = min(d2, abs(p2.x - 0.45) + step(0.15, p2.y) * 10.0 + step(-p2.y, 0.05) * 10.0); // right upper
                d2 = min(d2, abs(p2.x + p2.y * 0.9) * 0.7 + step(0.55, abs(p2.x + 0.1))); // diagonal
                float dig2 = 1.0 - smoothstep(0.10, 0.20, d2);

                // Digit "0" (right) — ring
                float2 p0 = (p - float2(0.32, 0.0)) * float2(3.3, 2.7);
                float r0 = abs(length(p0) - 0.55);
                float dig0 = 1.0 - smoothstep(0.07, 0.15, r0);

                // Tiny "th" bars
                float2 pth = (p - float2(0.78, 0.25)) * float2(8.0, 6.0);
                float th = (1.0 - smoothstep(0.12, 0.22, abs(pth.x))) * (1.0 - smoothstep(0.55, 0.75, abs(pth.y)));
                th += (1.0 - smoothstep(0.10, 0.20, abs(pth.x - 0.55))) * (1.0 - smoothstep(0.55, 0.75, abs(pth.y)));

                float glyph = saturate(dig2 + dig0 + th * 0.85);
                float body = saturate(rim * 1.1 + glyph * oval);

                // Angle-gated silver sheen so stamp appears while tilting.
                float sheen = SoftBand(uv.x * 0.7 + uv.y * 0.4, saturate(0.40 + tilt.x * 0.45), 0.14);
                float pulse = 0.55 + 0.45 * sheen + 0.12 * sin(t * 2.2 + tilt.y * 3.0);
                return saturate(body * pulse * 0.85);
            }

            // Wide soft specular band that tracks tilt (card-face sheen).
            float SpecularSheenBand(float2 uv, float2 tilt)
            {
                float axis = uv.x * 0.72 + uv.y * 0.58;
                float center = saturate(0.38 + tilt.x * 0.32 - tilt.y * 0.20);
                float core = SoftBand(axis, center, 0.11);
                float halo = SoftBand(axis, center, 0.20);
                return saturate(core * 0.70 + halo * 0.30);
            }

            float SheenStrengthForRank(float rank)
            {
                // New ranks: 0平卡 1银字(name) 2面闪+ 3金闪+ …
                if (rank < 1.5) return 0.0;
                if (rank < 2.5) return 0.12;   // 面闪 — visible sweep
                if (rank < 3.5) return 0.16;   // 金闪
                if (rank < 4.5) return 0.110;
                if (rank < 5.5) return 0.200; // 银碎 — stronger spectral sweep
                if (rank < 6.5) return 0.220; // 红碎
                return 0.240;                 // 金碎
            }

            void ApplyNameMetal(inout float3 rgb, float nameStroke, float nameUvX, float2 tilt, float t, float breath, float autoSweep, float rank, float finish)
            {
                if (nameStroke < 1e-4) return;

                float band = SoftBand(nameUvX, saturate(0.32 + tilt.x * 0.38 + autoSweep * 0.28), 0.065);
                float spark = step(0.991, Hash21(float2(nameUvX * 90.0 + t, tilt.y * 40.0 + rank)));

                // Special finishes: 1=CR, 2=HR, 3=GR
                if (finish > 0.5 && finish < 1.5)
                {
                    float3 cold = float3(0.92, 0.96, 1.0);
                    float3 prism = Rainbow(float2(nameUvX, 0.5), tilt, t);
                    float3 metal = lerp(cold, prism, 0.22);
                    float w = nameStroke * (0.42 + 0.50 * band);
                    rgb = lerp(rgb, metal, nameStroke * (0.55 + 0.30 * band));
                    rgb = ColorDodge(rgb, cold, w * 0.50);
                    rgb += cold * nameStroke * (band * 0.30 + spark * 0.25);
                    return;
                }
                if (finish > 1.5 && finish < 2.5)
                {
                    float3 silver = float3(0.95, 0.98, 1.0);
                    float3 prism = Rainbow(float2(nameUvX * 1.2, 0.5), tilt, t);
                    float3 metal = lerp(silver, prism, 0.35);
                    float w = nameStroke * (0.48 + 0.48 * band);
                    rgb = lerp(rgb, metal, nameStroke * (0.60 + 0.28 * band));
                    rgb = ColorDodge(rgb, silver, w * 0.55);
                    rgb += metal * nameStroke * (band * 0.32 + spark * 0.28);
                    return;
                }
                if (finish > 2.5)
                {
                    // GR: saturated gold stamp
                    float3 g0 = float3(0.722, 0.525, 0.043); // #B8860B
                    float3 g1 = float3(1.0, 0.878, 0.400);   // #FFE066
                    float3 metal = lerp(g0, g1, saturate(band * 1.25));
                    float w = nameStroke * (0.55 + 0.45 * band);
                    rgb = lerp(rgb, metal, nameStroke * (0.70 + 0.25 * band));
                    rgb = ColorDodge(rgb, g1, w * 0.55);
                    rgb += g1 * nameStroke * (band * 0.35 + spark * 0.28);
                    return;
                }

                // rank 1 银字 — cold silver name
                if (rank == 1)
                {
                    float3 silver = float3(0.88, 0.94, 1.0);
                    float w = nameStroke * (0.35 + 0.55 * band + 0.08 * breath);
                    rgb = ColorDodge(rgb, silver, w);
                    rgb += silver * nameStroke * band * (0.22 + 0.10 * breath);
                }
                // rank 2 面闪 — ordinary ink (no metal stamp); leave as-is
                else if (rank == 3)
                {
                    // 金闪 hot-stamp: #D99B26 → #FFF6C2 (high contrast on pale bars)
                    float3 goldBase = float3(0.851, 0.608, 0.149);
                    float3 goldHi = float3(1.0, 0.965, 0.761);
                    float3 gold = lerp(goldBase, goldHi, saturate(band * 1.35));
                    float w = nameStroke * (0.55 + 0.55 * band);
                    rgb = lerp(rgb, gold, nameStroke * (0.72 + 0.25 * band));
                    rgb = ColorDodge(rgb, goldHi, w * 0.60);
                    rgb += goldHi * nameStroke * band * 0.32;
                }
                else if (rank == 4)
                {
                    float3 deepGold = float3(0.72, 0.52, 0.22);
                    float3 edgeHi = float3(1.0, 0.90, 0.62);
                    float edge = saturate(band * 0.7 + spark);
                    rgb = lerp(rgb, deepGold, nameStroke * 0.42);
                    rgb += edgeHi * nameStroke * edge * (0.18 + 0.10 * breath);
                    rgb *= lerp(1.0, 0.88, nameStroke * (1.0 - edge) * 0.35);
                }
                else if (rank == 5)
                {
                    float3 cold = float3(0.92, 0.97, 1.0);
                    float grain = SecretGrain(float2(nameUvX, 0.5 + tilt.y * 0.1), tilt, t);
                    float w = nameStroke * (0.38 + 0.50 * band + 0.40 * grain);
                    rgb = ColorDodge(rgb, cold, w);
                    rgb += cold * nameStroke * (band * 0.34 + grain * 0.28 + spark * 0.40);
                }
                else if (rank == 6)
                {
                    // 20th crimson foil letters
                    float3 redA = float3(0.863, 0.149, 0.149);
                    float3 redB = float3(0.882, 0.114, 0.282);
                    float3 roseHi = float3(1.0, 0.894, 0.902);
                    float3 metal = lerp(redA, redB, 0.45 + 0.25 * band);
                    metal = lerp(metal, roseHi, saturate(band * 1.15));
                    float w = nameStroke * (0.45 + 0.50 * band);
                    rgb = lerp(rgb, metal, nameStroke * (0.62 + 0.28 * band));
                    rgb = ColorDodge(rgb, roseHi, w * 0.40);
                    rgb += roseHi * nameStroke * (band * 0.28 + spark * 0.22);
                }
                else if (rank >= 7)
                {
                    // 25th 亮金烫字: #EAB308 / #F5C542 → 高光 #FFFBEB（避免冷白）
                    float3 g0 = float3(0.918, 0.702, 0.031); // #EAB308
                    float3 gMid = float3(0.961, 0.773, 0.259); // #F5C542
                    float3 g1 = float3(1.0, 0.984, 0.922);     // #FFFBEB
                    float3 metal = lerp(g0, gMid, 0.55);
                    metal = lerp(metal, g1, saturate(band * 1.15));
                    float w = nameStroke * (0.62 + 0.48 * band);
                    rgb = lerp(rgb, metal, nameStroke * (0.82 + 0.16 * band));
                    rgb = ColorDodge(rgb, gMid, w * 0.55);
                    rgb += g1 * nameStroke * (band * 0.28 + spark * 0.22);
                }
            }

            v2f vert(appdata_t v)
            {
                v2f OUT;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.worldPosition = v.vertex;
                OUT.vertex = UnityObjectToClipPos(OUT.worldPosition);
                OUT.texcoord = TRANSFORM_TEX(v.texcoord, _MainTex);
                OUT.color = v.color * _Color;
                return OUT;
            }

            fixed4 frag(v2f IN) : SV_Target
            {
                float2 uv = IN.texcoord;
                half4 color = (tex2D(_MainTex, uv) + _TextureSampleAdd) * IN.color;
                float rank = floor(_Rank + 0.5);
                float finish = floor(_FinishType + 0.5);
                float2 tilt = clamp(_Tilt.xy, -1.0, 1.0);
                float t = _TimeParam;

                // Very narrow feather (~1–2 px on a card face).
                float artM = RectMaskAA(uv, _ArtRect, 0.0035);
                float nameRegion = RectMaskAA(uv, _NameRect, 0.0030);
                float2 artUv = (uv - _ArtRect.xy) / max(1e-4, (_ArtRect.zw - _ArtRect.xy));
                float2 nameUv = (uv - _NameRect.xy) / max(1e-4, (_NameRect.zw - _NameRect.xy));

                float autoSweep = frac(t * 0.18);
                float breath = 0.5 + 0.5 * sin(t * 2.4);
                float nameStroke = NameStrokeMask(uv, nameRegion);

                // --- Art craft by new ranks: 2面闪 3金闪 4浮雕 5银碎 6红碎 7金碎 ---
                if (rank == 2 || rank == 3)
                {
                    // 面闪 / 金闪 shared holographic wash — boosted so art clearly flows.
                    float3 rb = Rainbow(artUv + tilt * 0.10, tilt, t);
                    float sheen = SpecularSheenBand(artUv, tilt);
                    float wash = (rank == 2 ? 0.34 : 0.42) + 0.16 * breath + 0.18 * sheen;
                    color.rgb = ColorDodge(color.rgb, rb * 0.70, wash * artM);
                    color.rgb += rb * artM * (rank == 2 ? 0.085 : 0.11);
                    color.rgb += float3(0.95, 0.97, 1.0) * sheen * artM * (rank == 2 ? 0.10 : 0.14);
                }

                if (rank == 3)
                {
                    // 金闪 warm gold rim flow
                    float edge = FrameEdge(uv, 0.022);
                    float flow = SoftBand(frac(uv.x * 2.2 + uv.y + t * 0.28 + tilt.x * 0.22), 0.5, 0.16);
                    float3 gold = float3(1.0, 0.86, 0.42);
                    color.rgb = lerp(color.rgb, gold, edge * flow * (0.32 + 0.12 * breath));
                    // Extra warm gold sweep across art
                    float gSweep = SoftBand(artUv.x * 0.7 + artUv.y * 0.5, saturate(0.35 + tilt.x * 0.35), 0.14);
                    color.rgb += gold * gSweep * artM * 0.08;
                }

                if (rank == 4)
                {
                    float3 n = ArtPseudoNormal(uv);
                    float3 lightDir = normalize(float3(tilt.x * 1.25 + 0.28, tilt.y * 1.15 + 0.42, 0.88));
                    float ndotl = saturate(dot(n, lightDir));
                    float3 halfV = normalize(lightDir + float3(0.0, 0.0, 1.0));
                    float spec = pow(saturate(dot(n, halfV)), 26.0);

                    if (finish > 0.5 && finish < 1.5)
                    {
                        // CR under 浮雕
                        float relief = artM * (ndotl * 0.50 + spec * 0.95);
                        float3 cold = float3(0.86, 0.92, 1.0);
                        float3 prism = Rainbow(artUv + tilt * 0.12, tilt, t);
                        float3 facet = lerp(cold, prism, 0.34);
                        color.rgb *= lerp(1.0, 0.88, artM * (1.0 - ndotl) * 0.50);
                        color.rgb = lerp(color.rgb, ColorDodge(color.rgb, facet, 0.36), artM * ndotl * 0.42);
                        color.rgb += facet * relief * 0.26;
                        float shatter = SecretGrain(artUv * 1.15 + tilt * 0.05, tilt, t);
                        color.rgb += lerp(cold, prism, 0.45) * shatter * artM * (0.04 + 0.06 * length(tilt));
                        float edge = FrameEdge(uv, 0.020);
                        float flow = SoftBand(frac(uv.x * 2.4 + uv.y * 1.6 + t * 0.28 + tilt.x * 0.2), 0.5, 0.16);
                        float3 rim = lerp(cold, prism, flow * 0.55);
                        color.rgb = lerp(color.rgb, rim, edge * (0.22 + 0.12 * breath + 0.10 * length(tilt)));
                    }
                    else
                    {
                        float3 bronze = float3(0.72, 0.52, 0.30);
                        float3 warmHi = float3(1.0, 0.88, 0.62);
                        float relief = artM * (ndotl * 0.55 + spec * 0.85);
                        color.rgb *= lerp(1.0, 0.90, artM * (1.0 - ndotl) * 0.55);
                        color.rgb = lerp(color.rgb, ColorDodge(color.rgb, bronze, 0.28), artM * ndotl * 0.35);
                        color.rgb += warmHi * relief * 0.22;
                        float2 ac = artUv - 0.5;
                        float vignette = saturate(dot(ac, ac) * 1.35);
                        color.rgb *= lerp(1.0, 0.92, artM * vignette * 0.45);
                    }
                }

                if (rank == 5)
                {
                    if (finish > 1.5 && finish < 2.5)
                    {
                        // HR under 银碎 (unchanged craft)
                        float luma = Luma(color.rgb);
                        float3 silverBase = float3(luma, luma, luma) * float3(0.92, 0.95, 1.0);
                        color.rgb = lerp(color.rgb, silverBase, artM * 0.72);
                        float3 n = ArtPseudoNormal(uv);
                        float3 lightDir = normalize(float3(tilt.x * 1.4 + 0.2, tilt.y * 1.2 + 0.35, 0.82));
                        float ndotl = saturate(dot(n, lightDir));
                        float3 halfV = normalize(lightDir + float3(0.0, 0.0, 1.0));
                        float spec = pow(saturate(dot(n, halfV)), 18.0);
                        float phase = artUv.x * 1.8 + artUv.y * 1.1 + tilt.x * 0.55 - tilt.y * 0.4 + t * 0.22;
                        float3 holo = saturate(float3(
                            0.55 + 0.45 * sin(phase * 6.283),
                            0.55 + 0.45 * sin(phase * 6.283 + 2.094),
                            0.55 + 0.45 * sin(phase * 6.283 + 4.189)));
                        float3 spectrum = lerp(float3(0.85, 0.90, 1.0), holo, 0.75);
                        spectrum = lerp(spectrum, float3(1.0, 0.55, 0.28), saturate(sin(phase * 3.0 + tilt.y) * 0.5 + 0.15));
                        float drive = artM * (0.35 + 0.45 * ndotl + 0.55 * spec + 0.20 * length(tilt));
                        color.rgb = ColorDodge(color.rgb, spectrum, drive * 0.55);
                        color.rgb += spectrum * drive * 0.22;
                        float edge = FrameEdge(uv, 0.019);
                        color.rgb = lerp(color.rgb, spectrum, edge * (0.28 + 0.14 * breath));
                    }
                    else
                    {
                        // 银碎 SER: full-card ±45° rainbow shatter
                        float cover = CardSecretCoverage(uv, artM, nameRegion);
                        float grain = SecretGrainLoud(uv, tilt, t);
                        float light = CrossLightSheet(uv, tilt, t);
                        float3 rb = HotRainbow(uv + tilt * 0.12, tilt, t);
                        float3 cold = float3(0.88, 0.94, 1.0);
                        float3 sparkCol = lerp(cold, rb, 0.78);
                        float lit = saturate(light * 1.35 + length(tilt) * 0.35 + SpecularSheenBand(uv, tilt) * 0.55);
                        float drive = lerp(0.38, 1.15, lit); // visible idle film + strong sweep
                        float w = grain * cover * drive * (0.34 + 0.42 * lit + 0.10 * breath);
                        color.rgb = ColorDodge(color.rgb, sparkCol, w);
                        color.rgb = ScreenBlend(color.rgb, rb, grain * cover * lit * 0.28);
                        color.rgb += sparkCol * grain * cover * drive * (0.065 + 0.11 * lit);
                    }
                }

                if (rank == 6)
                {
                    // 20th 红碎: full-card 0°+90° rainbow cross + dark-red rim + 20th stamp
                    float cover = CardSecretCoverage(uv, artM, nameRegion);
                    float grain = CleanCrossGrain(uv, tilt);
                    float light = CrossLightSheet(uv, tilt, t);
                    float stars = CrossMicroStars(uv, tilt, t);
                    float3 rb = HotRainbow(uv + tilt * 0.10, tilt, t);
                    float3 sparkCol = lerp(float3(0.92, 0.95, 1.0), rb, 0.82);
                    float idle = 0.40;
                    float lit = saturate(light * (1.35 + 0.45 * length(tilt)) + stars * 1.55);
                    float drive = lerp(idle, 1.25, lit);
                    float w = grain * cover * drive * (0.14 + 0.38 * lit + 0.06 * breath);
                    color.rgb = ColorDodge(color.rgb, sparkCol, w);
                    color.rgb = ScreenBlend(color.rgb, rb, grain * cover * lit * 0.32);
                    color.rgb += sparkCol * grain * cover * drive * (0.028 + 0.090 * lit);
                    color.rgb += sparkCol * stars * cover * (0.18 + 0.22 * light);

                    float edge = FrameEdge(uv, 0.020);
                    float flow = SoftBand(frac(uv.y * 1.8 + t * 0.22 + tilt.y * 0.15), 0.5, 0.20);
                    float3 crimson = lerp(float3(0.725, 0.110, 0.110), float3(0.95, 0.42, 0.48), flow * 0.55);
                    color.rgb = lerp(color.rgb, crimson, edge * (0.28 + 0.12 * breath));

                    // Effect-box 20th anniversary steel stamp (tilt-gated silver sheen)
                    float stamp = Stamp20th(uv, tilt, t);
                    float3 stampCol = lerp(float3(0.82, 0.86, 0.92), float3(1.0, 1.0, 1.0),
                        saturate(0.35 + SpecularSheenBand(uv, tilt)));
                    color.rgb = lerp(color.rgb, stampCol, stamp * 0.22);
                    color.rgb = ColorDodge(color.rgb, stampCol, stamp * 0.18);
                }

                if (rank >= 7)
                {
                    if (finish > 2.5)
                    {
                        // GR 黄金闪: thick gold metal wrap + soft gold art sheen
                        float3 g0 = float3(0.722, 0.525, 0.043);
                        float3 g1 = float3(1.0, 0.878, 0.400);
                        float edge = FrameEdge(uv, 0.028);
                        float artEdge = FrameEdge(artUv, 0.06) * artM;
                        float flow = SoftBand(frac(uv.x * 1.6 + uv.y * 1.2 + t * 0.25 + tilt.x * 0.3), 0.5, 0.18);
                        float3 gold = lerp(g0, g1, saturate(flow + length(tilt) * 0.25));
                        color.rgb = lerp(color.rgb, gold, edge * (0.55 + 0.20 * breath));
                        color.rgb = lerp(color.rgb, gold, artEdge * (0.28 + 0.12 * breath));
                        float sheen = SpecularSheenBand(artUv, tilt);
                        color.rgb += g1 * sheen * artM * 0.12;
                        color.rgb = ColorDodge(color.rgb, g1 * 0.55, artM * sheen * 0.18);
                    }
                    else
                    {
                        // 25th 金碎: full-card rainbow cross + champagne gold refraction
                        float cover = CardSecretCoverage(uv, artM, nameRegion);
                        float grain = CleanCrossGrain(uv, tilt);
                        float light = CrossLightSheet(uv, tilt, t);
                        float stars = CrossMicroStars(uv, tilt, t);
                        float3 champagne = float3(0.992, 0.878, 0.278); // #FDE047
                        float3 rb = HotRainbow(uv + tilt * 0.10, tilt, t);
                        float3 sparkCol = lerp(rb, champagne, 0.42);
                        float idle = 0.42;
                        float lit = saturate(light * (1.40 + 0.48 * length(tilt)) + stars * 1.6);
                        float drive = lerp(idle, 1.30, lit);
                        float w = grain * cover * drive * (0.16 + 0.42 * lit + 0.06 * breath);
                        color.rgb = ColorDodge(color.rgb, sparkCol, w);
                        color.rgb = ScreenBlend(color.rgb, lerp(rb, champagne, 0.35), grain * cover * lit * 0.34);
                        color.rgb += sparkCol * grain * cover * drive * (0.032 + 0.100 * lit);
                        color.rgb += sparkCol * stars * cover * (0.20 + 0.24 * light);

                        // 暗金→亮金流光细边: #B45309 → #FDE047
                        float edge = FrameEdge(uv, 0.022);
                        float flow = SoftBand(frac(uv.y * 1.8 + t * 0.22 + tilt.y * 0.15), 0.5, 0.18);
                        float3 rimLo = float3(0.706, 0.325, 0.035); // #B45309
                        float3 rimHi = champagne;
                        float3 darkGold = lerp(rimLo, rimHi, saturate(flow * 0.85 + length(tilt) * 0.22));
                        color.rgb = lerp(color.rgb, darkGold, edge * (0.42 + 0.16 * breath));
                    }
                }

                // --- Name strokes only (true foil letters) ---
                if (rank >= 2)
                    ApplyNameMetal(color.rgb, nameStroke, nameUv.x, tilt, t, breath, autoSweep, rank, finish);

                // --- Tilt-tracking specular sheen (rank-graded; never leaves card) ---
                float sheenStr = SheenStrengthForRank(rank);
                if (sheenStr > 1e-4)
                {
                    float cardIn = saturate(1.0 - FrameEdge(uv, 0.012));
                    float sheen = SpecularSheenBand(uv, tilt) * sheenStr * cardIn;
                    // Secret rares: spectral sweep instead of cold-white wash.
                    float3 sheenCol = (rank >= 5.5)
                        ? HotRainbow(uv + tilt * 0.08, tilt, t)
                        : float3(0.95, 0.97, 1.0);
                    if (rank >= 6.5 && !(finish > 2.5))
                        sheenCol = lerp(sheenCol, float3(0.992, 0.878, 0.278), 0.35);
                    color.rgb = ColorDodge(color.rgb, sheenCol, sheen * ((rank >= 5.5) ? 0.70 : 0.55));
                    color.rgb += sheenCol * sheen * ((rank >= 5.5) ? 0.16 : 0.12);
                }

                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                #endif

                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - 0.001);
                #endif

                return color;
            }
            ENDCG
        }
    }
}
