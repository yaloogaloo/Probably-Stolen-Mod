            // W3C non-separable Color blend: set luminosity and clip without clipping the hue.
            float lumCSS(float3 c){return dot(c,float3(.30,.59,.11));}
            float3 colorCSS(float3 back,float3 src)
            {
                float l=lumCSS(back);
                float3 c=src+(l-lumCSS(src));
                float lo=min(c.r,min(c.g,c.b)), hi=max(c.r,max(c.g,c.b));
                if(lo<0)c=l+(c-l)*l/max(.00001,l-lo);
                if(hi>1)c=l+(c-l)*(1-l)/max(.00001,hi-l);
                return saturate(c);
            }
            float3 satCSS(float3 c,float amount)
            {
                float l=dot(c,float3(.213,.715,.072));
                return saturate(lerp(l.xxx,c,amount));
            }
            float3 rainbowCSS(float x)
            {
                float t=frac(x)*9;
                float3 orange=float3(1,120.0/255,0), yellow=float3(1,1,0);
                float3 green=float3(0,1,0), cyan=float3(0,1,1),blue=float3(0,120.0/255,1);
                t=min(t,10-t);
                if(t<1)return orange;
                if(t<2)return lerp(orange,yellow,t-1);
                if(t<3)return lerp(yellow,green,t-2);
                if(t<4)return lerp(green,cyan,t-3);
                return lerp(cyan,blue,t-4);
            }
            float circleCSS(float2 p,float r){return saturate(.5+(r-length(p))*1.25);}
            // Isolated V4 port of Experiment.shader: same CSS hue, moving grid,
            // Color -> color dodge, diffuse and specular order. All inputs are in card UV.
            sampler2D _FoilV4Glitter;
            float _V4Saturation, _V4Direction, _V4Coupling;
            float _V4Art, _V4Frame, _V4Diffuse;

            // Roll only the last part of a dodge highlight into the remaining display range.
            float3 v4Dodge(float3 base, float3 light)
            {
                float3 delta = base * light / max(.0001,1-light);
                float3 head = max(1-base,.0001);
                float3 x = delta / head;
                return saturate(base + head * (min(x,.68) + .32 * (1-exp2(-4.508 * max(x-.68,0)))));
            }

            void ApplyFoilV4(inout float3 rgb, float2 uv, float2 tilt, float art, float rank,
                out float micro, out float region, out float weight, out float3 source, out float3 contribution)
            {
                float3 orig=rgb;
                bool gold=rank>6.5;
                float2 size=float2(354,516), p=float2(uv.x,1-uv.y)*size;
                float2 pointer=tilt*float2(177,-258);
                float motion=saturate(length(tilt));
                float op=saturate(1.825-length(pointer)/length(size*.5));
                float active=lerp(saturate(_RestMix),op,smoothstep(0,.76,motion));
                float2 q=p-.8, box=size-1.6;

                // C's three white bands: broaden and bend with different periods.
                // The macro field has no dependence on facet coverage.
                bool diagonal=rank<5.5;
                // Keep the broad V4 field continuous. Change its incidence, not the card UV.
                float2 center=box*.5;
                float2 local=q-center;
                float2 ray=diagonal ? center+float2(local.x+local.y,local.y-local.x)*.707107 : q;
                float y=ray.y+.2*pointer.y+24*sin((ray.x+pointer.x)*.014);
                float x=ray.x+.2*pointer.x+32*sin((ray.y-pointer.y)*.009);
                float lineY=1-smoothstep(.015,.194,abs(frac(y/187)-.5));
                float lineX=1-smoothstep(.012,.158,abs(frac(x/159)-.6));
                float thin=1-smoothstep(0,.108,abs(frac((ray.x+.4*pointer.x+.23*ray.y)/229)-.6));
                float field=1-(1-26.0/255)*(1-lineY*.79)*(1-lineX*.81)*(1-thin*.64);

                // Replace the source card's hard-coded stars with fitted frame and art masks.
                float title=RectMaskAA(uv,float4(.049,.868,.951,.961),.008);
                float textBox=RectMaskAA(uv,float4(.059,.054,.942,.286),.01);
                // Frame flashes stay outside the star strip, title bevel and rules panel.
                float starStrip=RectMaskAA(uv,float4(.06,.826,.94,.881),.009);
                float frame=_V4Frame*(1-title)*(1-textBox)*(1-.75*starStrip);
                region=lerp(frame,_V4Art,art);
                float2 radial=frac(q/1.6)-.5;
                float textureC=(1-.5*saturate(length(radial)*1.414214))*(1-.75*(1-abs(2*frac(q.y/2.4)-1)));
                float incidence=.5+.5*(abs(tilt.x)-abs(tilt.y));
                if(!diagonal)
                {
                    float dominant=lerp(lineY,lineX,incidence);
                    field=lerp(field,dominant,gold ? .20 : .38);
                }
                float lightness=field*lerp(.59,textureC,.20);
                float2 axis=float2(.5,-.8660254);
                float2 pos=q+size+pointer*2-1.5*box;
                float phase=(dot(pos,axis)+1.5*dot(abs(axis),box))/480;
                float3 metal=gold ? float3(1,.815,.45) : float3(.82,.93,1);
                float3 spectrum=rainbowCSS(phase);
                if(!diagonal)
                {
                    // Two prismatic families follow the axial reflection, not the silver sweep.
                    float hx=(pos.x+box.x*1.5)/480;
                    float hy=(box.y*1.5-pos.y)/480;
                    spectrum=lerp(rainbowCSS(hy),rainbowCSS(hx),incidence);
                }
                // MSE packed R/GB carries reflection coverage and a direction per facet.
                // Preserve registered raw RGBA for local chroma, without reprinting the stock.
                float2 suv=uv*max(.01,_FoilTiling);
                // Square texels on a portrait card preserve Secret Foil's 1:1 slope.
                if(diagonal) suv=(suv-.5*_FoilTiling)*float2(.80,.80/_CardAspect)+.5*_FoilTiling;
                float4 packed=rank<5.5?tex2D(_FoilV3Diag,suv):tex2D(_FoilV3Ortho,suv);
                float4 raw=rank<5.5?tex2D(_FoilCross,suv):tex2D(_FoilDiag,uv);
                float2 facet=packed.gb*(2/max(.01,packed.r))-1;
                float2 delta=facet-tilt*(.78*_V4Direction)+(uv-.5)*.72;
                float flash=exp2(-5.3*dot(delta,delta));
                float cell=packed.r;
                if(rank>5.5)cell*=1+.69*(1-cell);
                float4 fleck=tex2D(_FoilV4Glitter,uv);
                float2 response=exp2(-7.5*delta*delta);
                if(diagonal) cell=smoothstep(.19,.89,cell);
                float aligned=diagonal ? flash : lerp(response.y,response.x,incidence);
                float facetLight=diagonal ? flash : .45*flash+.55*aligned;
                float facetMask=saturate(cell*_SparkleStrength);
                micro=saturate(facetMask*(.24+.76*facetLight)+fleck.a*.32*_SparkleStrength);

                // Coverage modifies dispersion and specular response, but never gates the macro layer.
                float split=diagonal ? (facet.x-facet.y)*.065 : lerp(facet.y,facet.x,incidence)*.15;
                float3 diffracted=rainbowCSS(phase+split);
                float coupled=facetMask*_V4Coupling;
                float3 localHue=lerp(spectrum,diffracted,saturate(coupled*(.40+.55*aligned)));
                float chroma=diagonal ? .56 : .63;
                // Dispersion at the shoulder, champagne at the peak.
                float shoulder=gold ? smoothstep(.20,.48,field)*(1-smoothstep(.54,.79,field)) : 0;
                if(gold)
                {
                    chroma=.16+.29*saturate(1-field)+.33*shoulder;
                    localHue=lerp(localHue,diffracted,saturate(.68*shoulder*_V4Coupling));
                }
                float3 tint=lerp(metal,localHue,saturate(chroma+micro*_V4Coupling*(gold?.32:.34)));
                float relief=coupled*(facetLight-.25);
                float level=lightness*(1+relief*.46);
                if(diagonal) level*=1+.30*(cell-.52)*saturate(_SparkleStrength)*_V4Coupling;
                float3 film=colorCSS(level.xxx,tint);
                if(gold)
                {
                    // Warm metal is confined to actual light reflected from the film.
                    float3 champagne=level*float3(1.46,1.12,.56);
                    film=lerp(film,champagne,saturate(.32+.43*field-.42*micro*_V4Coupling-.46*shoulder));
                }
                float3 accent=lerp(metal,raw.rgb,saturate(raw.a*(diagonal?.85:.18)));
                float3 reflection=lerp(accent,diffracted,(gold ? .26+.32*shoulder : .42)*facetLight);
                if (_V4Saturation != 1) film=satCSS(film,_V4Saturation);
                float3 macro=saturate(film*_RainbowStrength);
                source=1-(1-macro)*(1-micro*reflection*.78);

                // C hover dims the artwork behind the optical layer. Keep ink and type clear.
                float3 stock=satCSS(orig*.825,1.1);
                float3 image=saturate((orig*.7-.5)*1.15+.5);
                float3 under=lerp(orig,lerp(stock,image,art),saturate(_RainbowStrength)*.76);
                float3 result=v4Dodge(under,source);
                float2 lightPos=p-pointer;
                float radius=length(lightPos-size*.5)/length(size*.5);
                float diffuse=.225*saturate((.5-radius)*4);
                result=1-(1-result)*(1-metal*diffuse*_V4Diffuse);
                float specular=saturate((.75-radius)*4)*pow(saturate(field),3);
                specular=specular*(1-.38*coupled)+micro*facetLight*.76*_V4Coupling;
                result=lerp(result,metal,saturate(specular*_SpecStrength*.25));
                // Use the underlying per-channel detail only at the shoulder of
                // the dodge curve. Protect the linework under very bright bands.
                float3 knee=smoothstep(.76,1.0,result);
                float3 inkDetail=(1.0-under)*knee;
                result=satCSS(result,1.085);
                result-=inkDetail * (gold ? .105 : .145);
                result=lerp(under,saturate(result),saturate(_RainbowStrength+micro+diffuse*_V4Diffuse+specular*_SpecStrength));
                weight=saturate(active*_FoilStrength*region);
                rgb=lerp(orig,result,weight);
                contribution=max(0,rgb-orig);
            }
