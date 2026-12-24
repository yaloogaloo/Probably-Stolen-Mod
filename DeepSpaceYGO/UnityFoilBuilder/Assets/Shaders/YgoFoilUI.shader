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

        // Legacy OSS foil slots (Rank 0-4 CR rim etc). DO NOT repurpose for Rank5-7 tiling.
        _FoilCross ("Secret Foil (secretfoil)", 2D) = "black" {}
        _FoilDiag ("20th / Parallel Foil", 2D) = "black" {}
        _FoilSparkle ("Glitter / Sparkle", 2D) = "black" {}
        _FoilGrain ("Grain Carrier", 2D) = "black" {}
        _FoilGold ("Gold Foil", 2D) = "black" {}
        _FoilRainbow ("Rainbow LUT", 2D) = "white" {}
        _StampTex ("Stamp (optional)", 2D) = "black" {}
        _StampEnabled ("Stamp Enabled", Float) = 0
        _StampRect ("Stamp Rect", Vector) = (0.28, 0.12, 0.72, 0.30)

        // Rank 5-7 Foil V3 sparse lightness carriers (Color→ColorDodge). Never share _FoilCross.
        // Foil V2 ridge packs retired from Rank5-7 path (slots kept black / unused).
        _FoilV2Diag ("FoilV2 Diag Pack (retired)", 2D) = "black" {}
        _FoilV2Ortho ("FoilV2 Ortho Pack (retired)", 2D) = "black" {}
        _FoilV3Diag ("FoilV3 Diag Light", 2D) = "black" {}
        _FoilV3Ortho ("FoilV3 Ortho Light", 2D) = "black" {}
        _FoilV4Glitter ("V4 OCG glitter", 2D) = "black" {}
        _V4Art ("V4 artwork mask", Range(0,1)) = 1
        _V4Frame ("V4 frame mask", Range(0,1)) = 0.46
        _V4Saturation ("Spectrum saturation", Range(0,2)) = 1
        _V4Direction ("Facet direction", Range(0,2)) = 1
        _V4Coupling ("Facet coupling", Range(0,2)) = 1
        _V4Diffuse ("V4 diffuse reflection", Range(0,1)) = 1
        _CardAspect ("Card Aspect W/H", Float) = 0.6930693

        // Hot-reloadable foil_tuning.json (pushed per material instance).
        _FoilEnabled ("Foil Enabled", Float) = 1
        _TiltSensitivity ("Tilt Sensitivity", Float) = 1
        _FoilStrength ("Foil Strength", Float) = 1
        _FoilTiling ("Foil Tiling", Float) = 1.35
        _RainbowStrength ("Rainbow Strength", Float) = 0.35
        _SparkleStrength ("Sparkle Strength", Float) = 0.55
        _BandWidth ("Band Width", Float) = 0.07
        _TextBoxMask ("Text Box Mask", Float) = 0.32
        _NameTintStrength ("Name Tint Strength", Float) = 0.90
        _BorderBoost ("Border Boost", Float) = 0
        _CrBorderBoost ("CR Border Boost", Float) = 1
        // V3: SpecStrength = ColorDodge weight; AnisoSharpness unused (compat).
        _AnisoSharpness ("Aniso Sharpness", Float) = 3.5
        _SpecStrength ("Dodge Strength", Float) = 0.85
        _RestMix ("Rest Mix", Float) = 0.34
        // 0=off 1=uv/rank 2=structL 3=gate 4=tilt 5=weight 6=foilSrc 7=contrib
        _DebugView ("Debug View", Float) = 0

        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15

        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0

        _EnhEnabled ("Enhancement Enabled", Range(0, 1)) = 0
        _EnhSparkleStrength ("Enh Micro Sparkle Strength", Range(0, 2)) = 0
        _EnhSparkleDensity ("Enh Micro Sparkle Density", Range(0.2, 2.5)) = 1
        _EnhFleckStrength ("Enh Metallic Flecks Strength", Range(0, 2)) = 0
        _EnhPearlStrength ("Enh Pearlescent Strength", Range(0, 2)) = 0
        _EnhEdgeStrength ("Enh Edge Specular Strength", Range(0, 2)) = 0

        // Rank 5 crystal experiment. 0=off/baseline, 1=crystal, 2=crystal+spectrum, 3=full.
        _CrystalMode ("Crystal Mode", Float) = 0
        _CrystalStrength ("Crystal Strength", Float) = 1
        _CrystalDensity ("Crystal Density", Float) = 1
        _CrystalSpectrum ("Crystal Spectrum", Float) = 1
        _CrystalMetal ("Crystal Metal", Float) = 1
        _CrystalParticle ("Crystal Particle", Float) = 1
        _FoilCandidate ("Foil Candidate", Float) = 1
        _SilverTarget ("Silver Target", Float) = 0
        _FoilMosaic ("Silver Mosaic Crystal", 2D) = "black" {}
        _FoilSecret2 ("Silver Secret Spectrum", 2D) = "black" {}
        _FoilGlint ("Silver Star Glint", 2D) = "black" {}
        _FoilBurst ("Silver Star Burst", 2D) = "black" {}
        _FoilSilverMetal ("Silver Leaf Metal", 2D) = "gray" {}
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

            sampler2D _FoilV2Diag;
            sampler2D _FoilV2Ortho;
            sampler2D _FoilV3Diag;
            sampler2D _FoilV3Ortho;
            sampler2D _FoilMosaic;
            sampler2D _FoilSecret2;
            sampler2D _FoilGlint;
            sampler2D _FoilBurst;
            sampler2D _FoilSilverMetal;
            float _CardAspect;

            float _FoilEnabled;
            float _TiltSensitivity;
            float _FoilStrength;
            float _FoilTiling;
            float _RainbowStrength;
            float _SparkleStrength;
            float _BandWidth;
            float _TextBoxMask;
            float _NameTintStrength;
            float _BorderBoost;
            float _CrBorderBoost;
            float _AnisoSharpness;
            float _SpecStrength;
            float _RestMix;
            float _DebugView;

            float _EnhEnabled;
            float _EnhSparkleStrength;
            float _EnhSparkleDensity;
            float _EnhFleckStrength;
            float _EnhPearlStrength;
            float _EnhEdgeStrength;
            float _FoilCandidate;

            float Luma(float3 c) { return dot(c, float3(0.299, 0.587, 0.114)); }

            float3 ColorDodge(float3 baseCol, float3 blend, float w)
            {
                // Softened vs v0.1.19 blowout: cap blend, raise denom floor.
                float3 b = saturate(blend) * 0.78;
                float3 d = saturate(baseCol / max(0.12, 1.0 - b * 0.88));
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
                float4 nRect = float4(_NameRect.x, _NameRect.y, _NameRect.z, max(_NameRect.w, 0.952));
                float nRegion = RectMaskAA(uv, nRect, 0.0020);
                if (nRegion < 1e-4) return 0.0;
                float2 nSize = max(1e-4, nRect.zw - nRect.xy);
                float2 nUv = (uv - nRect.xy) / nSize;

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
                float gradStroke = saturate(max(darkStroke, brightStroke * 0.9) * structure);

                // Solid stroke-interior fill across all YGO frame types (light/dark plates)
                // without clipping left-aligned characters or tall CJK top strokes.
                float p0 = Luma(tex2D(_MainTex, nRect.xy + float2(0.50, 0.14) * nSize).rgb);
                float p1 = Luma(tex2D(_MainTex, nRect.xy + float2(0.86, 0.14) * nSize).rgb);
                float p2 = Luma(tex2D(_MainTex, nRect.xy + float2(0.86, 0.86) * nSize).rgb);
                float p3 = Luma(tex2D(_MainTex, nRect.xy + float2(0.92, 0.50) * nSize).rgb);
                float plateLum = (p0 + p1 + p2 + p3) * 0.25;
                float darkFill = step(0.44, plateLum)
                    * smoothstep(plateLum - 0.14, plateLum - 0.30, lum)
                    * smoothstep(0.42, 0.16, lum);
                float brightFill = step(plateLum, 0.65)
                    * smoothstep(plateLum + 0.16, plateLum + 0.32, lum)
                    * smoothstep(0.58, 0.82, lum);
                float innerTrim = smoothstep(0.04, 0.11, nUv.y)
                    * smoothstep(0.004, 0.015, nUv.x) * smoothstep(0.996, 0.980, nUv.x);

                return saturate(max(gradStroke, max(darkFill, brightFill)) * nRegion * innerTrim);
            }

            // Rank 5+ names are baked into the card. Require a narrow gold ridge
            // with background on both sides, not a yellow or dark plate alone.
            float InkSignal(float3 c)
            {
                return min(c.r,c.g) - c.b;
            }

            float InkRidge(float2 uv, float2 offset, float center)
            {
                float a = InkSignal(tex2D(_MainTex, uv - offset).rgb);
                float b = InkSignal(tex2D(_MainTex, uv + offset).rgb);
                return center - max(a,b);
            }

            float BakedNameStroke(float2 uv, float3 ink)
            {
                float inside = RectMaskAA(uv, float4(_NameRect.x, _NameRect.y + .020,
                    _NameRect.z, max(_NameRect.w,.952)), .002);
                if (inside <= 0) return 0;
                float signal = InkSignal(ink);
                float2 d = float2(.0058,.004);
                float ridge = max(InkRidge(uv,float2(d.x,0),signal),
                                  InkRidge(uv,float2(0,d.y),signal));
                ridge = max(ridge,max(InkRidge(uv,d*.7071,signal),
                                      InkRidge(uv,float2(d.x,-d.y)*.7071,signal)));
                // Unknown ink, flat fill, bevel or weak contrast: leave the JPEG intact.
                float coverage = inside * smoothstep(.22,.39,signal) * smoothstep(.46,.68,min(ink.r,ink.g))
                              * smoothstep(.075,.21,ridge);
                return coverage < 1.0/255.0 ? 0 : coverage;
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

            #include "FoilV4.cginc"
            #include "FoilEnhance.cginc"
            #include "FoilCrystal.cginc"
            #include "FoilSilverTarget.cginc"

            void ApplyV4GoldBorder(inout float3 rgb, float2 uv, float2 artUv, float artM, float2 tilt, float3 origRgb)
            {
                float bb = max(0.0, _BorderBoost);
                if (bb < 1e-5) return;
                float2 edge = min(uv,1.0-uv) * float2(_CardAspect,1);
                float d = min(edge.x,edge.y);
                float rim = 1.0 - smoothstep(0.021,0.025,d);
                float bevel = smoothstep(0.001,0.005,d) * (1.0-smoothstep(0.016,0.022,d));
                // Separate recessed lip and raised facets. Opposite sides catch different light.
                float2 side = sign(0.5 - uv);
                float facing = edge.x < edge.y ? side.x * (0.34-tilt.x) : side.y * (-0.38-tilt.y);
                float across = dot(uv,float2(0.63,0.76)) - dot(tilt,float2(0.46,-0.33));
                float glint = SoftBand(across,0.34,0.12) + SoftBand(across,1.02,0.16);
                float lip = SoftBand(d,0.004,0.002) + SoftBand(d,0.018,0.0016);
                float plane = lerp(1.0,-1.0,smoothstep(0.010,0.012,d));
                float v = saturate(0.14 + 0.31*bevel + 0.27*plane*facing + 0.38*glint + 0.28*lip + 0.18*Luma(origRgb));
                float3 gold = lerp(float3(0.49,0.28,0.045),float3(1.0,0.78,0.20),smoothstep(0.0,0.62,v));
                gold = lerp(gold,float3(1.0,0.985,0.78),smoothstep(0.59,0.99,v));
                rgb = lerp(rgb,gold,saturate(bb*rim*0.95));
                float artEdge = FrameEdge(artUv,0.016) * artM;
                rgb = lerp(rgb,gold,artEdge*bb*0.66);
            }

            void ApplyNameMetal(inout float3 rgb, float nameStroke, float nameUvX, float nameUvY, float2 tilt, float rank, float finish)
            {
                if (nameStroke < 1e-4) return;

                // Rank 5/6/7: rebuild stamped ink on glyph coverage only.
                if (rank > 4.5)
                {
                    if (_FoilEnabled < 0.5) return;
                    float nt = max(0.0, _NameTintStrength);
                    if (nt < 1e-5) return;
                    float bw = max(_BandWidth, 1e-4);
                    float bandT = SoftBand(nameUvX, saturate(0.35 + tilt.x * 0.40), bw);
                    float w = nameStroke * nt;
                    if (rank < 5.5)
                    {
                        // Rebuild from scalar luminance, never dodge the baked yellow ink.
                        float value = saturate(0.50 + 0.36 * Luma(rgb) + 0.16 * bandT);
                        float3 metal = saturate(value * float3(0.91, 0.99, 1.09));
                        float coverage = saturate(w);
                        rgb = lerp(rgb, metal, coverage * (2.0 - coverage));
                    }
                    else
                    {
                        // Rebuild the stamped glyph from relief and two moving highlights.
                        float t = nameUvY + 0.25 * nameUvX + dot(tilt,float2(0.17,-0.23));
                        float ridge = SoftBand(t,0.72,0.10) + SoftBand(t,1.02,0.065);
                        float glint = SoftBand(nameUvX - 0.08*nameUvY,0.10 + 0.15*tilt.x,0.062);
                        float shine = saturate(0.19*Luma(rgb) + 0.32*smoothstep(0.50,0.88,t)
                                              + 0.54*ridge + 0.38*glint);
                        float raised = smoothstep(0.04,0.50,shine);
                        float3 crimson = lerp(float3(0.60,0.002,0.024),float3(1.0,0.035,0.055),raised);
                        float3 gold = lerp(float3(0.69,0.36,0.018),float3(1.0,0.80,0.16),raised);
                        float3 pigment = rank < 6.5 ? crimson : gold;
                        float3 spec = rank < 6.5 ? float3(1,0.62,0.65) : float3(1,1,0.84);
                        pigment = lerp(pigment,spec,smoothstep(0.60,1.06,shine));
                        rgb = lerp(rgb,pigment,smoothstep(0.025,0.60,w));
                    }
                    return;
                }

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
                    if (_FoilEnabled < 0.5) return;
                    float nt = max(0.0, _NameTintStrength);
                    float w = saturate(nameStroke * nt);
                    if (w < 1e-4) return;
                    // Rank 1 (R / 银字): bright cool-silver metallic base + narrow specular sweep on title strokes only.
                    float sweepPos = saturate(0.38 + tilt.x * 0.44 + tilt.y * 0.10);
                    float sweepWide = SoftBand(nameUvX, sweepPos, 0.095);
                    float sweepSharp = SoftBand(nameUvX, sweepPos, 0.034);
                    float3 silverShadow = float3(0.76, 0.82, 0.89);
                    float3 silverBase = float3(0.87, 0.92, 0.98);
                    float3 silverSpec = float3(0.98, 0.995, 1.0);
                    float3 metal = lerp(silverShadow, silverBase, saturate(0.55 + 0.45 * sweepWide));
                    metal = lerp(metal, silverSpec, saturate(sweepWide * 0.40 + sweepSharp * 0.82));
                    rgb = lerp(rgb, metal, saturate(w * (0.92 + 0.08 * sweepWide)));
                    rgb = ColorDodge(rgb, silverSpec, saturate(w * (0.20 + 0.48 * sweepSharp)));
                    rgb += silverSpec * (w * sweepSharp * 0.30);
                }
                else if (rank > 2.5 && rank < 3.5)
                {
                    float3 goldBase = float3(0.85, 0.61, 0.15);
                    float3 goldHi = float3(1.0, 0.96, 0.76);
                    float3 gold = lerp(goldBase, goldHi, saturate(band * 1.3));
                    rgb = lerp(rgb, gold, nameStroke * (0.78 + 0.18 * band));
                    rgb = ColorDodge(rgb, goldHi, nameStroke * (0.45 + 0.30 * band));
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
                float2 tilt = clamp(_Tilt.xy * max(0.0, _TiltSensitivity), -1.0, 1.0);
                // _TimeParam kept for API compat — unused for foil motion (tilt-only).

                float artM = RectMaskAA(uv, _ArtRect, 0.0035);
                float nameRegion = RectMaskAA(uv, _NameRect, 0.0030);
                float2 artUv = (uv - _ArtRect.xy) / max(1e-4, (_ArtRect.zw - _ArtRect.xy));
                float2 nameUv = (uv - _NameRect.xy) / max(1e-4, (_NameRect.zw - _NameRect.xy));
                float nameStroke = NameStrokeMask(uv, nameRegion);

                int dbgView = (int)floor(_DebugView + 0.5);
                float legacyStroke = nameStroke;
                if (rank > 4.5)
                    nameStroke = BakedNameStroke(uv, color.rgb);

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
                        float crBoost = max(0.0, _CrBorderBoost);
                        color.rgb = lerp(color.rgb, rim, edge * (0.22 + 0.10 * length(tilt)) * saturate(0.35 + foilRim) * crBoost);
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

                // V4: independent macro spectrum and MSE facets, before lettering.
                float3 origRgb = color.rgb;
                float dbgStructL = 0;
                float dbgGate = 0;
                float dbgW = 0;
                float3 dbgFoilSrc = 0;
                float3 dbgContrib = 0;
                float silverRank5 = (rank > 4.5 && rank < 5.5 && _SilverTarget > 0.5) ? 1 : 0;
                float crystalMode = (rank > 5.5) ? 0 : ((rank > 4.5 && silverRank5 < 0.5) ? _CrystalMode : 0);
                if (crystalMode < 0.5 && silverRank5 < 0.5 && _FoilEnabled > 0.5 && rank > 4.5)
                {
                    ApplyFoilV4(color.rgb,uv,tilt,artM,rank,dbgStructL,dbgGate,dbgW,dbgFoilSrc,dbgContrib);
                    if (rank > 6.5 && dbgView == 0)
                        ApplyV4GoldBorder(color.rgb,uv,artUv,artM,tilt,origRgb);
                }

                if (_EnhEnabled > 0.5 && rank > 2.5 && dbgView == 0 && silverRank5 < 0.5 && (crystalMode < 0.5 || rank < 4.5))
                    ApplyFoilEnhance(color.rgb, origRgb, uv, artUv, artM, nameRegion, tilt, rank, finish);

                if (silverRank5 > 0.5 && dbgView == 0)
                    ApplyFoilSilverTarget(color.rgb, origRgb, uv, artM, nameRegion, nameStroke, tilt, _TimeParam);

                if (crystalMode > 0.5 && dbgView == 0 && silverRank5 < 0.5 && rank < 5.5)
                {
                    ApplyFoilCrystal(color.rgb, origRgb, uv, artM, nameRegion, nameStroke, tilt, rank, _TimeParam, crystalMode);
                }

                if (_FoilCandidate > 0.5 && dbgView == 0 && rank > 2.5 && rank < 3.5)
                    ApplyRank3Gold(color.rgb, origRgb, uv, artM, nameRegion, nameStroke, tilt, _TimeParam);
                if (_FoilCandidate > 0.5 && dbgView == 0 && rank > 3.5 && rank < 4.5)
                    ApplyRank4ReliefAccent(color.rgb, origRgb, uv, artM, tilt, _TimeParam);

                // Name metal for rank >= 1 (Rank 5 cold-silver / 6 crimson / 7 gold — name strokes only).
                // Skip under DebugView so mask/weight layers stay readable.
                float3 beforeName = color.rgb;
                if (rank >= 1.0 && (dbgView == 0 || dbgView == 10))
                    ApplyNameMetal(color.rgb, nameStroke, nameUv.x, nameUv.y, tilt, rank, finish);

                // Temporary Shader Debug View (foil_tuning.json global.debugView). Default 0 = off.
                // 1=card+UV+rank  2=structL  3=gate/masks  4=tilt  5=weight  6=foilSrc  7=contrib
                if (dbgView > 0 && rank > 4.5)
                {
                    if (dbgView == 1)
                    {
                        float3 base = origRgb;
                        float uGrid = abs(frac(uv.x * 8.0) - 0.5);
                        float vGrid = abs(frac(uv.y * 8.0) - 0.5);
                        float grid = smoothstep(0.48, 0.50, max(uGrid, vGrid));
                        float rankBand = saturate(rank / 7.0);
                        color.rgb = lerp(base, float3(uv.x, uv.y, rankBand), 0.55);
                        color.rgb = lerp(color.rgb, float3(1, 1, 0), grid * 0.35);
                        color.rgb = lerp(color.rgb, float3(0, 1, 0), artM * 0.15);
                        color.rgb = lerp(color.rgb, float3(1, 0, 0), nameRegion * 0.20);
                    }
                    else if (dbgView == 2)
                        color.rgb = dbgStructL.xxx;
                    else if (dbgView == 3)
                        color.rgb = float3(artM, nameRegion, dbgGate);
                    else if (dbgView == 4)
                    {
                        float2 t01 = tilt * 0.5 + 0.5;
                        color.rgb = float3(t01.x, t01.y, saturate(length(tilt)));
                    }
                    else if (dbgView == 5)
                        color.rgb = dbgW.xxx;
                    else if (dbgView == 6)
                        color.rgb = saturate(dbgFoilSrc);
                    else if (dbgView == 7)
                        color.rgb = saturate(dbgContrib * 8.0 + 0.02);
                    else if (dbgView == 8) color.rgb = legacyStroke.xxx;
                    else if (dbgView == 9) color.rgb = nameStroke.xxx;
                    else if (dbgView == 10) color.rgb = abs(color.rgb - beforeName);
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
