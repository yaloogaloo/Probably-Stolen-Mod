"""Offline UI material and mono samples. No network, no third-party art or recording."""
from pathlib import Path
import os
import wave
os.chdir(Path(__file__).resolve().parent.parent)
import numpy as np
from PIL import Image, ImageDraw
rng=np.random.default_rng(543)
Path('Sounds').mkdir(exist_ok=True)
rate=44100
for key,length,peak,notes in [('zip',.084,.20,[]),('paper',.245,.24,[]),('chime',.51,.23,[740,1109]),('rise',.78,.25,[440,554,659,880]),('bloom',1.14,.27,[165,330,494,659,988,1318])]:
 t=np.arange(int(length*rate))/rate
 y=np.zeros_like(t)
 if not notes:
  noise=rng.normal(size=len(t))
  soft=np.convolve(noise,np.hanning(18),'same')/6
  grain=soft-np.roll(soft,4)
  if key=='zip':
   y=(soft*.32+grain)*(.18+(.5+.5*np.sin(2*np.pi*(127*t+418*t*t)))**4)
  else:
   y=grain*(np.exp(-((t-.044)/.023)**2)+.48*np.exp(-((t-.104)/.014)**2))+.105*np.sin(t*1040)*np.exp(-((t-.106)/.024)**2)
 else:
  for i,f in enumerate(notes):
   u=np.maximum(0,t-i*(.046 if key=='bloom' else .071))
   y+=(np.sin(u*f*2*np.pi)+.13*np.sin(u*f*4.014*np.pi))*(1-np.exp(-u*125))*np.exp(-u*5/length)/(1+.17*i)
 y*=np.clip(t/.006,0,1)*np.clip((length-t)/(.16*length),0,1)
 y*=peak/max(abs(y))
 with wave.open('Sounds/'+key+'.wav','wb') as o:
  o.setparams((1,2,rate,len(y),'NONE',''))
  o.writeframes((y*32767).astype('<i2').tobytes())
 print(key,round(20*np.log10(np.max(abs(y))),1),round(20*np.log10(np.mean(y*y)**.5),1))
# Leather, sleeve seams, folded corners and brushed-metal rings. Coordinates in UI units.
Y,X=np.indices((1260,1840),dtype=np.float32)/2
r=np.abs(X-460)
grain=rng.normal(size=X.shape)
grain=grain*.7+np.roll(grain,1,axis=0)*.4+np.roll(grain,1,axis=1)*.25
shade=1-.33*((X/460-1)**2+(Y/315-1)**2)/2
page=(r>12)&(r<409)&(Y>43)&(Y<593)
shade=shade*(1-.64*np.exp(-r/13))+.11*np.exp(-((r-20)/8)**2)+.06*np.cos(X/40)
rgb=(np.array([34,37,42])+page[...,None]*[5,9,14])*shade[...,None]+grain[...,None]*3.4
im=Image.fromarray(np.clip(rgb,0,255).astype('uint8'))
d=ImageDraw.Draw(im,'RGBA')
def box(x,y,w,h,fill,edge=None,rad=0):
 d.rounded_rectangle((2*x,2*y,2*(x+w),2*(y+h)),radius=rad*2,fill=fill,outline=edge,width=2)
for x in (6,465):
 box(x,5,449,620,None,(177,134,83,95),10)
 for y in range(14,618,6):
  xx=x+5 if x==6 else x+444
  box(xx,y,1,3,(219,176,118,141))
 for y in (8,622):
  for i in range(10,440,7):box(x+i,y,4,.55,(211,171,113,124))
for x in (51,471):
 box(x,43,398,550,None,(201,212,223,58),6)
for n in range(18):
 x=(486 if n>=9 else 62)+127*(n%3)
 y=56+178*((n%9)//3)
 box(x-3,y-4,124,173,(0,0,0,87),(148,168,179,92),4)
 box(x-2,y-3,122,171,(67,85,107,44),(8,12,18,160),3)
 box(x-1,y+1,120,166,(122,153,172,15),(197,220,233,29),2)
 box(x,y-2,118,1,(211,236,253,77))
 d.polygon([(x*2,y*2),(x*2+65,y*2),(x*2,y*2+48)],(220,243,255,18))
 d.line([(x*2,y*2+48),(x*2+65,y*2)],(231,244,255,64),2)
for y in (90,155,287,352,484,549):
 for x in (441,479):box(x-6,y-6,12,12,(4,6,10),(118,122,124),6)
 box(438,y-3,44,11,(0,0,0,160),5)
 for i,c in enumerate([60,130,202,247,183,130,86,61,96]):
  box(440,y-5+i,40,1,(c,c,min(c+8,255)))
 for x in (442,460,477):box(x,y-5,1,9,(13,21,32,124))
im.save('Textures/binder_spread.png')

# 84 Hz descending impact, soft onset and restrained harmonics. No limiter or hard clipping.
t=np.arange(round(.66*rate))/rate
phase=2*np.pi*(47*t+37*.11*(1-np.exp(-t/.11)))
envelope=(1-np.exp(-t/.018))*np.exp(-t*6.4)*np.clip((.66-t)/.1,0,1)
waveform=envelope*(np.sin(phase)+.32*np.sin(phase*2.01)+.14*np.sin(phase*3.03))
samples=np.rint(waveform/max(abs(waveform))*32767*10**(-11/20)).astype('<i2')
with wave.open('Sounds/gold_shake.wav','wb') as o:
 o.setparams((1,2,rate,len(samples),'NONE',''))
 o.writeframes(samples.tobytes())
