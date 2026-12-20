Shader "DeepSpaceYGO/YgoFoilUI"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)

        // Rank: 0平卡 1银字 2面闪 3金闪 4浮雕 5银碎 6红碎 7金碎
        _Rank ("Rank", Float) = 0
        // Finish: 0=none 1=CR 2=HR 3=GR
        _FinishType ("Finish Type", Float) = 0
        _Tilt ("Tilt", Vector) = (0,0,0,0)
        _TimeParam ("Time", Float) = 0
        _ArtRect ("Art Rect", Vector) = (0.110, 0.289, 0.890, 0.826)
        _NameRect ("Name Rect", Vector) = (0.075, 0.875, 0.835, 0.945)

        // Real OSS foil slots (MSE201 / holo-card-studio / OCG LUT).
        _FoilCross ("Secret Foil (secretfoil)", 2D) = "black" {}
        _FoilDiag ("20th / Parallel Foil", 2D) = "black" {}
        _FoilSparkle ("Glitter / Sparkle", 2D) = "black" {}
        _FoilGrain ("Grain Carrier", 2D) = "black" {}
        _FoilGold ("Gold Foil", 2D) = "black" {}
        _FoilRainbow ("Rainbow LUT", 2D) = "white" {}
        _StampTex ("Stamp (optional)", 2D) = "black" {}
        _StampEnabled ("Stamp Enabled", Float) = 0
        _StampRect ("Stamp Rect", Vector) = (0.28, 0.12, 0.72, 0.30)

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

            #pragma multi_compile _ UNITY_UI_CLIP_RECT
            #pragma multi_compile _ UNITY_UI_ALPHACLIP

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

            sampler2D _FoilCross;
            float4 _FoilCross_ST;
            sampler2D _FoilDiag;
            float4 _FoilDiag_ST;
            sampler2D _FoilSparkle;
            float4 _FoilSparkle_ST;
            sampler2D _FoilGrain;
            float4 _FoilGrain_ST;
            sampler2D _FoilGold;
            float4 _FoilGold_ST;
            sampler2D _FoilRainbow;
            sampler2D _StampTex;
            float _StampEnabled;
            float4 _StampRect;

            float Luma(float3 c) { return dot(c, float3(0.299, 0.587, 0.114)); }

            float3 ColorDodge(float3 baseCol, float3 blend, float w)
            {
                float3 d = saturate(baseCol / max(1e-3, 1.0 - blend * 0.90));
                return lerp(baseCol, d, saturate(w));
            }

            float3 ScreenBlend(float3 baseCol, float3 blend, float w)
            {
                float3 s = 1.0 - (1.0 - saturate(baseCol)) * (1.0 - saturate(blend));
                return lerp(baseCol, s, saturate(w));
            }

            // SoftLight — restrained foil overlay (never ColorDodge on full-card Rank 5/6/7).
            float3 SoftLight(float3 baseCol, float3 blend, float w)
            {
                float3 b = saturate(baseCol);
                float3 l = saturate(blend);
                float3 soft = lerp(
                    2.0 * b * l + b * b * (1.0 - 2.0 * l),
                    sqrt(max(b, 1e-4)) * (2.0 * l - 1.0) + 2.0 * b * (1.0 - l),
                    step(0.5, l));
                return lerp(baseCol, soft, saturate(w));
            }

            // CSS Color blend: keep luminosity of base, take hue/sat of blend.
            // OCG secret-rare step 1: Color(BW_foil, rainbow).
            float3 BlendColorMode(float3 baseCol, float3 blend)
            {
                float lb = Luma(baseCol);
                float lc = Luma(blend);
                return saturate(blend * (lb / max(lc, 1e-3)));
            }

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

            float FrameEdge(float2 uv, float width)
            {
                float e = min(min(uv.x, 1.0 - uv.x), min(uv.y, 1.0 - uv.y));
                return saturate(1.0 - e / max(1e-4, width));
            }

            float NameStrokeMask(float2 uv, float region)
            {
                float2 texel = max(_MainTex_TexelSize.xy, float2(1.0 / 1024.0, 1.0 / 1024.0));
                float3 c0 = tex2D(_MainTex, uv).rgb;
                float3 cL = tex2D(_MainTex, uv + float2(-texel.x * 1.25, 0)).rgb;
                float3 cR = tex2D(_MainTex, uv + float2( texel.x * 1.25, 0)).rgb;
                float3 cD = tex2D(_MainTex, uv + float2(0, -texel.y * 1.25)).rgb;
                float3 cU = tex2D(_MainTex, uv + float2(0,  texel.y * 1.25)).rgb;
                float lum = Luma(c0);
                float localAvg = (lum + Luma(cL) + Luma(cR) + Luma(cD) + Luma(cU)) * 0.2;
                float grad = abs(Luma(cL) - Luma(cR)) + abs(Luma(cU) - Luma(cD));
                float contrast = abs(lum - localAvg) + grad * 0.55;
                float chroma = length(c0 - lum);
                float darkStroke = smoothstep(0.58, 0.18, lum) * smoothstep(0.018, 0.11, contrast);
                float brightStroke = smoothstep(0.42, 0.78, lum) * smoothstep(0.025, 0.14, contrast)
                    * smoothstep(0.62, 0.32, localAvg);
                float structure = smoothstep(0.01, 0.06, contrast + chroma * 0.35);
                return saturate(max(darkStroke, brightStroke * 0.9) * structure) * region;
            }

            float3 ArtPseudoNormal(float2 uv)
            {
                float2 texel = max(_MainTex_TexelSize.xy, float2(1.0 / 1024.0, 1.0 / 1024.0)) * 1.6;
                float lL = Luma(tex2D(_MainTex, uv + float2(-texel.x, 0)).rgb);
                float lR = Luma(tex2D(_MainTex, uv + float2( texel.x, 0)).rgb);
                float lD = Luma(tex2D(_MainTex, uv + float2(0, -texel.y)).rgb);
                float lU = Luma(tex2D(_MainTex, uv + float2(0,  texel.y)).rgb);
                float dx = (lR - lL) * 2.6;
                float dy = (lU - lD) * 2.6;
                return normalize(float3(-dx, -dy, 1.0));
            }

            float3 SampleRainbowLUT(float phase)
            {
                return tex2D(_FoilRainbow, float2(saturate(frac(phase)), 0.5)).rgb;
            }

            float2 FoilUV(float2 uv, float2 tilt, float scale)
            {
                return uv * scale + tilt * 0.045;
            }

            // Dual-layer glitter (holo-card-studio style) — tilt-gated only, no time sweep.
            float SampleSparkle(float2 uv, float2 tilt)
            {
                float2 dir = normalize(tilt + float2(0.001, 0.001));
                float3 a = tex2D(_FoilSparkle, FoilUV(uv, tilt, 4.2)).rgb;
                float3 b = tex2D(_FoilSparkle, FoilUV(uv + float2(0.037, -0.029), -tilt, 5.1)).rgb;
                float gateR = saturate(0.10 + 1.25 * abs(dir.x));
                float gateG = saturate(0.10 + 1.25 * abs(dir.y));
                float gateB = saturate(0.08 + 1.35 * length(tilt));
                float hotA = max(a.r * gateR, max(a.g * gateG, a.b * gateB));
                float hotB = max(b.g * gateR, max(b.b * gateG, b.r * gateB));
                return saturate(max(hotA, hotB * 0.92) * (0.40 + 1.35 * length(tilt)));
            }

            float SecretCoverage(float2 uv, float artM, float nameRegion)
            {
                float frameBand = FrameEdge(uv, 0.085);
                float cover = lerp(0.88, 1.0, saturate(frameBand * 1.5));
                cover = max(cover, artM);
                float textBox = RectMaskAA(uv, float4(0.12, 0.055, 0.88, 0.285), 0.012);
                cover = lerp(cover, 0.42, textBox * (1.0 - artM));
                cover = lerp(cover, 0.50, nameRegion * (1.0 - artM));
                return saturate(cover);
            }

            // Rank 5/6/7 restrained foil: SoftLight + tilt-gated mask only.
            // Banned: ColorDodge full-card, ApplyOcgSpotlight, thick rainbow beams (0.1.19 wash).
            void ApplyRestrainedFoil(
                inout float3 rgb,
                float2 uv,
                float2 tilt,
                float artM,
                float nameRegion,
                sampler2D foilMap,
                float foilScale,
                float strength,
                float3 accent)
            {
                float cover = SecretCoverage(uv, artM, nameRegion);
                float textBox = RectMaskAA(uv, float4(0.12, 0.055, 0.88, 0.285), 0.012);
                cover *= lerp(1.0, 0.32, textBox);

                float3 foilRgb = tex2D(foilMap, FoilUV(uv, tilt, foilScale)).rgb;
                float foil = Luma(foilRgb);
                float grain = Luma(tex2D(_FoilGrain, FoilUV(uv, tilt * 0.75, 6.8)).rgb);
                float spark = SampleSparkle(uv, tilt) * 0.50;

                float tiltGate = saturate(0.18 + length(tilt) * 1.20);
                float inkProtect = smoothstep(0.06, 0.42, Luma(rgb));

                float phase = uv.x * 0.48 + uv.y * 0.22 + tilt.x * 0.38 - tilt.y * 0.26;
                float3 rainbow = SampleRainbowLUT(phase);
                float3 tinted = BlendColorMode(foilRgb, lerp(accent, rainbow, 0.50));

                float mask = saturate(foil * 0.62 + grain * 0.14 + spark * 0.24)
                    * cover * tiltGate * inkProtect;

                rgb = SoftLight(rgb, tinted, mask * strength * 0.20);
                rgb += accent * spark * mask * strength * 0.055;
                rgb += rainbow * spark * mask * strength * 0.035;
            }

            void ApplyNameMetal(inout float3 rgb, float nameStroke, float nameUvX, float2 tilt, float rank, float finish)
            {
                if (nameStroke < 1e-4) return;
                float band = SoftBand(nameUvX, saturate(0.35 + tilt.x * 0.40), 0.07);
                float3 lut = SampleRainbowLUT(nameUvX * 0.55 + tilt.x * 0.20);

                if (finish > 0.5 && finish < 1.5)
                {
                    float3 cold = float3(0.92, 0.96, 1.0);
                    float3 metal = lerp(cold, lut, 0.18);
                    rgb = lerp(rgb, metal, nameStroke * (0.70 + 0.22 * band));
                    rgb = ColorDodge(rgb, cold, nameStroke * (0.40 + 0.35 * band));
                    return;
                }
                if (finish > 1.5 && finish < 2.5)
                {
                    float3 silver = float3(0.95, 0.98, 1.0);
                    float3 metal = lerp(silver, lut, 0.28);
                    rgb = lerp(rgb, metal, nameStroke * (0.72 + 0.20 * band));
                    rgb = ColorDodge(rgb, silver, nameStroke * (0.45 + 0.30 * band));
                    return;
                }
                if (finish > 2.5)
                {
                    float3 g0 = float3(0.85, 0.58, 0.06);
                    float3 g1 = float3(1.0, 0.90, 0.40);
                    float3 metal = lerp(g0, g1, saturate(band * 1.2));
                    rgb = lerp(rgb, metal, nameStroke * (0.82 + 0.14 * band));
                    rgb = ColorDodge(rgb, g1, nameStroke * (0.50 + 0.28 * band));
                    return;
                }

                if (rank < 1.5)
                {
                    float3 silver = float3(0.88, 0.94, 1.0);
                    rgb = ColorDodge(rgb, silver, nameStroke * (0.40 + 0.45 * band));
                    rgb += silver * nameStroke * band * 0.18;
                }
                else if (rank > 2.5 && rank < 3.5)
                {
                    float3 goldBase = float3(0.85, 0.61, 0.15);
                    float3 goldHi = float3(1.0, 0.96, 0.76);
                    float3 gold = lerp(goldBase, goldHi, saturate(band * 1.3));
                    rgb = lerp(rgb, gold, nameStroke * (0.78 + 0.18 * band));
                    rgb = ColorDodge(rgb, goldHi, nameStroke * (0.45 + 0.30 * band));
                }
                else if (rank > 4.5 && rank < 5.5)
                {
                    // Rank 5: cold silver foil lettering (no rainbow LUT — bleed-stop)
                    float3 silver = float3(0.88, 0.93, 1.0);
                    float3 silverHi = float3(0.96, 0.98, 1.0);
                    float3 metal = lerp(silver, silverHi, saturate(band * 1.2));
                    rgb = lerp(rgb, metal, nameStroke * (0.78 + 0.16 * band));
                }
                else if (rank > 5.5 && rank < 6.5)
                {
                    // Rank 6: bright crimson metal lettering (no ColorDodge wash)
                    float3 redA = float3(0.86, 0.12, 0.16);
                    float3 rose = float3(0.98, 0.55, 0.58);
                    float3 metal = lerp(redA, rose, saturate(band * 1.15));
                    rgb = lerp(rgb, metal, nameStroke * (0.86 + 0.10 * band));
                }
                else if (rank >= 6.5)
                {
                    // Rank 7: saturated bright-gold metal lettering (no ColorDodge wash)
                    float3 g0 = float3(0.92, 0.68, 0.10);
                    float3 g1 = float3(1.0, 0.92, 0.55);
                    float3 metal = lerp(g0, g1, saturate(band * 1.15));
                    rgb = lerp(rgb, metal, nameStroke * (0.88 + 0.08 * band));
                }
            }

            void ApplyStampTex(inout float3 rgb, float2 uv, float2 tilt)
            {
                if (_StampEnabled < 0.5) return;
                float stampM = RectMaskAA(uv, _StampRect, 0.008);
                if (stampM < 1e-4) return;
                float2 local = (uv - _StampRect.xy) / max(1e-4, (_StampRect.zw - _StampRect.xy));
                local += tilt * 0.02;
                float4 st = tex2D(_StampTex, local);
                float a = st.a * stampM;
                if (a < 1e-3) return;
                float sheen = SoftBand(uv.x * 0.7 + uv.y * 0.4, saturate(0.42 + tilt.x * 0.45), 0.16);
                float3 metal = lerp(st.rgb, float3(1.0, 1.0, 1.0), sheen * 0.45);
                float w = a * (0.38 + 0.42 * sheen + 0.18 * length(tilt));
                rgb = lerp(rgb, metal, w);
                rgb = ColorDodge(rgb, metal, a * (0.22 + 0.35 * sheen));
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
                // _TimeParam kept for API compat — unused for foil motion (tilt-only).

                float artM = RectMaskAA(uv, _ArtRect, 0.0035);
                float nameRegion = RectMaskAA(uv, _NameRect, 0.0030);
                float2 artUv = (uv - _ArtRect.xy) / max(1e-4, (_ArtRect.zw - _ArtRect.xy));
                float2 nameUv = (uv - _NameRect.xy) / max(1e-4, (_NameRect.zw - _NameRect.xy));
                float nameStroke = NameStrokeMask(uv, nameRegion);

                // Rank 0: passthrough
                if (rank < 0.5)
                {
                    #ifdef UNITY_UI_CLIP_RECT
                    color.a *= UnityGet2DClipping(IN.worldPosition.xy, _ClipRect);
                    #endif
                    #ifdef UNITY_UI_ALPHACLIP
                    clip(color.a - 0.001);
                    #endif
                    return color;
                }

                // Rank 2 / 3: restrained art sheen from LUT (tilt-only)
                if (rank > 1.5 && rank < 3.5)
                {
                    float phase = artUv.x * 0.55 + artUv.y * 0.35 + tilt.x * 0.28 - tilt.y * 0.18;
                    float3 lut = SampleRainbowLUT(phase);
                    float sheen = SoftBand(artUv.x * 0.7 + artUv.y * 0.5, saturate(0.40 + tilt.x * 0.35), 0.14);
                    float wash = (rank < 2.5 ? 0.22 : 0.30) + 0.12 * sheen;
                    color.rgb = ColorDodge(color.rgb, lut * 0.85, wash * artM);
                    color.rgb += lut * artM * sheen * (rank < 2.5 ? 0.06 : 0.09);
                }

                if (rank > 2.5 && rank < 3.5)
                {
                    float edge = FrameEdge(uv, 0.020);
                    float3 gold = float3(1.0, 0.86, 0.42);
                    float flow = SoftBand(frac(uv.x * 1.8 + uv.y + tilt.x * 0.35), 0.5, 0.18);
                    color.rgb = lerp(color.rgb, gold, edge * flow * 0.28);
                }

                // Rank 4: UTR from git f3a8d1a (pre-TextureDriven); CR overlays OSS foil on rim.
                if (rank > 3.5 && rank < 4.5)
                {
                    float3 n = ArtPseudoNormal(uv);
                    float3 lightDir = normalize(float3(tilt.x * 1.25 + 0.28, tilt.y * 1.15 + 0.42, 0.88));
                    float ndotl = saturate(dot(n, lightDir));
                    float3 halfV = normalize(lightDir + float3(0.0, 0.0, 1.0));
                    float spec = pow(saturate(dot(n, halfV)), 26.0);

                    if (finish > 0.5 && finish < 1.5)
                    {
                        // CR on top of relief — OSS foil rim (no procedural SecretGrain).
                        float relief = artM * (ndotl * 0.50 + spec * 0.95);
                        float3 cold = float3(0.86, 0.92, 1.0);
                        float3 lut = SampleRainbowLUT(artUv.x * 0.4 + tilt.x * 0.2 - tilt.y * 0.12);
                        float3 facet = lerp(cold, lut, 0.34);
                        color.rgb *= lerp(1.0, 0.88, artM * (1.0 - ndotl) * 0.50);
                        color.rgb = lerp(color.rgb, ColorDodge(color.rgb, facet, 0.36), artM * ndotl * 0.42);
                        color.rgb += facet * relief * 0.26;
                        // CR rim: OSS secretfoil gloss (not pokemon geometry).
                        float foilRim = Luma(tex2D(_FoilCross, FoilUV(uv, tilt, 4.2)).rgb);
                        float edge = FrameEdge(uv, 0.020);
                        float flow = SoftBand(frac(uv.x * 2.4 + uv.y * 1.6 + tilt.x * 0.2), 0.5, 0.16);
                        float3 rim = lerp(cold, lut, flow * 0.55);
                        color.rgb = lerp(color.rgb, rim, edge * (0.22 + 0.10 * length(tilt)) * saturate(0.35 + foilRim));
                    }
                    else
                    {
                        // UTR 浮雕 — restored verbatim from f3a8d1a (v0.1.13 shader).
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

                // Rank 5/6/7: restrained SoftLight foil from MSE real_ygo textures (no ColorDodge wash).
                if (rank > 4.5 && rank < 5.5)
                {
                    float3 cold = float3(0.88, 0.93, 1.0);
                    ApplyRestrainedFoil(color.rgb, uv, tilt, artM, nameRegion, _FoilCross, 3.55, 0.82, cold);
                }
                else if (rank > 5.5 && rank < 6.5)
                {
                    float3 crimson = float3(0.94, 0.20, 0.26);
                    ApplyRestrainedFoil(color.rgb, uv, tilt, artM, nameRegion, _FoilDiag, 3.35, 0.88, crimson);
                }
                else if (rank >= 6.5)
                {
                    float3 goldAccent = float3(1.0, 0.86, 0.32);
                    ApplyRestrainedFoil(color.rgb, uv, tilt, artM, nameRegion, _FoilCross, 3.45, 0.86, goldAccent);
                    // Extra gold micro-grain via _FoilGold (still SoftLight, low weight).
                    float g = Luma(tex2D(_FoilGold, FoilUV(uv, tilt, 4.0)).rgb);
                    float gate = saturate(0.15 + length(tilt) * 1.1) * smoothstep(0.08, 0.45, Luma(color.rgb));
                    color.rgb = SoftLight(color.rgb, goldAccent, g * gate * 0.10);

                    if (finish > 2.5)
                    {
                        float3 g0 = float3(0.82, 0.52, 0.06);
                        float3 g1 = float3(1.0, 0.90, 0.35);
                        float thick = FrameEdge(uv, 0.040);
                        float artEdge = FrameEdge(artUv, 0.08) * artM;
                        float3 gold = lerp(g0, g1, saturate(0.4 + length(tilt) * 0.35));
                        color.rgb = lerp(color.rgb, gold, thick * 0.55);
                        color.rgb = lerp(color.rgb, gold, artEdge * 0.28);
                    }
                }

                // Name metal for rank >= 1 (Rank 5 cold-silver / 6 crimson / 7 gold handled inside).
                if (rank >= 1.0)
                    ApplyNameMetal(color.rgb, nameStroke, nameUv.x, tilt, rank, finish);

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
