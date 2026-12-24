            // Rank 5-7 crushed-crystal layer. Isolated faceted shards, never a tiled mesh.
            // _CrystalMode: 0=off, 1=crystal only, 2=crystal+spectrum, 3=full composite.
            float _CrystalMode;
            float _CrystalStrength;
            float _CrystalDensity;
            float _CrystalSpectrum;
            float _CrystalMetal;
            float _CrystalParticle;

            float3 CryHash23(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
                p3 += dot(p3, p3.yxz + 33.33);
                return frac((p3.xxy + p3.yzz) * p3.zyx);
            }

            float2 CryRot(float2 p, float c, float s)
            {
                return float2(p.x * c - p.y * s, p.x * s + p.y * c);
            }

            float CryZoneWeight(float2 uv, float artM, float nameRegion)
            {
                float title = RectMaskAA(uv, float4(0.048, 0.868, 0.952, 0.962), 0.004);
                float star = RectMaskAA(uv, float4(0.060, 0.826, 0.940, 0.880), 0.004);
                float textBox = RectMaskAA(uv, float4(0.056, 0.052, 0.944, 0.286), 0.004);
                float attr = RectMaskAA(uv, float4(0.845, 0.868, 0.968, 0.962), 0.006);
                float stats = RectMaskAA(uv, float4(0.430, 0.048, 0.930, 0.108), 0.006);
                float frame = saturate(1.0 - artM) * (1.0 - title) * (1.0 - textBox);
                float w = artM * 1.00;
                w = max(w, frame * 0.70);
                w = max(w, title * 0.46);
                w = max(w, nameRegion * 0.40);
                w = max(w, star * 0.54);
                w = max(w, attr * 0.52);
                w = max(w, textBox * 0.58);
                w = max(w, stats * 0.40);
                return saturate(w);
            }

            float CryShardShape(float2 q, float3 h)
            {
                float ax = lerp(1.15, 1.95, h.x);
                float ay = lerp(0.78, 1.48, h.y);
                float diamond = abs(q.x) * ax + abs(q.y) * ay;
                float2 cutN = normalize(float2(h.x * 2.0 - 1.0, h.y * 2.0 - 1.0) + 0.001);
                float kite = diamond + max(0.0, dot(q, cutN) - lerp(0.02, 0.10, h.z));
                float tri = max(abs(q.x) * lerp(1.05, 1.70, h.y), q.y * lerp(0.90, 1.40, h.x) + abs(q.x) * 0.35);
                return lerp(kite, tri, step(0.62, h.z));
            }

            float CryShard(float2 aspUv, float freq, float2 seed, float3 halfV, float time,
                float spawn, out float facet, out float specOut, out float hue, out float flash, out float prism)
            {
                float2 p = aspUv * freq + seed;
                float2 base = floor(p);
                float nearest = 8.0;
                float2 local = 0;
                float3 h1k = 0;
                float3 h2k = 0;
                for (int oy = -1; oy <= 1; oy++)
                {
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        float2 cell = base + float2(ox, oy);
                        float3 h1 = CryHash23(cell + seed);
                        float3 h2 = CryHash23(cell + seed + float2(17.3, 29.1));
                        float2 center = cell + lerp(0.20, 0.80, h1.xy);
                        float2 d = p - center;
                        float dist = dot(d, d);
                        if (dist < nearest)
                        {
                            nearest = dist;
                            local = d;
                            h1k = h1;
                            h2k = h2;
                        }
                    }
                }

                facet = 0;
                specOut = 0;
                hue = h1k.x;
                flash = 0;
                prism = 0;
                if (h1k.z > spawn) return 0;

                float ang0 = h2k.z * 6.2831853;
                float2 q = CryRot(local, cos(ang0), sin(ang0));
                q.x *= lerp(0.72, 1.42, h1k.x);
                q.y *= lerp(0.68, 1.36, h1k.y);

                float rad = lerp(0.118, 0.230, h2k.x);
                float shape = CryShardShape(q, h2k);
                float aa = max(fwidth(shape) * 1.05, 0.006);
                float body = 1.0 - smoothstep(rad - aa, rad + aa, shape);
                if (body < 0.02) return 0;

                float qx = q.x >= 0.0 ? 1.0 : -1.0;
                float qy = q.y >= 0.0 ? 1.0 : -1.0;
                float3 hf = CryHash23(float2(qx * 4.7 + qy * 2.3, h1k.x * 19.0 + h2k.y * 7.0));
                float2 nxy = normalize(float2(hf.x * 2.0 - 1.0, hf.y * 2.0 - 1.0) + float2(qx, qy) * 0.42);
                float3 nFacet = normalize(float3(nxy, lerp(0.72, 1.15, hf.z)));
                float spec = pow(saturate(dot(nFacet, halfV)), lerp(22.0, 54.0, h2k.z));
                float crease = smoothstep(0.028, 0.004, min(abs(q.x), abs(q.y)));
                float table = 1.0 - smoothstep(rad * 0.18, rad * 0.42, shape);
                float pavilion = (1.0 - table) * (0.10 + 0.90 * spec);
                float tableLit = table * (0.18 + 0.82 * spec);
                float lit = saturate(pavilion + tableLit);
                facet = body;
                specOut = body * spec;

                float speed = lerp(1.15, 3.40, h1k.x);
                float phase = time * speed + h1k.y * 6.2831853;
                float pulse = pow(saturate(sin(phase) * 0.5 + 0.5), lerp(4.0, 9.0, h2k.y));
                flash = body * saturate(0.20 + spec) * pow(saturate(sin(phase * 1.73 + h2k.x * 5.0) * 0.5 + 0.5), 11.0);
                float edge = body * smoothstep(rad * 0.62, rad * 0.96, shape);
                prism = edge * saturate(0.18 + spec * 1.35 + flash);
                float live = 0.55 + 0.45 * pulse;
                return body * (lit * live + flash * 1.20 + crease * spec * 0.55);
            }

            void ApplyFoilCrystal(inout float3 rgb, float3 origRgb, float2 uv, float artM,
                float nameRegion, float nameStroke, float2 tilt, float rank, float time, float mode)
            {
                if (mode < 0.5 || rank < 4.5) return;

                float crystalStr = max(_CrystalStrength, 0.0);
                float spectrumStr = max(_CrystalSpectrum, 0.0);
                float metalStr = max(_CrystalMetal, 0.0);
                float particleStr = max(_CrystalParticle, 0.0);
                if (crystalStr + spectrumStr + metalStr + particleStr < 1e-5) return;

                float zone = CryZoneWeight(uv, artM, nameRegion);
                float luma = dot(origRgb, float3(0.299, 0.587, 0.114));
                float inkProtect = smoothstep(0.05, 0.22, luma);
                float px = max(fwidth(uv.x), fwidth(uv.y));
                float lod = saturate(1.0 - smoothstep(0.0024, 0.0072, px));
                float dens = lerp(0.62, 1.0, lod) * max(_CrystalDensity, 0.05);

                float3 lightDir = normalize(float3(tilt.x * 1.22 + 0.18, tilt.y * 1.10 + 0.24, 1.0));
                float3 viewDir = normalize(float3(-tilt.x * 0.46, -tilt.y * 0.46, 1.0));
                float3 halfV = normalize(lightDir + viewDir);
                float2 aspUv = float2(uv.x * _CardAspect, uv.y);

                float spawnA = rank > 6.5 ? 0.84 : (rank > 5.5 ? 0.78 : 0.76);
                float spawnB = rank > 6.5 ? 0.74 : (rank > 5.5 ? 0.68 : 0.66);
                float spawnC = rank > 6.5 ? 0.60 : (rank > 5.5 ? 0.54 : 0.52);
                float fA, sA, hA, flA, pA, fB, sB, hB, flB, pB, fC, sC, hC, flC, pC;
                float cA = CryShard(aspUv, 13.0 * dens, float2(2.7, 8.1), halfV, time, spawnA, fA, sA, hA, flA, pA);
                float cB = CryShard(aspUv, 21.0 * dens, float2(13.4, 4.6), halfV, time * 1.07, spawnB, fB, sB, hB, flB, pB);
                float cC = CryShard(aspUv, 33.0 * dens, float2(7.9, 21.2), halfV, time * 0.93, spawnC, fC, sC, hC, flC, pC);

                float crystal = max(cA, max(cB * 0.92, cC * 0.78));
                float cover = max(fA, max(fB, fC));
                float spec = max(sA, max(sB, sC));
                float hue = cA >= cB ? hA : hB;
                float flash = max(flA, max(flB, flC));
                float prism = max(pA, max(pB, pC));
                float paper = zone * inkProtect;

                float3 silver = float3(0.96, 0.98, 1.00);
                float3 ice = float3(0.70, 0.84, 0.98);
                float3 ruby = float3(0.72, 0.05, 0.07);
                float3 rubyHi = float3(1.00, 0.38, 0.30);
                float3 gold = float3(0.86, 0.58, 0.12);
                float3 goldHi = float3(1.00, 0.86, 0.32);
                float rubyStone = step(0.34, hue);
                float3 bodyTint = ice;
                float3 crystalCol = lerp(ice, silver, saturate(spec * 1.45 + flash * 0.55));
                if (rank > 6.5)
                {
                    bodyTint = gold;
                    crystalCol = lerp(gold, goldHi, saturate(spec * 1.25 + flash * 0.62));
                }
                else if (rank > 5.5)
                {
                    bodyTint = rubyStone > 0.5 ? ruby : ice;
                    crystalCol = rubyStone > 0.5
                        ? lerp(ruby, rubyHi, saturate(spec * 1.20 + flash * 0.55))
                        : lerp(ice, silver, saturate(spec * 1.35 + flash * 0.50));
                }
                float3 metalHi = rank > 6.5 ? goldHi : (rank > 5.5 ? rubyHi : silver);

                rgb = lerp(rgb, lerp(rgb, bodyTint, rank > 5.5 ? 0.46 : 0.28), cover * paper * (rank > 5.5 ? 0.38 : 0.22));
                rgb *= 1.0 - cover * paper * 0.08;

                if (mode < 1.5)
                {
                    rgb += crystalCol * crystal * crystalStr * paper * 1.38;
                    rgb += silver * flash * paper * crystalStr * 0.70;
                    rgb = saturate(rgb);
                    return;
                }

                float3 rainbow = SampleRainbowLUT(hue * 0.85 + tilt.x * 0.18 - tilt.y * 0.11 + time * 0.03);
                rgb += crystalCol * crystal * crystalStr * paper * (rank > 5.5 ? 1.42 : 1.26);
                rgb += metalHi * flash * paper * crystalStr * 0.68;
                float spectrumGain = rank > 6.5 ? 0.55 : (rank > 5.5 ? 0.42 : 1.15);
                rgb += rainbow * prism * spectrumStr * paper * spectrumGain;
                rgb += rainbow * flash * spectrumStr * paper * (rank > 5.5 ? 0.16 : 0.32);
                rgb += rainbow * cover * spectrumStr * paper * (rank > 5.5 ? 0.03 : 0.10);

                if (mode > 2.5)
                {
                    float sweep = SoftBand(uv.x * 0.72 + uv.y * 0.28, saturate(0.38 + tilt.x * 0.34), 0.11);
                    float metalBand = metalStr * sweep * (0.22 + 0.78 * saturate(length(tilt)));
                    rgb += metalHi * metalBand * nameStroke * 0.58;
                    rgb += metalHi * metalBand * nameRegion * 0.08 * inkProtect;
                    if (rank > 5.5)
                    {
                        float rim = FrameEdge(uv, 0.028);
                        rgb += metalHi * rim * metalBand * 0.24;
                    }

                    float2 pUv = aspUv * (72.0 * dens) + float2(5.2, 11.8);
                    float3 h = CryHash23(floor(pUv));
                    float2 f = frac(pUv) - lerp(0.24, 0.76, h.xy);
                    float fleck = smoothstep(0.046, 0.006, length(f * float2(1.0, 1.55)));
                    float twinkle = pow(saturate(sin(time * lerp(2.1, 4.6, h.z) + h.x * 6.28) * 0.5 + 0.5), 11.0);
                    rgb += metalHi * fleck * twinkle * particleStr * paper * 0.36;
                    if (rank > 6.5)
                    {
                        float star = fleck * twinkle * step(0.78, h.z);
                        rgb += goldHi * star * particleStr * paper * 0.62;
                        float2 foilUv = aspUv * 18.0 + float2(1.8, 4.4);
                        float3 fh = CryHash23(floor(foilUv));
                        float2 ff = frac(foilUv) - lerp(0.22, 0.78, fh.xy);
                        float plate = smoothstep(0.20, 0.04, abs(ff.x) * 1.05 + abs(ff.y) * 1.70) * step(0.46, fh.z);
                        float plateLit = pow(saturate(dot(normalize(fh.xy * 2.0 - 1.0 + 0.001), normalize(tilt + float2(0.18, 0.22))) * 0.5 + 0.5), 2.8);
                        rgb += goldHi * plate * plateLit * paper * 0.42;
                    }
                }

                rgb = saturate(rgb);
            }

            void ApplyRank3Gold(inout float3 rgb, float3 origRgb, float2 uv, float artM,
                float nameRegion, float nameStroke, float2 tilt, float time)
            {
                float title = RectMaskAA(uv, float4(0.048, 0.868, 0.952, 0.962), 0.004);
                float textBox = RectMaskAA(uv, float4(0.056, 0.052, 0.944, 0.286), 0.004);
                float frame = saturate(1.0 - artM) * (1.0 - title) * (1.0 - textBox);
                float luma = dot(origRgb, float3(0.299, 0.587, 0.114));
                float inkProtect = smoothstep(0.05, 0.22, luma);
                float2 aspUv = float2(uv.x * _CardAspect, uv.y);
                float sweep = SoftBand(uv.x * 0.68 + uv.y * 0.22, saturate(0.36 + tilt.x * 0.38), 0.10);
                float tiltGain = 0.28 + 0.72 * saturate(length(tilt));
                float3 gold = float3(1.00, 0.84, 0.38);
                float3 goldHi = float3(1.00, 0.94, 0.62);

                rgb += goldHi * nameStroke * sweep * tiltGain * 0.78;
                rgb += gold * title * sweep * 0.24 * inkProtect;
                rgb += gold * frame * sweep * 0.30;
                rgb += gold * textBox * sweep * 0.20 * inkProtect;

                float2 p = aspUv * 26.0 + float2(3.4, 9.7);
                float3 h = CryHash23(floor(p));
                float2 f = frac(p) - lerp(0.22, 0.78, h.xy);
                float2 rd = CryRot(f, cos(h.z * 6.28), sin(h.z * 6.28));
                float foil = smoothstep(0.17, 0.028, abs(rd.x) * 1.15 + abs(rd.y) * 1.85) * step(0.50, h.z);
                float align = pow(saturate(dot(normalize(h.xy * 2.0 - 1.0 + 0.001), normalize(tilt + float2(0.2, 0.25))) * 0.5 + 0.5), 3.2);
                float pulse = 0.45 + 0.55 * pow(saturate(sin(time * 1.7 + h.x * 6.28) * 0.5 + 0.5), 4.0);
                float zone = saturate(artM * 0.88 + frame * 0.74 + title * 0.38 + textBox * 0.30);
                rgb += goldHi * foil * align * pulse * zone * inkProtect * 0.92;
                rgb = saturate(rgb);
            }

            void ApplyRank4ReliefAccent(inout float3 rgb, float3 origRgb, float2 uv, float artM,
                float2 tilt, float time)
            {
                float3 n = ArtPseudoNormal(uv);
                float3 lightDir = normalize(float3(tilt.x * 1.25 + 0.28, tilt.y * 1.15 + 0.42, 0.88));
                float ndotl = saturate(dot(n, lightDir));
                float3 halfV = normalize(lightDir + float3(0.0, 0.0, 1.0));
                float spec = pow(saturate(dot(n, halfV)), 22.0);
                float edge = artM * saturate(length(n.xy) * 1.8) * spec;
                float3 warm = float3(1.00, 0.90, 0.68);
                float3 pearl = float3(0.92, 0.94, 1.00);
                rgb += warm * edge * (0.22 + 0.26 * saturate(length(tilt)));
                rgb += pearl * artM * ndotl * 0.07;

                float luma = dot(origRgb, float3(0.299, 0.587, 0.114));
                float inkProtect = smoothstep(0.05, 0.22, luma);
                float2 aspUv = float2(uv.x * _CardAspect, uv.y);
                float2 p = aspUv * 36.0 + float2(6.1, 2.8);
                float3 h = CryHash23(floor(p));
                float2 f = frac(p) - lerp(0.25, 0.75, h.xy);
                float glint = smoothstep(0.07, 0.012, length(f)) * step(0.78, h.z);
                float pulse = pow(saturate(sin(time * 1.9 + h.x * 6.28) * 0.5 + 0.5), 8.0);
                rgb += warm * glint * pulse * artM * inkProtect * saturate(0.35 + spec) * 0.30;

                float frame = (1.0 - artM) * (1.0 - RectMaskAA(uv, float4(0.056, 0.052, 0.944, 0.286), 0.004));
                float sweep = SoftBand(uv.x * 0.6 + uv.y * 0.3, saturate(0.40 + tilt.x * 0.30), 0.12);
                rgb += pearl * frame * sweep * 0.06;
                rgb = saturate(rgb);
            }
