Shader "DeepSpaceYGO/UpstreamSer"
{
    Properties
    {
        _MainTex ("Card", 2D) = "white" {}
        _MaskTex ("Mask", 2D) = "white" {}
        _StampTex ("Stamp", 2D) = "black" {}
        _Mode ("Mode", Float) = 0
        _SrcBlend ("Src", Float) = 5
        _DstBlend ("Dst", Float) = 10
        _SrcBlendA ("SrcA", Float) = 5
        _DstBlendA ("DstA", Float) = 10
    }
    SubShader
    {
        Tags { "Queue"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend [_SrcBlend] [_DstBlend], [_SrcBlendA] [_DstBlendA]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            sampler2D _MaskTex;
            sampler2D _StampTex;
            float4 _MainTex_TexelSize;
            float _Mode;
            float2 _Resolution;
            float2 _Center;
            float2 _Tilt;
            float _Dist;
            float _Focal;
            float4 _Content;
            float _Margin;
            float _TimeSec;
            float2 _View;
            float2 _ViewPt;
            float2 _Mouse;
            float _Aspect;
            float _Seed;
            float4 _CardRound;
            float4 _RectArtOuter;
            float4 _RectArtInner;
            float4 _RectTextBox;
            float4 _RectStar;
            float4 _CircleAttr;
            float4 _P0;
            float4 _P1;
            float4 _P2;
            float4 _Col;

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };

            float fract1(float x) { precise float v = x - floor(x); return v; }
            float2 fract2(float2 p) { precise float2 v = p - floor(p); return v; }
            float3 fract3(float3 p) { precise float3 v = p - floor(p); return v; }
            float gstep(float edge0, float edge1, float x)
            {
                float t = saturate((x - edge0) / (edge1 - edge0));
                return t * t * (3.0 - 2.0 * t);
            }

            float2 SampleUV(float2 uv) { return float2(uv.x, 1.0 - uv.y); }

            float4 SampleTex(sampler2D tex, float2 uv) { return tex2D(tex, SampleUV(uv)); }

            float2 cardUV(float2 uv) { return (uv - _Content.xy) / (_Content.zw - _Content.xy); }

            float cardMask(float2 uv)
            {
                if (_CardRound.x <= 0.0)
                    return (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) ? 0.0 : 1.0;
                float2 p = float2(uv.x * _Aspect, uv.y);
                float2 hc = float2(_Aspect, 1.0) * 0.5;
                float2 d = abs(p - hc) - (hc - float2(_CardRound.x, _CardRound.x));
                float sdf = length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - _CardRound.x;
                return 1.0 - gstep(0.0, _CardRound.y, sdf);
            }

            float4 cardTex(float2 uv)
            {
                float4 t = SampleTex(_MainTex, uv);
                t.a *= cardMask(uv);
                return t;
            }

            float luma(float3 c) { return dot(c, float3(0.2126, 0.7152, 0.0722)); }

            float3 hsv2rgb(float3 c)
            {
                float3 p = abs(fract3(c.xxx + float3(0.0, 2.0 / 3.0, 1.0 / 3.0)) * 6.0 - 3.0);
                return c.z * lerp(float3(1.0, 1.0, 1.0), saturate(p - 1.0), c.y);
            }

            float hash21(float2 p)
            {
                precise float2 q = p * float2(123.34, 456.21);
                q = fract2(q);
                precise float d = dot(q, q + 45.32);
                q = q + d;
                precise float prod = q.x * q.y;
                return fract1(prod);
            }

            float vnoise(float2 p)
            {
                float2 i = floor(p), f = fract2(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i);
                float b = hash21(i + float2(1.0, 0.0));
                float c = hash21(i + float2(0.0, 1.0));
                float d = hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float fbm(float2 p)
            {
                float s = 0.0, a = 0.5;
                for (int i = 0; i < 5; i++) { s += a * vnoise(p); p = p * 2.03 + 17.1; a *= 0.5; }
                return s;
            }

            float modglsl(float x, float y) { return x - y * floor(x / y); }

            float stampAt(float2 cellIndex, float2 f)
            {
                return SampleTex(_StampTex, (cellIndex + f) * float2(0.25, 0.5)).a;
            }

            float rectMask(float2 cu, float4 r, float soft)
            {
                float mx = gstep(r.x - soft, r.x + soft, cu.x) * (1.0 - gstep(r.z - soft, r.z + soft, cu.x));
                float my = gstep(r.y - soft, r.y + soft, cu.y) * (1.0 - gstep(r.w - soft, r.w + soft, cu.y));
                return mx * my;
            }

            float circleMask(float2 cu, float4 c)
            {
                float2 d = float2((cu.x - c.x) * _Aspect, cu.y - c.y);
                float soft = max(c.w, 0.0005);
                return 1.0 - gstep(c.z - soft, c.z + soft, length(d));
            }

            float pickMask(float4 m, float sel, float2 uv)
            {
                float2 cu = cardUV(uv);
                float outer = rectMask(cu, _RectArtOuter, 0.006);
                float inner = rectMask(cu, _RectArtInner, 0.005);
                float text = rectMask(cu, _RectTextBox, 0.005);
                float card = m.a;
                float frame = card * (1.0 - outer) * (1.0 - text);
                float ring = outer * (1.0 - inner);
                float s = floor(sel + 0.5);
                if (s < 0.5) return card;
                if (s < 1.5) return inner;
                if (s < 2.5) return frame;
                if (s < 3.5) return m.r;
                if (s < 4.5) return text;
                if (s < 5.5) return max(inner, frame);
                if (s < 6.5) return max(frame, ring);
                if (s < 7.5) return max(frame, ring);
                if (s < 8.5)
                {
                    float g = luma(cardTex(uv).rgb);
                    return text * (1.0 - gstep(0.25, 0.70, g));
                }
                if (s < 9.5) return max(frame, m.r);
                if (s < 10.5) return max(inner, m.r);
                if (s < 11.5) return rectMask(cu, _RectStar, 0.004);
                if (s < 12.5) return circleMask(cu, _CircleAttr);
                if (s < 13.5) return max(rectMask(cu, _RectStar, 0.004), circleMask(cu, _CircleAttr));
                return card;
            }

            float3 spectrum(float ph, float grain)
            {
                float s = 0.5 + 0.5 * sin(ph * 6.28318530718);
                float b = pow(saturate(s), max(grain, 0.05));
                float3 hue = hsv2rgb(float3(fract1(ph * 0.62 + 0.05), 0.78, 1.0));
                return lerp(float3(1.0, 1.0, 1.0), hue, b);
            }

            float3 overlaySpec(float3 baseCol, float3 spec, float dark)
            {
                float g = luma(baseCol);
                float w = lerp(1.0, 1.0 - g, saturate(dark));
                float3 col = lerp(baseCol, baseCol * (0.45 + 0.85 * spec), w);
                return col + spec * w * 0.22;
            }

            float2 isoUV(float2 cu) { return float2(cu.x * _Aspect, cu.y); }
            float2 squareGrid(float2 cu, float size) { return float2(cu.x / _Aspect, cu.y) / size; }
            float cover(float mask, float strength) { return saturate(mask * strength); }

            float4 effectBase(float2 uv) { return cardTex(uv); }

            float4 effectDiagonal(float2 uv)
            {
                float4 tex = cardTex(uv);
                float4 m = SampleTex(_MaskTex, uv);
                float region = pickMask(m, _P1.w, uv);
                if (region < 0.004) return float4(tex.rgb, 0.0);
                float2 spy = isoUV(cardUV(uv));
                float ca = cos(_P1.x), sa = sin(_P1.x);
                float d1 = (spy.x * ca + spy.y * sa) * _P0.y;
                float d2 = (spy.x * (-sa) + spy.y * ca) * _P0.y * 0.41;
                float2 g = float2(d1, d2);
                float cell = hash21(floor(g) + _Seed);
                float2 f = fract2(g);
                float e1 = min(f.x, 1.0 - f.x);
                float e2 = min(f.y, 1.0 - f.y);
                float edge = min(e1, e2);
                float crack = gstep(0.075, 0.0, edge);
                float ph = cell * 0.85 + (f.x + f.y) * 0.13
                         + _View.x * _P1.y + _View.y * _P1.y * 0.55 + _TimeSec * 0.035;
                float3 spec = spectrum(ph, 1.0 + 9.0 * (0.5 - edge));
                spec += float3(0.80, 0.88, 1.0) * crack * 0.85;
                float3 col = overlaySpec(tex.rgb, spec, _P0.w);
                return float4(col, tex.a * cover(region, _P0.x));
            }

            float4 effectGlitter(float2 uv)
            {
                float4 tex = cardTex(uv);
                float4 m = SampleTex(_MaskTex, uv);
                float region = pickMask(m, _P1.w, uv);
                if (region < 0.004) return float4(0.0, 0.0, 0.0, 1.0);
                float2 g = squareGrid(cardUV(uv), 1.0 / max(_P0.y, 0.001));
                float2 id = floor(g), f = fract2(g);
                float tw = hash21(id + floor(_TimeSec * _P0.w) * 7.13 + _Seed);
                float2 c = float2(hash21(id + 1.7 + _Seed), hash21(id + 3.1 + _Seed));
                float dd = length(f - c);
                float sp = gstep(_P0.z, 0.0, dd) * step(0.68, tw);
                float3 tint = lerp(float3(1.0, 1.0, 1.0), hsv2rgb(float3(fract1(hash21(id + 5.5) + _View.x * 0.3), 0.5, 1.0)), 0.45);
                float3 add = tint * sp * _P0.x * region * (0.55 + 0.55 * luma(tex.rgb));
                return float4(add, 1.0);
            }

            float4 effectHolo(float2 uv)
            {
                float4 tex = cardTex(uv);
                float4 m = SampleTex(_MaskTex, uv);
                float region = pickMask(m, _P1.w, uv);
                if (region < 0.004) return float4(tex.rgb, 0.0);
                float2 spy = isoUV(cardUV(uv));
                float warp = (fbm(spy * _P0.y + _Seed) - 0.5) * _P0.w;
                float ph = (spy.x * 0.95 + spy.y * 0.62) * 0.9 + warp
                         + _View.x * _P1.y + _View.y * _P1.y * 0.62
                         + _TimeSec * _P2.x + _P1.x;
                float3 spec = spectrum(ph, _P0.z);
                float grain = 0.82 + 0.36 * vnoise(spy * 260.0 + _Seed);
                spec *= lerp(1.0, grain, _P2.y);
                float3 col = overlaySpec(tex.rgb, spec, _P1.z);
                return float4(col, tex.a * cover(region, _P0.x));
            }

            float4 effectGloss(float2 uv)
            {
                float4 tex = cardTex(uv);
                float4 m = SampleTex(_MaskTex, uv);
                float region = pickMask(m, _P1.w, uv);
                if (region < 0.004) return float4(0.0, 0.0, 0.0, 1.0);
                float2 spy = isoUV(cardUV(uv));
                float s = sin((spy.x * 1.15 + spy.y * 0.55) * _P0.y
                            - _TimeSec * _P0.w + _View.x * _P1.x);
                float band = 0.22 + 0.78 * pow(abs(s), max(_P0.z, 0.5));
                float3 add = float3(band, band, band) * _P0.x * region * (0.35 + 0.65 * luma(tex.rgb));
                return float4(add, 1.0);
            }

            float4 effectName(float2 uv)
            {
                float4 tex = cardTex(uv);
                float4 m = SampleTex(_MaskTex, uv);
                if (m.r < 0.004) return float4(tex.rgb, 0.0);
                float2 cu = cardUV(uv);
                float t = fract1(cu.y * _P1.x + _P1.y);
                float band = 0.5 + 0.5 * sin(t * 6.28318530718);
                float g = luma(tex.rgb);
                float3 metal = _Col.rgb * (0.50 + _P0.y * band) * (0.70 + 0.70 * (1.0 - g));
                metal += _Col.rgb * pow(band, 6.0) * 0.30;
                float2 sp = float2(cu.x / _Aspect, cu.y) * 320.0;
                float tw = hash21(floor(sp) + floor(_TimeSec * 7.0) * 3.77 + _Seed);
                metal += float3(1.0, 1.0, 1.0) * step(0.972, tw) * _P0.z;
                return float4(metal, tex.a * cover(m.r, _P0.x));
            }

            float4 effectEmboss(float2 uv)
            {
                float4 tex = cardTex(uv);
                float4 m = SampleTex(_MaskTex, uv);
                float region = pickMask(m, _P1.x, uv);
                if (region < 0.004) return float4(tex.rgb, 0.0);
                float2 ts = 1.0 / _Resolution;
                float sc = _P1.y;
                float hl = luma(cardTex(uv - float2(ts.x, 0.0)).rgb);
                float hr = luma(cardTex(uv + float2(ts.x, 0.0)).rgb);
                float hu = luma(cardTex(uv - float2(0.0, ts.y)).rgb);
                float hd = luma(cardTex(uv + float2(0.0, ts.y)).rgb);
                float3 n = normalize(float3((hl - hr) * sc, (hu - hd) * sc, 1.0));
                float3 L = normalize(float3(cos(_P0.y), sin(_P0.y), max(_P1.z, 0.05)));
                float diff = max(dot(n, L), 0.0);
                float spec = pow(max(dot(reflect(-L, n), float3(0.0, 0.0, 1.0)), 0.0), 26.0);
                float g = luma(tex.rgb);
                float3 relief = tex.rgb * (0.52 + 0.95 * diff) + _Col.rgb * spec * _P0.w;
                float3 metal = _Col.rgb * (0.30 + 0.95 * pow(g, 1.4)) * (0.55 + 0.85 * diff);
                metal += float3(1.0, 1.0, 1.0) * spec * _P0.w * 0.6;
                float3 col = lerp(relief, metal, saturate(_P0.z));
                return float4(col, tex.a * cover(region, _P0.x));
            }

            float4 effectMetal(float2 uv)
            {
                float4 tex = cardTex(uv);
                float4 m = SampleTex(_MaskTex, uv);
                float region = pickMask(m, _P1.x, uv);
                if (region < 0.004) return float4(tex.rgb, 0.0);
                float2 spy = isoUV(cardUV(uv));
                float brush = fbm(float2(spy.x * _P0.y, spy.y * _P0.y * max(_P0.z, 0.02)) + _Seed);
                float g = saturate(luma(tex.rgb));
                float shade = 0.08 + 0.98 * pow(g, 0.90);
                float3 foil = _Col.rgb * shade * (0.80 + 0.42 * brush);
                float3 gilt = lerp(tex.rgb, _Col.rgb * shade, 0.72);
                float3 metal = lerp(foil, gilt, saturate(_P1.z));
                float sw = pow(max(0.0, sin((spy.x + spy.y) * 2.1 + _View.x * 3.0 + _TimeSec * 0.22)), 6.0);
                metal += _Col.rgb * sw * _P0.w * 1.4;
                return float4(metal, tex.a * cover(region, _P0.x));
            }

            float4 effectStamp(float2 uv)
            {
                float4 tex = cardTex(uv);
                float4 m = SampleTex(_MaskTex, uv);
                float region = pickMask(m, _P0.w, uv);
                if (region < 0.004) return float4(tex.rgb, 0.0);
                float2 g = squareGrid(cardUV(uv), _P0.y) + _P2.xy;
                float2 id = floor(g);
                float2 f = fract2(g + float2(modglsl(id.y, 2.0) * 0.5, 0.0));
                float a = stampAt(_P1.xy, f);
                float3 tint = lerp(_Col.rgb * 0.55, float3(1.0, 1.0, 1.0), 0.35);
                float3 col = lerp(tex.rgb, tint, a);
                return float4(col, tex.a * cover(a, _P0.x) * region);
            }

            float4 effectGhost(float2 uv)
            {
                float4 tex = cardTex(uv);
                float4 m = SampleTex(_MaskTex, uv);
                float region = pickMask(m, _P1.x, uv);
                if (region < 0.004) return float4(tex.rgb, 0.0);
                float g = luma(tex.rgb);
                float gg = pow(saturate(gstep(0.02, 0.92, g)), max(_P0.z, 0.05));
                float3 silver = lerp(float3(0.26, 0.31, 0.44), float3(1.0, 1.0, 1.0), gg);
                silver *= float3(0.93, 0.98, 1.10);
                float2 spy = isoUV(cardUV(uv));
                float ph = spy.x * 0.8 + spy.y * 0.5 + (fbm(spy * 2.2 + _Seed) - 0.5) * 0.9
                         + _View.x * 1.35 + _View.y * 1.35 * 0.6 + _TimeSec * 0.05;
                float3 spec = spectrum(ph, 3.0);
                float glow = pow(gg, 3.0) * _P0.w;
                float3 ghost = silver + spec * glow * _P0.y + float3(glow * 0.30, glow * 0.30, glow * 0.30);
                float hb = pow(0.5 + 0.5 * sin((_View.x * _P2.x + _View.y * _P2.x * 0.7
                                              + _TimeSec * _P2.y) * 6.28318530718 + _P1.w), 2.0)
                         * saturate(_P1.y);
                float hwarp = (fbm(spy * _P1.z + _Seed) - 0.5) * 0.55;
                float hph = (spy.x * 0.95 + spy.y * 0.62) * 0.9 + hwarp
                          + _View.x * 1.35 + _View.y * 1.35 * 0.62 + _TimeSec * _P2.y * 3.0;
                float3 hspec = spectrum(hph, 3.0) * (0.82 + 0.36 * vnoise(spy * 260.0 + _Seed));
                float3 holo = overlaySpec(tex.rgb, hspec, 0.55);
                float3 col = lerp(ghost, holo, hb);
                return float4(col, tex.a * cover(region, _P0.x));
            }

            float4 effectRainbow(float2 uv)
            {
                float4 tex = cardTex(uv);
                float4 m = SampleTex(_MaskTex, uv);
                float region = pickMask(m, _P1.x, uv);
                if (region < 0.004) return float4(tex.rgb, 0.0);
                float2 cu = cardUV(uv);
                float2 d = (cu - _ViewPt) * float2(_Aspect, 1.0);
                float r = length(d);
                float a = atan2(d.y, d.x) / 6.28318530718;
                float ph = a + r * 1.9 - _View.x * 0.55 + _P1.y;
                float3 rain = hsv2rgb(float3(fract1(ph + 0.5), saturate(_P0.y), 1.0));
                float3 spec = lerp(spectrum(ph, 0.7), rain, 0.7);
                float k = lerp(1.0, gstep(1.15, 0.0, r), saturate(_P0.z));
                float g = luma(tex.rgb);
                float3 col = tex.rgb * 0.16 + spec * (0.50 + 0.80 * g);
                return float4(col, tex.a * cover(region * k, _P0.x));
            }

            float4 effectParallel(float2 uv)
            {
                float4 tex = cardTex(uv);
                float4 m = SampleTex(_MaskTex, uv);
                float region = pickMask(m, _P1.w, uv);
                if (region < 0.004) return float4(tex.rgb, 0.0);
                float2 spy = isoUV(cardUV(uv));
                float ca = cos(_P1.z), sa = sin(_P1.z);
                float across = dot(spy, float2(ca, sa)) * _P0.y;
                float along = dot(spy, float2(-sa, ca)) * _P0.y * 0.075;
                float grain = fbm(float2(across, along) + _Seed * 4.7);
                float sheen = pow(saturate((grain - 0.16) * 1.55), _P0.z * 0.75);
                float bandPh = (spy.x * (-sa) + spy.y * ca) * _P1.x
                             + _View.x * _P1.y + _View.y * _P1.y * 0.5 + _TimeSec * 0.05;
                float3 spec = spectrum(bandPh, 1.7);
                spec *= 0.42 + 1.00 * sheen;
                float3 col = overlaySpec(tex.rgb, spec, _P0.w);
                return float4(col, tex.a * cover(region, _P0.x));
            }

            v2f vert(appdata v)
            {
                v2f o;
                o.uv = v.uv;
                float3 p = float3(v.vertex.xy - _Center, 0.0);
                float cy = cos(_Tilt.y), sy = sin(_Tilt.y);
                p = float3(p.x * cy + p.z * sy, p.y, -p.x * sy + p.z * cy);
                float cx = cos(_Tilt.x), sx = sin(_Tilt.x);
                p = float3(p.x, p.y * cx - p.z * sx, p.y * sx + p.z * cx);
                float z = max(p.z + _Dist, _Focal * 0.25);
                float k = _Focal / z;
                float2 screen = _Center + p.xy * k;
                // Upstream NDC matches WebGL (Y up). D3D11 render targets store the
                // opposite vertical origin, so the clip Y is flipped once here.
                float2 ndc = float2(screen.x / _Resolution.x * 2.0 - 1.0,
                                    screen.y / _Resolution.y * 2.0 - 1.0);
                float w = z / _Dist;
                o.pos = float4(ndc * w, 0.0, w);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                if (_Mode < 0.5) return effectBase(i.uv);
                if (_Mode < 1.5) return effectDiagonal(i.uv);
                if (_Mode < 2.5) return effectGlitter(i.uv);
                if (_Mode < 3.5) return effectHolo(i.uv);
                if (_Mode < 4.5) return effectGloss(i.uv);
                if (_Mode < 5.5) return effectName(i.uv);
                if (_Mode < 6.5) return effectEmboss(i.uv);
                if (_Mode < 7.5) return effectMetal(i.uv);
                if (_Mode < 8.5) return effectStamp(i.uv);
                if (_Mode < 9.5) return effectGhost(i.uv);
                if (_Mode < 10.5) return effectRainbow(i.uv);
                return effectParallel(i.uv);
            }
            ENDHLSL
        }
    }
}
