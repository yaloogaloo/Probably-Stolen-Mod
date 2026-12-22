// SPDX-License-Identifier: GPL-3.0-only
// Texture layers adapted from Simon Goellner's pokemon-cards-css. See NOTICE.md.
Shader "DeepSpaceTCG/PtcgFoilUI" {
 Properties {
  [PerRendererData] _MainTex ("Card", 2D) = "white" {}
  _Color ("Tint", Color) = (1,1,1,1)
  _Rank ("CardPool index", Float) = 0
  _Tilt ("Pointer", Vector) = (0,0,0,0)
  _EtchStrength ("Etch contrast", Range(0,1)) = .14
  _EtchScale ("Etch tiling", Range(.25,12)) = 3
  _GlitterStrength ("Glitter", Range(0,1)) = .55
  _RainbowStrength ("Diffraction", Range(0,1)) = .7
  _GoldTintStrength ("Gold tint", Range(0,1)) = .32
  _HoloBlend ("Foil mix", Range(0,1)) = .78
  _RRSweepPeak ("RR sweep peak", Range(0,1)) = .75
  _RRSweepHalfWidth ("RR sweep half width", Range(.001,1)) = .045
  _RRSweepTextWeight ("RR text weight", Range(0,1)) = .65
  // Optional per-card height mask (Data/FoilMasks/<id>.png). 0 = stock path only.
  _UseCustomFoil ("Use custom foil mask", Float) = 0
  _CustomReliefStrength ("Custom relief", Range(0,1)) = .42
  _HasEvoIcon ("R card has evo icon", Float) = 0
  _CustomFoilMask ("Custom height",2D)="black"{}
  _Dust ("Glitter",2D)="black"{}
  _Grain ("Grain",2D)="black"{}
  _Etch ("Illusion",2D)="gray"{}
  _Satin ("Trainer",2D)="white"{}
  _Far ("Cosmos bottom",2D)="black"{}
  _Mid ("Cosmos middle",2D)="black"{}
  _Near ("Cosmos top",2D)="black"{}
  _StencilComp ("Stencil Comparison",Float)=8
  _Stencil ("Stencil ID",Float)=0
  _StencilOp ("Stencil Operation",Float)=0
  _StencilWriteMask ("Stencil Write Mask",Float)=255
  _StencilReadMask ("Stencil Read Mask",Float)=255
  _ColorMask ("Color Mask",Float)=15
  [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Alpha Clip",Float)=0
 }
 SubShader {
  Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
  Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
  Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
  Blend One OneMinusSrcAlpha
  ColorMask [_ColorMask]
  Pass {
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
   #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
   #include "UnityCG.cginc"
   #include "UnityUI.cginc"
   sampler2D _MainTex,_Dust,_Grain,_Etch,_Satin,_Far,_Mid,_Near,_CustomFoilMask;
   float4 _Color,_TextureSampleAdd,_MainTex_TexelSize,_ClipRect,_Tilt;
   float4 _Etch_TexelSize,_CustomFoilMask_TexelSize;
   float _RRSweepPeak, _RRSweepHalfWidth, _RRSweepTextWeight;
   float _Rank, _EtchStrength, _EtchScale, _GlitterStrength;
   float _RainbowStrength, _GoldTintStrength, _HoloBlend;
   float _UseCustomFoil, _CustomReliefStrength, _HasEvoIcon;
   struct vertexIn { float4 pos:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
   struct vary { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; float2 local:TEXCOORD1; };
   vary vert(vertexIn v){
    vary o; o.local=v.pos.xy; o.pos=UnityObjectToClipPos(v.pos);
    o.color=v.color*_Color; o.uv=v.uv; return o;
   }
   float3 dodge(float3 b,float3 s){ return saturate(b/max(1-s,0.000001)); }
   float3 hardLight(float3 b,float3 s){return lerp(2*b*s,1-2*(1-b)*(1-s),step(.5,s));}
   float3 overlay(float3 b,float3 s){return hardLight(s,b);}
   float3 exclusion(float3 b,float3 s){return b+s-2*b*s;}
   float3 softLight(float3 b,float3 s){
    float3 d=lerp(((16*b-12)*b+4)*b,sqrt(b),step(.25,b));
    return lerp(b-(1-2*s)*b*(1-b),b+(2*s-1)*(d-b),step(.5,s));
   }
   float lum(float3 c){return dot(c,float3(.2126,.7152,.0722));}
   // Six spectral stops, mirrored like the cosmos gradient. Surface detail comes from textures.
   float3 spectrum(float x){
    float p=abs(frac(x)*2-1)*5;
    float3 c=lerp(float3(.86,.80,.34),float3(.47,.78,.22),saturate(p));
    c=lerp(c,float3(.23,.75,.72),saturate(p-1));
    c=lerp(c,float3(.28,.39,.82),saturate(p-2));
    c=lerp(c,float3(.67,.28,.82),saturate(p-3));
    return lerp(c,float3(.8,.22,.55),saturate(p-4));
   }
   // Height stays registered to the stock. Only the light moves with tilt.
   float etchedHeight(float2 q){
    return tex2D(_Etch,q).r + .38*tex2D(_Grain,q*.46).r;
   }
   float3 embossed(float3 baseInk,float3 tint,float2 uv,float2 t,float beam,float inkEdge,float urAngleDrive,float urMask){
    bool ur=_Rank>6.5;
    float scaleMul=ur?.82:1.0;
    float2 q=uv*float2(.89,1.26)*(_EtchScale*scaleMul);
    // Subpixel paired taps widen with the mip footprint on small cards.
    float2 ds=ur?max(_Etch_TexelSize.xy*1.30,.85*fwidth(q)):max(_Etch_TexelSize.xy,.55*fwidth(q));
    float2 x=float2(ds.x,0),y=float2(0,ds.y);
    float2 slope=float2(etchedHeight(q+x)-etchedHeight(q-x),
                        etchedHeight(q+y)-etchedHeight(q-y));
    float3 N=normalize(float3(-slope*(ur?2.20:2.00),1));
    // Orbit at a grazing angle: a head-on light erases paired edges.
    float azimuth=.68+dot(t,float2(1.65,-1.2));
    float3 L=normalize(float3(cos(azimuth),sin(azimuth),.94));
    // Subtract the flat response, preserving the sign across each ridge.
    float facing=dot(N,L)-N.z*L.z;
    float ridge=ur?smoothstep(.04,.22,facing):smoothstep(.04,.23,facing);
    float groove=ur?smoothstep(.04,.22,-facing):smoothstep(.04,.23,-facing);
    float glint=pow(saturate(dot(N,normalize(L+float3(0,0,1)))),ur?24:28);
    float mipSoft=ur?(1.0-.22*smoothstep(.0024,.0080,max(fwidth(uv).x,fwidth(uv).y))):1.0;
    float sweep=ur?urAngleDrive:smoothstep(.06,.66,beam);
    float nonUrText=1.0-.20*smoothstep(.54,.44,uv.y)*smoothstep(.07,.14,uv.y);
    float gate=sweep*(1-.96*smoothstep(.10,.40,inkEdge))*(ur?urMask*mipSoft:(.72*nonUrText));
    float3 shine=ur?lerp(float3(1,.96,.82),tint,.30):lerp(float3(1,1,1),tint,.27);
    float3 satBase=saturate(baseInk);
    float3 grooveSub=ur?(.72*groove*(satBase*float3(.55,.78,1.05))):(.80*groove*satBase);
    float3 relief=shine*ridge*(ur?(.92+1.30*glint):(.90+1.35*glint))*(1-(ur?.42:.62)*satBase)-grooveSub;
    return baseInk+_EtchStrength*gate*relief;
   }
   // Optional contour relief from _CustomFoilMask. Inactive when _UseCustomFoil==0.
   float3 ApplyCustomFoilRelief(float3 rgb,float2 uv,float2 t,float urAngleDrive,float urMask){
    if(_UseCustomFoil<.5 || _CustomReliefStrength<=0) return rgb;
    bool ur=_Rank>6.5;
    float2 ds=ur?max(_CustomFoilMask_TexelSize.xy*1.35,.90*fwidth(uv)):max(_CustomFoilMask_TexelSize.xy,.55*fwidth(uv));
    float hC=tex2D(_CustomFoilMask,uv).r;
    float hL=tex2D(_CustomFoilMask,uv-float2(ds.x,0)).r;
    float hR=tex2D(_CustomFoilMask,uv+float2(ds.x,0)).r;
    float hD=tex2D(_CustomFoilMask,uv-float2(0,ds.y)).r;
    float hU=tex2D(_CustomFoilMask,uv+float2(0,ds.y)).r;
    float2 slope=float2(hR-hL,hU-hD);
    float3 N=normalize(float3(-slope*(ur?2.65:2.55),1));
    float azimuth=.68+dot(t,float2(1.65,-1.2));
    float3 L=normalize(float3(cos(azimuth),sin(azimuth),.94));
    float facing=dot(N,L)-N.z*L.z;
    float ridge=ur?smoothstep(.04,.24,facing):smoothstep(.035,.25,facing);
    float groove=ur?smoothstep(.04,.24,-facing):smoothstep(.035,.25,-facing);
    float glint=pow(saturate(dot(N,normalize(L+float3(0,0,1)))),ur?20:22);
    float fwKill=ur?.70:.88;
    float brightKill=ur?.32:.55;
    float mipSoft=ur?(1.0-.22*smoothstep(.0022,.0075,max(fwidth(uv).x,fwidth(uv).y))):1.0;
    float gate=smoothstep(.04,.55,hC)*(1-fwKill*smoothstep(.08,.34,fwidth(lum(rgb))));
    if(ur) gate*=urAngleDrive*urMask*mipSoft;
    else gate*=.72*(1.0-.20*smoothstep(.54,.44,uv.y)*smoothstep(.07,.14,uv.y));
    float3 shine=ur?float3(1,.95,.78):float3(1,1,1);
    float3 satRgb=saturate(rgb);
    float3 grooveSub=ur?(.68*groove*(satRgb*float3(.55,.78,1.05))):(.76*groove*satRgb);
    float3 relief=shine*ridge*(ur?(.88+1.25*glint):(.85+1.25*glint))*(1-brightKill*satRgb)-grooveSub;
    return saturate(rgb+_CustomReliefStrength*gate*relief);
   }
   float3 finishCard(float3 b,float2 uv,float2 t){
    float2 p=uv-.5;
    float2 h=p-float2(.42,.40)*t;
    float light=saturate(1-dot(h,h)*2.4);
    float film=tex2D(_Grain,uv*float2(1,1.4)+t*.008).r;
    float d=dot(p,float2(.731,.682))+dot(t,float2(.37,.24));
    float3 wave=spectrum(.18+d*.74+film*.12);
    wave=lerp(float3(.5,.5,.5),wave,_RainbowStrength);
    float3 outputColor=b;
    if(_Rank<2.5){
     // Common portrait window on standard SV prints, UV origin bottom left.
     float2 m=min(uv-float2(.079,.528),float2(.921,.894)-uv);
     float art=smoothstep(0,.004,min(m.x,m.y));
     if(_HasEvoIcon>.5){
      float2 evoD=(uv-float2(.088,.888))/float2(.088,.076);
      art*=smoothstep(.97,1.03,length(evoD));
     }
     float4 mid=tex2D(_Mid,uv+t*.034),nearLayer=tex2D(_Near,uv-t*.064);
     float3 sky=tex2D(_Far,uv+t*.015).rgb+mid.rgb*mid.a+nearLayer.rgb*nearLayer.a;
     float3 tint=lerp(lum(wave).xxx,wave,.8);
     float3 stars=saturate((sky*1.65+.26*light)*tint);
     outputColor=lerp(b,lerp(softLight(b,tint),dodge(b,stars)+sky*.32,.72),art*.72);
    }
    else {
     float dust=tex2D(_Dust,uv*float2(.81,1.02)+t*.019).r;
     float beam=saturate(1-abs(d)*2.95);
     float3 hue=saturate((wave-.5)*1.45+.5);
     if(_Rank<3.5){
      // Keep the original profile for star pins and diagonal glints only.
      float rrBeam=pow(saturate(1-abs(d)*5.8),3.1);
      float xSweep=d/max(.001,_RRSweepHalfWidth);
      float textZone=(1-smoothstep(.44,.54,uv.y))*smoothstep(.07,.14,uv.y);
      float rrSweep=_RRSweepPeak*exp2(-xSweep*xSweep)*lerp(1,_RRSweepTextWeight,textZone);
      float3 band=hardLight(b,hue);
      float2 starUvA=uv*float2(1.25,1.65)+t*float2(.032,.022);
      float2 starUvB=float2(uv.x*1.45+uv.y*.45,uv.y*1.85-uv.x*.45)-t*float2(.028,.036)+.37;
      float dA=tex2D(_Dust,starUvA).r;
      float dB=tex2D(_Dust,starUvB).r;
      float starPin=pow(saturate((dA*dB-.14)*3.8),1.8)*(.35+1.15*rrBeam+.45*light);
      float diagSpark=smoothstep(.56,.88,max(dA,dB))*(.22+.78*rrBeam);
      float3 starTint=lerp(float3(1,1,1),hue,.62);
      float crisp=(starPin*.65+diagSpark*.28)*_GlitterStrength;
      float3 spark=hue*saturate(dust*.72*_GlitterStrength+rrSweep*.15*_RainbowStrength);
      outputColor=lerp(b,band,.09+.21*rrSweep)+
        (dodge(b,spark)-b)*.18+hue*rrSweep*.045*_RainbowStrength+
        starTint*crisp*(.26+.32*rrBeam);
     }
     else if(_Rank<4.5){
      // AR was near-matte: satin exclusion + tiny sheen add left almost no rainbow slide.
      // Full-card soft diagonal rainbow + fine glitter; no emboss (SR+/custom only).
      float ink=1-.88*smoothstep(.08,.30,fwidth(lum(b)));
      float slide=dot(uv,float2(.52,1.08))+dot(t,float2(.58,.38));
      float3 aurora=spectrum(.10+slide*.62+film*.10);
      aurora=lerp(float3(.5,.5,.5),aurora,saturate(_RainbowStrength*1.12));
      float3 tint=saturate((aurora-.5)*1.5+.5);
      float silk=tex2D(_Satin,uv*float2(1.7,2.35)-t*.03).r;
      float3 holo=lerp(b,overlay(b,tint),.20+.18*silk);
      holo=lerp(holo,softLight(holo,tint),.30);
      holo+=tint*(.06+.14*light)*_RainbowStrength*ink;
      float glints=saturate((dust-.30)*2.45)*_GlitterStrength;
      holo=lerp(holo,dodge(saturate(holo),glints*tint*(.28+.5*light)),.38*ink);
      float wash=pow(saturate(1-abs(slide-.15)*.7),1.7);
      holo+=tint*wash*.055*_RainbowStrength*ink;
      outputColor=lerp(b,holo,.55*ink+.22);
     }
     else {
      // Keep high-contrast printed lettering clear of the engraved highlights.
      float inkEdge=fwidth(lum(b));
      bool gold=_Rank>6.5;
      float3 tint=gold?lerp(float3(.96,.74,.28),float3(1,.82,.30),saturate(_GoldTintStrength*2.0)):hue;
      float urBand=pow(saturate(1-abs(d)*3.8),1.9);
      float urCore=pow(saturate(1-abs(d)*7.2),2.3);
      float urEmbossBand=pow(saturate(1-abs(d)*2.8),1.6);
      float urAngleDrive=lerp(.45,1.0,urEmbossBand);
      float inkMask=1-.88*smoothstep(.07,.28,inkEdge);
      float urTextZone=(1-.38*smoothstep(.52,.42,uv.y)*smoothstep(.08,.15,uv.y))
                       *(1-.28*smoothstep(.78,.85,uv.y)*smoothstep(.96,.91,uv.y));
      float rgbEdge=length(fwidth(b));
      float nonGoldChroma=saturate((max(b.b,b.g-b.r*.88)-min(b.r,min(b.g,b.b)))*2.2+saturate(b.r-b.g*1.35)*1.4);
      float urSubjectMask=max(.58,(1-.45*smoothstep(.05,.24,rgbEdge))*(1-.42*nonGoldChroma));
      float urEmbossMask=urTextZone*urSubjectMask;
      float urClear=inkMask*urEmbossMask;
      float3 result;
      if(gold){
       // Warm amber-gold dark base (no gray-black muddying) + bright additive prismatic & gold sheen.
       float3 urBase=lerp(b,b*float3(1.02,.93,.72),_GoldTintStrength*.55);
       float3 amberMod=lerp(float3(.96,.84,.64),float3(1.02,1.0,.96),saturate(light*.75+urBand*.45));
       float3 urFoil=lerp(urBase*amberMod,softLight(urBase,tint),(.16+.30*urBand)*urClear);
       float3 urPrism=saturate(lerp(float3(1,.96,.88),spectrum(.18+d*.85+film*.08),.78));
       urFoil+=urPrism*urBand*(.16+.16*urCore)*_RainbowStrength*(.48+.52*light)*urClear;
       urFoil+=float3(1,.91,.56)*(urBand*.18+urCore*.28)*(.48+.52*light)*urClear;
       result=lerp(urBase,urFoil,.82);
      } else {
       float3 metal=b;
       float3 foil=lerp(metal,overlay(metal,tint),.25+.37*light);
       result=lerp(metal,foil,_Rank<5.5?.52:.73);
      }
      result=embossed(result,tint,uv,t,beam,inkEdge,urAngleDrive,urEmbossMask);
      // UR only: contour relief after gold/emboss, before glitter HF so fwidth gate stays open.
      if(gold) result=ApplyCustomFoilRelief(result,uv,t,urAngleDrive,urEmbossMask);
      if(_Rank>5.5){
       float reverseDust=tex2D(_Dust,uv*float2(1.18,1.5)-t*.037+.55).r;
       if(gold){
        float urGlints=saturate((max(dust,reverseDust)-.46)*3.0);
        float urBandGate=.32+.68*urEmbossBand;
        float3 spark=_GlitterStrength*urGlints*urBandGate*(.30+.55*light)*tint*urClear;
        result=lerp(result,dodge(saturate(result),spark),.42)+spark*.22;
       } else {
        float glints=saturate((max(dust,reverseDust)-.37)*2.7);
        float3 spark=_GlitterStrength*glints*(.34+.6*light)*tint;
        result=lerp(result,dodge(saturate(result),spark),.55)+spark*.28;
       }
      }
      outputColor=result;
     }
    }
    return outputColor;
   }
   float4 frag(vary i):SV_Target{
    float4 c=tex2D(_MainTex,i.uv)+_TextureSampleAdd;
    if(_Rank>=1.5 && _HoloBlend>0){
     #ifndef UNITY_COLORSPACE_GAMMA
      c.rgb=LinearToGammaSpace(c.rgb);
     #endif
     c.rgb=lerp(c.rgb,saturate(finishCard(c.rgb,i.uv,_Tilt.xy)),_HoloBlend);
     // UR already applied inside finishCard (pre-glitter); keep post-pass for SR/SAR masks.
     if(_Rank<=6.5) c.rgb=ApplyCustomFoilRelief(c.rgb,i.uv,_Tilt.xy,1.0,1.0);
     #ifndef UNITY_COLORSPACE_GAMMA
      c.rgb=GammaToLinearSpace(c.rgb);
     #endif
    }
    c*=i.color;
    #ifdef UNITY_UI_CLIP_RECT
     c.a*=UnityGet2DClipping(i.local,_ClipRect);
    #endif
    #ifdef UNITY_UI_ALPHACLIP
     clip(c.a-.001);
    #endif
    return float4(c.rgb*c.a,c.a);
   }
   ENDCG
  }
 }
}
