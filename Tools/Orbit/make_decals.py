"""Draw original rack lettering, analogue scales and mechanical finish maps."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import numpy as np
import random, math, json
here=Path(__file__).resolve().parent
out=here.parents[1]/'Assets/_Project/Dawn/Resources/Orbit'
out.mkdir(exist_ok=True,parents=True)
SIZE=2048
im=Image.new('RGB',(SIZE,SIZE),'#252E36')
draw=ImageDraw.Draw(im)
atlas={}
rng=random.Random(402)
ink='#192630'
paper='#F1EEE6'
ash='#B7C6C8'
red='#C53528'
saffron='#FFAB3F'
aqua='#62D6E6'
leaf='#A4DA94'
def font(name,size):
    return ImageFont.truetype('C:/Windows/Fonts/'+name,int(size))
def txt(x,y,t,size,fill=ink,f='bahnschrift.ttf',anchor='lm'):
    draw.text((x,y),t,fill,font(f,size),anchor=anchor)
def tile(name,x,y,w,h,bg):
    draw.rectangle((x,y,x+w-1,y+h-1),fill=bg)
    atlas[name]=[(x+4)/SIZE,(y+4)/SIZE,(x+w-4)/SIZE,(y+h-4)/SIZE]
def code(x,y,w,h,c):
    i=x
    while i<x+w-5:
        j=rng.choice([1,1,2,3,5])
        draw.rectangle((i,y,i+j,y+h),fill=c)
        i+=j+rng.choice([3,3,4,5,7])
def module(idx,key,ident,zh,en,accent):
    x=idx%4*512;y=idx//4*128
    tile(key,x,y,512,128,ink)
    draw.rectangle((x+5,y+7,x+158,y+120),fill=accent)
    txt(x+81,y+64,ident,62,ink,'ARIALNB.TTF','mm')
    txt(x+178,y+42,zh,39,paper,'msyhbd.ttc')
    txt(x+181,y+87,en,26,ash)
    for j in range(3): draw.rectangle((x+450+j*13,y+22,x+455+j*13,y+53),fill=accent)
for i,(key,ident,zh,en,accent) in enumerate([
    ('power','P-01','能源配电','POWER   /   28 V DC',saffron),
    ('air','L-02','空气循环','AIR   /   CIRCULATION',aqua),
    ('bio','B-03','植物培养','ROOT   /   HABITAT',leaf),
    ('flight','F-04','飞控终端','FLIGHT   /   SYSTEMS',ash),
    ('hatch','A-05','出舱准备','CREW   /   AIRLOCK',saffron),
    ('window','C-06','地球观测','CUPOLA   /   NADIR',aqua),
    ('hab','H-07','休息舱','CREW   /   QUARTERS',ash),
    ('store','S-08','备品存放','STOWAGE   /   SPARES',ash)
]): module(i,key,ident,zh,en,accent)
for i,(key,ident,subtitle,accent) in enumerate([
    ('main','主 母 线','MAIN   BUS   /   DC  28 V',saffron), ('close','合  闸','BUS   ENABLE',saffron),
    ('flow','风量检测','FLOW   /   TEST',aqua), ('lock','锁环  /  启动','LOCK   /   START',aqua),
    ('pump','自检  /  补光','PROBE   /   LIGHT',leaf), ('probe','探头','SENSOR   /   03',leaf),
    ('cell','电池组','BATTERY   /   28 V',saffron), ('filter','滤芯','CABIN   AIR   /   02',aqua),
    ('rack1','备用电源','PACK   02   /   STOWED',saffron), ('rack2','总线分配','DC   DISTRIBUTION',saffron),
    ('rack3','回风组件','RETURN   /   PLENUM',aqua), ('rack4','滤芯备件','FILTER   /   BACKUP',aqua),
    ('tray','培养盒','GROW   /   CARTRIDGE',leaf),('inlet','进 水','FEED   /   IN',aqua),
    ('outlet','回 吸','RETURN   /   OUT',saffron), ('dome','观测窗','NADIR   /   OBSERVE',aqua)
]):
    x=i%4*512;y=256+i//4*128
    tile(key,x,y,512,128,ink)
    draw.rectangle((x+15,y+14,x+26,y+112),fill=accent)
    txt(x+49,y+41,ident,42,paper,'msyhbd.ttc')
    txt(x+50,y+93,subtitle,26,ash)
    code(x+380,y+24,104,41,paper)
    txt(x+380,y+91,'SSV-'+str(146+i),22,ash,'consolab.ttf')
for i,(key,t,bg,fg) in enumerate([
    ('caution','CAUTION   /   DC BUS',saffron,ink),('oc','ISOLATE   /   OPEN',paper,ink),
    ('eclss','AIR FLOW    >    >    >',paper,ink),('vent','RETURN   AIR',ink,paper),
    ('charge','28 V    +    /    -',ink,paper), ('test','TEST    /    RESET',ink,paper),
    ('slot','ALIGN   /   PUSH',saffron,ink), ('exhaust','VENT   /   KEEP CLEAR',paper,ink),
    ('off','OFF',ink,paper), ('on','ON',ink,paper),('press','启动',red,paper), ('push','确认',red,paper),
    ('iris','EARTH VIEW',paper,ink),('service','SERVICE LOOP',ink,paper),
    ('clean','CLEAN   /   ZONE',ink,paper),('crew','CREW   /   07',ink,paper),
    ('a','A    LINE',ink,paper),('b','B    LINE',ink,paper),('solar','SOLAR   /   ARRAY',saffron,ink),
    ('arm','ARM   /   ALIGN',paper,ink),('thermal','THERMAL   /   MLI',paper,ink), ('move','PULL',ink,paper),
    ('warn','PRESSURE   SEAL',saffron,ink), ('serial','ORBITAL    7',paper,ink)
]):
    x=i%4*512;y=768+i//4*88
    tile(key,x,y,512,88,bg)
    txt(x+256,y+42,t,min(70,855//len(t)),fg,'msyhbd.ttc' if i in (10,11) else 'ARIALNB.TTF','mm')

for i,(key,unit,step,title) in enumerate([
    ('volts','V',6,'BUS   VOLTAGE'),('amps','A',1,'LOAD   CURRENT'),
    ('litre','L / min',1,'AIR   FLOW'),('water','%',20,'ROOT   ZONE')]):
    x=i*512;y=1312
    tile(key,x,y,512,512,'#E5E4DA')
    cx=x+256;cy=y+256
    for j in range(51):
        ang=math.radians(145+5.2*j)
        dx,dy=math.cos(ang),math.sin(ang)
        rr=169 if j%10==0 else 182 if j%5==0 else 193
        c=red if (j>=48 or (j<=8 and i!=1)) else ink
        draw.line((cx+rr*dx,cy+rr*dy,cx+208*dx,cy+208*dy),fill=c,width=7 if j%10==0 else 4)
        if j%10==0: txt(cx+142*dx,cy+142*dy,str(j//10*step),34,c,'ARIALNB.TTF','mm')
    draw.arc((cx-220,cy-220,cx+220,cy+220),145,405,fill=ink,width=3)
    draw.arc((cx-222,cy-222,cx+222,cy+222),393,405,fill=red,width=10)
    txt(cx,cy-59,unit,52,ink,'ARIALNB.TTF','mm')
    txt(cx,cy+79,title,24,ink,'bahnschrift.ttf','mm')
    txt(cx,cy+124,'CLASS  1.5',19,ink,'consola.ttf','mm')
    draw.ellipse((cx-18,cy+155,cx+18,cy+191),fill=ink)
    draw.line((cx-12,cy+173,cx+12,cy+173),fill=ash,width=5)
for i in range(4):
    x=i*512;y=1824
    tile('id'+str(i),x,y,512,224,paper)
    draw.rectangle((x+6,y+7,x+504,y+215),outline=ink,width=5)
    txt(x+29,y+42,['PS-01    /    DC','LS-02    /    HEPA','SSV   /   B-03','FCS   /   004'][i],46,ink,'ARIALNB.TTF')
    code(x+24,y+78,457,66,ink)
    txt(x+26,y+177,'SN  78'+str(128+i)+'   25-11   QC  04',29,ink,'consolab.ttf')
im.save(out/'Plates.png')
(here/'Plates.json').write_text(json.dumps(atlas,indent=1),encoding='utf-8')

# Tileable surface synthesis. Packed linear RGB = variation, brushed ridges, fine grain.
gen=np.random.default_rng(181)
N=1024
def field(sx,sy):
    x=np.arange(N,dtype=np.float32)/N*sx
    y=np.arange(N,dtype=np.float32)[:,None]/N*sy
    a=x.astype(int);b=y.astype(int)
    u=x-a;v=y-b
    u*=u*(3-2*u);v*=v*(3-2*v)
    noise=gen.normal(0.,1.,(sy,sx))
    return ((noise[b,a]*(1-u)+noise[b,(a+1)%sx]*u)*(1-v)
          +(noise[(b+1)%sy,a]*(1-u)+noise[(b+1)%sy,(a+1)%sx]*u)*v)
coarse=sum(field(k,k)*w for k,w in [(5,.44),(12,.26),(36,.26),(132,.22),(510,.17),(1024,.22)])
machine=field(10,N)*.47+field(35,N)*.35+field(3,87)*.2
fine=field(N,N)*.58+field(389,389)*.24
noise=np.stack((coarse,machine,fine),axis=-1)
Image.fromarray(np.clip(128+noise*76,0,255).astype(np.uint8)).save(out/'Grain.png')

