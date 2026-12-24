            // Foil Enhancement Layer (Rank 3-7): pure tilt-driven micro-sparkle,
            // metallic flecks, pearlescent sheen, and directional edge specular.
            // Zero time-sweep, zero grid artifacts, strict text/title/star protection.

            float3 EnhHash23(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yxz + 33.33);
                return frac((p3.xxy + p3.yzz) * p3.zyx);
            }

            float2 EnhRot2(float2 p, float c, float s)
            {
                return float2(p.x * c - p.y * s, p.x * s + p.y * c);
            }

            float EnhSparkleLayer(float2 aspUv, float freq, float cosA, float sinA,
                float3 halfV, float2 seedOff, float activeProb, float specPow)
            {
                float2 p = EnhRot2(aspUv, cosA, sinA) * freq + seedOff;
                float2 cell = floor(p);
                float2 f = frac(p);
                float3 h1 = EnhHash23(cell + seedOff);
                float3 h2 = EnhHash23(cell + seedOff + float2(19.7, 41.3));
                float active = step(1.0 - activeProb, h1.z);
                float2 center = lerp(0.16, 0.84, h1.xy);
                float d = length(f - center);
                float rad = lerp(0.055, 0.115, h2.z);
                float dotShape = smoothstep(rad, rad * 0.15, d);
                float2 nxy = (h2.xy * 2.0 - 1.0) * 0.85;
                float3 facetN = normalize(float3(nxy.x, nxy.y, 1.0));
                float spec = pow(saturate(dot(facetN, halfV)), specPow);
                return active * dotShape * spec;
            }

            float2 EnhFleckLayer(float2 aspUv, float freq, float cosA, float sinA,
                float2 lightDir2, float tiltGain, float2 seedOff)
            {
                float2 p = EnhRot2(aspUv, cosA, sinA) * freq + seedOff;
                float2 cell = floor(p);
                float2 f = frac(p);
                float3 h1 = EnhHash23(cell + seedOff);
                float3 h2 = EnhHash23(cell + seedOff + float2(7.3, 29.1));
                float active = step(0.58, h1.z);
                float2 d = f - lerp(0.22, 0.78, h1.xy);
                float ang = h2.z * 6.2831853;
                float2 rd = EnhRot2(d, cos(ang), sin(ang));
                float flake = smoothstep(0.22, 0.04, length(rd * float2(1.0, 1.85)));
                float2 fDir = normalize(h2.xy * 2.0 - 1.0 + float2(0.001, 0.001));
                float align = saturate(dot(fDir, lightDir2) * 0.5 + 0.5);
                float refl = pow(align, 4.5) * tiltGain;
                return float2(active * flake * refl, h1.x);
            }

            void ApplyFoilEnhance(inout float3 rgb, float3 origRgb, float2 uv, float2 artUv,
                float artM, float nameRegion, float2 tilt, float rank, float finish)
            {
                // 1. Region masks (strict protection for title, attribute, stars, text/ATK/DEF)
                float titleBox = RectMaskAA(uv, float4(0.048, 0.868, 0.952, 0.962), 0.003);
                float starStrip = RectMaskAA(uv, float4(0.060, 0.826, 0.940, 0.880), 0.003);
                float textBox = RectMaskAA(uv, float4(0.056, 0.052, 0.944, 0.286), 0.003);
                float protectedZone = saturate(max(max(titleBox, starStrip), textBox));
                float frameM = (1.0 - artM) * (1.0 - titleBox) * (1.0 - starStrip) * (1.0 - textBox);

                float artOuter = RectMaskAA(uv, _ArtRect + float4(-0.012, -0.012, 0.012, 0.012), 0.003);
                float artInner = RectMaskAA(uv, _ArtRect + float4(0.006, 0.006, -0.006, -0.006), 0.003);
                float artBorderM = saturate(artOuter - artInner) * (1.0 - starStrip) * (1.0 - textBox) * (1.0 - titleBox);

                float inkProtect = smoothstep(0.04, 0.20, dot(origRgb, float3(0.299, 0.587, 0.114)));
                float pxFilter = saturate(1.0 - smoothstep(0.0022, 0.0065, max(fwidth(uv.x), fwidth(uv.y))));

                float2 aspUv = float2(uv.x * _CardAspect, uv.y);
                float tiltLen = length(tilt);
                float restAtten = lerp(0.30, 1.0, smoothstep(0.02, 0.22, tiltLen));
                float3 lightDir = normalize(float3(tilt.x * 1.15 + 0.18, tilt.y * 1.05 + 0.24, 1.0));
                float3 viewDir = normalize(float3(-tilt.x * 0.45, -tilt.y * 0.45, 1.0));
                float3 halfV = normalize(lightDir + viewDir);
                float2 lDir2 = normalize(tilt + float2(0.22, 0.28));

                bool isR7 = rank > 6.5;
                bool isR6 = rank > 5.5 && rank <= 6.5;
                bool isR5 = rank > 4.5 && rank <= 5.5;
                bool isR4 = rank > 3.5 && rank <= 4.5;
                bool isCR = isR4 && finish > 0.5 && finish < 1.5;

                float reliefGate = 1.0;
                if (isR4)
                {
                    float3 artN = ArtPseudoNormal(uv);
                    reliefGate = saturate(dot(artN, halfV) * 1.45 - 0.45);
                }

                // 2. Micro Sparkle (two rotated jittered Voronoi/hash layers, non-integer ratio)
                float spStr = max(0.0, _EnhSparkleStrength);
                if (spStr > 1e-4)
                {
                    float dens = clamp(_EnhSparkleDensity, 0.2, 2.5);
                    float spA = EnhSparkleLayer(aspUv, 54.0 * dens, 0.8910065, 0.4539905, halfV, float2(3.1, 7.4), 0.24, 42.0);
                    float spB = EnhSparkleLayer(aspUv, 79.3 * dens, 0.7880108, -0.6156615, halfV, float2(17.9, 5.2), 0.21, 50.0);
                    float spMask = saturate(artM * 1.0 + artBorderM * 0.75 + frameM * 0.42) * (1.0 - protectedZone);
                    float spVal = max(spA, spB * 0.92) * spMask * pxFilter * restAtten * inkProtect;
                    if (isR4) spVal *= reliefGate;

                    float3 spCol = float3(1.00, 0.94, 0.78);
                    if (isR7) spCol = float3(1.00, 0.95, 0.82);
                    else if (isR6) spCol = float3(0.88, 0.95, 1.00);
                    else if (isR5) spCol = float3(0.94, 0.97, 1.00);
                    else if (isR4) spCol = isCR ? float3(0.90, 0.96, 1.00) : float3(0.98, 0.93, 0.82);

                    rgb += spCol * (spVal * spStr * 0.85) * (1.0 - rgb * 0.35);
                }

                // 3. Metallic Flecks (per-rank independent metallic palette, directional reflection)
                float flStr = max(0.0, _EnhFleckStrength);
                if (flStr > 1e-4)
                {
                    float tiltGain = 0.28 + 0.72 * smoothstep(0.02, 0.35, tiltLen);
                    float2 fA = EnhFleckLayer(aspUv, 38.0, 0.9455186, 0.3255682, lDir2, tiltGain, float2(11.3, 2.7));
                    float2 fB = EnhFleckLayer(aspUv, 57.7, 0.6156615, -0.7880108, lDir2, tiltGain, float2(23.1, 14.9));
                    float flVal = max(fA.x, fB.x * 0.90);
                    float flMix = fA.x >= fB.x * 0.90 ? fA.y : fB.y;
                    float flMask = saturate(artM * 0.78 + frameM * 0.62 + artBorderM * 0.85) * (1.0 - protectedZone);
                    flVal *= flMask * lerp(0.35, 1.0, pxFilter) * inkProtect;
                    if (isR4) flVal *= saturate(0.25 + 0.75 * reliefGate);

                    float3 flCol = float3(0.95, 0.84, 0.54);
                    if (isR7) flCol = lerp(float3(0.96, 0.88, 0.62), float3(0.92, 0.72, 0.34), flMix);
                    else if (isR6) flCol = lerp(float3(0.84, 0.90, 0.98), float3(0.97, 0.99, 1.00), flMix);
                    else if (isR5) flCol = lerp(float3(0.93, 0.96, 1.00), float3(0.78, 0.85, 0.95), flMix);
                    else if (isR4) flCol = isCR ? float3(0.86, 0.92, 0.99) : float3(0.88, 0.76, 0.56);

                    rgb += flCol * (flVal * flStr * 0.24) * (1.0 - rgb * 0.45);
                }

                // 4. Pearlescent Sheen (broad, low-saturation thin-film sheen, strictly 0 on text/title/stars)
                float prStr = max(0.0, _EnhPearlStrength);
                if (prStr > 1e-4)
                {
                    float prMask = saturate(artM * 1.0 + frameM * 0.56 + artBorderM * 0.65) * (1.0 - protectedZone);
                    float pPhase = uv.x * 0.55 + uv.y * 0.42 + tilt.x * 0.48 - tilt.y * 0.36;
                    float pWave = 0.5 + 0.5 * sin(pPhase * 6.2831853);
                    float pWave2 = 0.5 + 0.5 * cos((uv.x * 0.35 - uv.y * 0.60 + tilt.x * 0.30 + tilt.y * 0.42) * 6.2831853);
                    float3 cPearl = float3(0.95, 0.96, 0.98);
                    float3 cCyan  = float3(0.84, 0.93, 0.96);
                    float3 cChamp = float3(0.96, 0.92, 0.84);
                    float3 cLav   = float3(0.90, 0.88, 0.95);
                    float3 pearlCol = lerp(lerp(cPearl, cCyan, pWave), lerp(cChamp, cLav, pWave2), 0.5);
                    float band = exp2(-3.2 * pow(frac(pPhase * 0.65 + 0.35) - 0.5, 2.0));
                    float sheenAmp = (0.30 + 0.70 * band) * (0.45 + 0.55 * smoothstep(0.0, 0.5, tiltLen));
                    float3 sheen = pearlCol * (sheenAmp * prMask * prStr * 0.14 * lerp(0.5, 1.0, inkProtect));
                    rgb += sheen * (1.0 - rgb * 0.55);
                }

                // 5. Edge Specular (directional outer bevel + inner art frame micro-bevel)
                float edStr = max(0.0, _EnhEdgeStrength);
                if (edStr > 1e-4)
                {
                    float2 eDist = min(uv, 1.0 - uv) * float2(_CardAspect, 1.0);
                    float dOuter = min(eDist.x, eDist.y);
                    float outerBand = smoothstep(0.002, 0.006, dOuter) * (1.0 - smoothstep(0.012, 0.022, dOuter));
                    float2 outN = (eDist.x < eDist.y)
                        ? float2(uv.x < 0.5 ? -1.0 : 1.0, 0.0)
                        : float2(0.0, uv.y < 0.5 ? -1.0 : 1.0);
                    float edgeFacing = saturate(dot(outN, lDir2) * 0.72 + 0.28);
                    float edgeSweep = SoftBand(dot(uv - 0.5, float2(0.65, 0.76)) - dot(tilt, float2(0.42, 0.34)), 0.0, 0.36);
                    float outerSpec = outerBand * pow(edgeFacing, 2.2) * (0.32 + 0.68 * edgeSweep);

                    float2 aDist = min(saturate(artUv), 1.0 - saturate(artUv)) * float2(_CardAspect, 1.0);
                    float2 inN = (aDist.x < aDist.y)
                        ? float2(artUv.x < 0.5 ? 1.0 : -1.0, 0.0)
                        : float2(0.0, artUv.y < 0.5 ? 1.0 : -1.0);
                    float innerFacing = saturate(dot(inN, lDir2) * 0.70 + 0.30);
                    float innerSpec = artBorderM * pow(innerFacing, 2.4) * (0.28 + 0.72 * edgeSweep) * 0.65;

                    float3 edCol = float3(0.96, 0.85, 0.52);
                    if (isR7) edCol = float3(1.00, 0.87, 0.50);
                    else if (isR6) edCol = float3(0.90, 0.95, 1.00);
                    else if (isR5) edCol = float3(0.88, 0.93, 0.98);
                    else if (isR4) edCol = isCR ? float3(0.88, 0.94, 1.00) : float3(0.90, 0.78, 0.58);

                    float edgeAmt = (outerSpec + innerSpec) * edStr * 0.32 * (0.45 + 0.55 * smoothstep(0.0, 0.45, tiltLen));
                    rgb += edCol * edgeAmt * (1.0 - rgb * 0.40);
                }

                rgb = saturate(rgb);
            }
