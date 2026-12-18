"""Rebuild the original orbital atlas and native 16 px/cell sprites. No source images."""
from PIL import Image,ImageDraw,ImageFont
from pathlib import Path
import os
import numpy as np, math,random,csv,re
os.chdir(Path(__file__).resolve().parent.parent)
out=Path("Textures/Print")
out.mkdir(exist_ok=True)
gold="#ffda87"
white="#fff9e2"
ink="#081525"
def label(x,y,v,size,col=white,font="arialbd.ttf"):
 d.text((x,y),v,font=ImageFont.truetype("C:/Windows/Fonts/"+font,size),anchor="mm",fill=col)
def star(x,y,r,c):
 d.polygon([(x,y-r),(x+r*.17,y-r*.16),(x+r*.78,y),(x+r*.17,y+r*.16),(x,y+r),(x-r*.17,y+r*.16),(x-r*.78,y),(x-r*.17,y-r*.16)],fill=c)
def cosmos(w,h,n,accent):
 global d,im
 random.seed(n)
 y,x=np.indices((h,w),dtype=np.float32)
 X=(x-w/2)/w
 Y=(y-h*.46)/w
 r=np.hypot(X,Y)
 a=np.arctan2(Y,X)
 tint=np.array(accent)
 field=np.zeros_like(r)
 for j in range(1,12):
  k=2**(j*.63)
  field+=np.sin(k*(X*random.uniform(-6,6)+Y*random.uniform(-6,6))+random.random()*7)/j
 cloud=np.exp(-abs(Y+X*.65+.08*field)*6)*(.72+.32*field)
 rim=np.exp(-abs(r-.33)*21)
 rgb=np.array([6,13,32])+tint*(.15*cloud+.24*rim+.045*(field+2))[...,None]+np.array([35,42,88])*np.exp(-r*3)[...,None]
 band=np.sin((Y+.11*X+.01*field)*140)*.04
 light=np.clip(.46-X-Y+band,0,1)
 rgb=np.where((r<.33)[...,None],np.array([6,13,29])+tint*((.12+np.exp((np.minimum(r,.33)-.33)*10)*.8)*light)[...,None],rgb)
 im=Image.fromarray(np.uint8(np.clip(rgb,0,255)))
 d=ImageDraw.Draw(im)
 for _ in range(850):
  xx=random.randrange(w);yy=random.randrange(h)
  if not .28*h<yy<.72*h:continue
  if math.hypot(xx-w/2,yy-h*.46)<w*.334:continue
  if random.random()<.055:star(xx,yy,random.randrange(2,10),white)
  else:d.point((xx,yy),white)
def orbit(x,y,r,g,angle,c,l=2):
 t=np.linspace(0,math.tau,450)
 u=r*np.cos(t);v=g*np.sin(t)
 d.line(list(zip(x+u*math.cos(angle)-v*math.sin(angle),y+u*math.sin(angle)+v*math.cos(angle))),fill=c,width=l)
def emblem(x,y,r):
 for j in range(3):orbit(x,y,r,r*(.35+j*.12),-.49+j*1.08,gold,4)
 orbit(x,y,r*.72,r*.72,0,white,3)
 star(x,y,r*.83,gold);star(x,y,r*.53,white)
def native(name,w,h):
 im.save(out/(name+".png"))
 im.resize((w*16,h*16),Image.Resampling.LANCZOS).save("Textures/Items/"+name+".png")
