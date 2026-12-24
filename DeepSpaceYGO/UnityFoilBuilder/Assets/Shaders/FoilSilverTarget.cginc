            // Rank 5 silver collector candidate. Samples mature foil, glitter, metal, and glint assets.
            float _SilverTarget;

            float SilverSprite(sampler2D tex, float2 uv, float2 center, float2 size)
            {
                float2 local = (uv - center) / max(size, float2(0.0001, 0.0001)) + 0.5;
                float inside = step(0.0, local.x) * step(local.x, 1.0) * step(0.0, local.y) * step(local.y, 1.0);
                float3 s = tex2D(tex, saturate(local)).rgb;
                return max(s.r, max(s.g, s.b)) * inside;
            }

            void ApplyFoilSilverTarget(inout float3 rgb, float3 origRgb, float2 uv, float artM,
                float nameRegion, float nameStroke, float2 tilt, float time)
            {
                if (_SilverTarget < 0.5) return;

                float title = RectMaskAA(uv, float4(0.048, 0.868, 0.952, 0.962), 0.004);
                float star = RectMaskAA(uv, float4(0.060, 0.826, 0.940, 0.880), 0.004);
                float textBox = RectMaskAA(uv, float4(0.056, 0.052, 0.944, 0.286), 0.004);
                float attr = RectMaskAA(uv, float4(0.845, 0.868, 0.968, 0.962), 0.006);
                float stats = RectMaskAA(uv, float4(0.430, 0.048, 0.930, 0.108), 0.006);
                float luma = Luma(origRgb);
                float motion = saturate(length(tilt));
                float2 drift = float2(sin(time * 0.55), cos(time * 0.41)) * 0.018;

                float2 mosaicUv = float2(uv.x * _CardAspect, uv.y) * 2.35 + tilt * 0.16 + drift;
                float2 secretUv = float2(uv.x * _CardAspect, uv.y) * 2.05 + tilt * 0.11 - drift * 0.35;
                float2 specUv = float2(uv.x * _CardAspect, uv.y) * 1.70 - tilt * 0.20 + drift * 0.55;
                float2 metalUv = float2(uv.x * _CardAspect, uv.y) * 1.20 + tilt * 0.05;
                float2 glitterUv = float2(uv.x * _CardAspect, uv.y) * 3.60 + tilt * 0.06 + drift * 0.25;
                float2 glitterUvB = float2(uv.x * _CardAspect, uv.y) * 4.40 - tilt * 0.05;

                float3 mosaic = tex2D(_FoilMosaic, mosaicUv).rgb;
                float3 secret = tex2D(_FoilCross, secretUv).rgb;
                float3 secret2 = tex2D(_FoilSecret2, specUv).rgb;
                float3 metal = tex2D(_FoilSilverMetal, metalUv).rgb;
                float3 glitter = tex2D(_FoilSparkle, glitterUv).rgb;
                float3 glitterB = tex2D(_FoilV4Glitter, glitterUvB).rgb;

                float mosaicL = saturate(max(mosaic.r, max(mosaic.g, mosaic.b)));
                float secretL = Luma(secret);
                float metalL = Luma(metal);
                float spark = saturate(max(glitter.r, max(glitter.g, glitter.b)) - 0.38);
                float sparkB = saturate(max(glitterB.r, max(glitterB.g, glitterB.b)) - 0.16);

                float phase = uv.x * 0.42 + uv.y * 0.26 + tilt.x * 0.78 - tilt.y * 0.52 + time * 0.06;
                float3 rainbow = SampleRainbowLUT(phase + (secret2.r - secret2.b) * 0.28);
                float3 spectrum = lerp(secret2, rainbow, 0.34 + 0.28 * motion);
                float3 silver = float3(0.90, 0.94, 1.00);
                float3 crystal = mosaic * float3(0.92, 0.96, 1.06);
                crystal = ScreenBlend(crystal, secret * 0.70, 0.22);
                crystal = ScreenBlend(crystal, spectrum, (0.18 + 0.30 * motion) * mosaicL);

                float starCore = star * smoothstep(0.72, 0.88, origRgb.g) * smoothstep(0.64, 0.82, luma) * smoothstep(0.22, 0.42, origRgb.g - origRgb.b);
                float goldName = saturate(title + nameRegion) * smoothstep(0.52, 0.74, origRgb.g) * smoothstep(0.58, 0.82, luma);
                float darkInk = 1.0 - smoothstep(0.30, 0.54, luma);
                float artInner = RectMaskAA(uv, _ArtRect + float4(0.014, 0.014, -0.014, -0.014), 0.003);
                float artBorder = artM * (1.0 - artInner);
                float frame = saturate(1.0 - artM) * (1.0 - starCore);
                float namePlate = saturate(max(title, nameRegion)) * (1.0 - goldName) * (1.0 - starCore);
                float plate = saturate(max(max(frame, namePlate), max(star * (1.0 - starCore), artBorder)));

                float3 artCol = origRgb;
                artCol = ScreenBlend(artCol, crystal, artInner * (0.22 + 0.18 * mosaicL + 0.14 * motion));
                artCol = ScreenBlend(artCol, spectrum, artInner * (0.10 + 0.24 * motion) * mosaicL);
                artCol += silver * spark * artInner * (0.10 + 0.18 * motion) * (1.0 - artCol);
                artCol += silver * sparkB * artInner * (0.06 + 0.14 * motion) * (1.0 - artCol);
                rgb = lerp(rgb, artCol, artInner);

                float3 plateCol = crystal;
                plateCol = ScreenBlend(plateCol, secret * (0.35 + 0.25 * secretL), 0.30);
                plateCol = ScreenBlend(plateCol, spectrum, (0.14 + 0.36 * motion) * mosaicL);
                plateCol += silver * (spark * 0.22 + sparkB * 0.16) * (1.0 - plateCol);
                rgb = lerp(rgb, plateCol, plate * 0.97);

                float starStrip = star * (1.0 - starCore);
                float darkPlate = saturate(max(namePlate, starStrip));
                float3 namePlateCol = crystal * 0.78;
                namePlateCol = ScreenBlend(namePlateCol, spectrum, 0.16 * mosaicL);
                rgb = lerp(rgb, namePlateCol, darkPlate * 0.95);

                float attrIcon = attr * (1.0 - smoothstep(0.04, 0.16, origRgb.r - origRgb.b));
                rgb = lerp(rgb, origRgb, attrIcon * 0.82);
                rgb = ScreenBlend(rgb, crystal * 0.55, attr * 0.28);

                float nameBand = SampleRainbowLUT(uv.x * 0.35 + tilt.x * 0.40).g;
                float nameMask = saturate(max(nameStroke, goldName));
                float3 nameMetal = lerp(silver, metal, 0.18) * (0.92 + 0.08 * metalL + 0.16 * nameBand);
                rgb = lerp(rgb, nameMetal, nameMask * 0.98);

                rgb = lerp(rgb, origRgb, starCore * 0.94);

                float3 boxBase = lerp(origRgb, crystal, 0.52);
                boxBase = ScreenBlend(boxBase, spectrum, (0.16 + 0.22 * motion) * mosaicL);
                boxBase += silver * spark * 0.12 * (1.0 - boxBase);
                float boxMask = textBox * (1.0 - darkInk);
                rgb = lerp(rgb, boxBase, boxMask * 0.92);
                rgb = lerp(rgb, origRgb * float3(0.16, 0.16, 0.20), textBox * darkInk * 0.97);

                float3 statsCol = lerp(origRgb, crystal, 0.28);
                rgb = lerp(rgb, statsCol, stats * (1.0 - darkInk) * 0.55);
                rgb = lerp(rgb, origRgb * float3(0.16, 0.16, 0.20), stats * darkInk * 0.90);

                float2 glintA = float2(0.70 + tilt.x * 0.10, 0.58 + tilt.y * 0.08);
                float2 glintB = float2(0.28 - tilt.x * 0.08, 0.40 - tilt.y * 0.06);
                float2 burstC = float2(0.62 + tilt.x * 0.06, 0.50 + tilt.y * 0.05);
                float gA = SilverSprite(_FoilGlint, uv, glintA, float2(0.18, 0.24));
                float gB = SilverSprite(_FoilGlint, uv, glintB, float2(0.12, 0.17));
                float burst = SilverSprite(_FoilBurst, uv, burstC, float2(0.24, 0.32));
                float pulse = 0.55 + 0.45 * saturate(sin(time * 2.1) * 0.5 + 0.5);
                float zone = saturate(artInner + plate * 0.80) * (1.0 - darkInk);
                rgb += silver * gA * zone * (0.28 + 0.72 * motion) * (1.0 - rgb);
                rgb += silver * gB * zone * (0.16 + 0.48 * motion) * pulse * (1.0 - rgb);
                rgb += silver * burst * artInner * (0.12 + 0.58 * motion) * pulse * (1.0 - rgb);

                rgb = saturate(rgb);
            }