# Navy leather with inset brass foil, stitched perimeter, spine, zipper and clasp.
y,x=np.indices((768,1024))
noise=np.random.default_rng(4).normal(0,5,x.shape)
v=1.3-.5*y/768+.17*np.sin(x/105)-.69*np.exp(-((x-124)/12)**2)
im=Image.fromarray(np.uint8(np.clip(np.array([15,47,69])*v[...,None]+noise[...,None],0,255))).convert("RGBA")
d=ImageDraw.Draw(im)
for b,c,w in [(0,ink,22),(14,"#aaa593",10),(24,ink,10),(45,"#7a948a",2),(64,gold,3),(71,"#b3925c",1)]:
 d.rounded_rectangle((b,b,1023-b,767-b),max(8,56-b//2),outline=c,width=w)
for i in range(53,967,10):
 for j in [12,744]:d.rectangle((i,j,i+4,j+11),white)
for i in range(55,713,10):
 for j in [12,1001]:d.rectangle((j,i,j+11,i+4),white)
for j in range(86,680,20):d.line((108,j,108,j+11),gold,2)
for j in range(90,670,80):star(158,j,11,gold);star(916,j,11,gold)
for r in [196,207,217]:orbit(538,333,r,r,0,gold,2)
for j in range(120):
 t=j*math.pi/60
 d.line([(538+r*math.cos(t),333+r*math.sin(t)) for r in (208,224 if j%5==0 else 214)],gold,3)
emblem(538,333,273)
label(538,604,"D E E P   S P A C E",49,gold)
label(538,654,"F I E L D   A R C H I V E     /     0 1",19)
d.rounded_rectangle((966,121,1022,257),16,"#c08844",white,5)
d.rounded_rectangle((981,175,1007,240),9,ink,gold,3)
native("album",4,3)
cosmos(512,1024,123,[20,211,250])
emblem(256,472,193)
label(256,166,"DEEP",94)
label(256,243,"S P A C E",61,gold)
label(256,731,"星际回响",82,white,"msyhbd.ttc")
label(256,811,"O R B I T A L    /    0 1",28,gold)
label(256,893,"5   TRADING  CARDS",32)
y,x=np.indices((1024,512))
q=np.minimum(y,1023-y)
wave=.85+.16*np.sin(x*.085+np.sin(y*.015))+.09*np.sin(.21*x+.013*y)+.46*np.exp(-((x+.28*y-440)/23)**2)
rgb=np.asarray(im)*wave[...,None]
rgb=np.where((q<83)[...,None],np.array([120,177,202])*(wave+.19*np.sin(q*1.7)+.23*np.cos(x*.7))[...,None],rgb)
im=Image.fromarray(np.uint8(np.clip(rgb,0,255))).convert("RGBA")
im.putalpha(Image.fromarray(np.uint8((q>abs(x%20-10))*255)))
native("booster",1,2)
charts=re.findall('"([0-9a-f ]+)"',Path("StarArt.cs").read_text().split("private readonly")[0])
palette=["68ffbb","ff7346","52bbff","ffe870","d29aff","ff9e6b","948aff","97c9ec","65ebdc","fff7ce"]
for n,row in enumerate(csv.DictReader(open("Data/cards.csv",encoding="utf-8-sig")),1):
 grade=row["rarity"]
 col=palette["草火水雷超斗恶钢龙无".index(row["type"])]
 if grade=="UR":col="ffbb36"
 cosmos(448,640,n,list(bytes.fromhex(col)))
 rim=gold if grade=="UR" else "#"+col
 for b in [6,14,23]:
  d.rounded_rectangle((b,b,447-b,639-b),22,outline=rim,width=4 if b==6 else 1)
 for i in range(1+(n%3)):orbit(224,294,203-i*9,45+9*i,.31*n+.4*i,rim,1)
 for stroke in charts[n-1].split():
  pts=[(99+int(a,16)*17,166+int(b,16)*17) for a,b in zip(stroke[::2],stroke[1::2])]
  d.line(pts,white,3)
  for a,b in pts:star(a,b,16,white)
 label(83,67,grade,32,rim)
 label(326,67,f"NO.  {n:03}",23)
 label(224,505,row["name"],51,white,"msyhbd.ttc")
 label(224,574,row["type"]+"系     /     DEEP  SPACE",24,rim,"msyhbd.ttc")
 im.save(out/(row["id"]+".png"))
