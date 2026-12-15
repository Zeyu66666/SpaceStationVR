"""Procedural nine-patch and engraved symbol atlas for the station LCDs.
No external artwork. Pixels measured from upper left. Run with Python, Pillow and NumPy.
"""
from pathlib import Path
import numpy as np, math
from PIL import Image, ImageDraw
out=Path(__file__).resolve().parents[2]/'Assets/_Project/Dawn/Resources/Orbit'
atlas=Image.new('RGBA',(2048,1024))
rng=np.random.default_rng(13971)
def rgb(c):
    return np.array([int(c[i:i+2],16) for i in (0,2,4)],dtype=float)
def panel(x0,y0,w,h,k):
    y,x=np.mgrid[:h,:w]
    radius=[22,24,25,17,23,20,29,34,28,26,14,15][k]
    mid=(h-1)*.5
    rx,ry=abs(x-(w-1)*.5)-(w-1)*.5+radius,abs(y-mid)-mid+radius
    d=radius-np.hypot(np.maximum(0,rx),np.maximum(0,ry))-np.minimum(np.maximum(rx,ry),0)
    if k in (2,3,6,7,8,11):
        # Milled chamfer on the opposite two corners.
        d=np.minimum(d,(np.minimum(w-1-x+y,x+h-1-y)-radius*1.23)*.707)
    d-=3.5
    u,v=x/w,y/h
    def ramp(a,b):return np.clip((d-a)/(b-a),0,1)[...,None]
    f=np.clip(.55-np.gradient(d)[0]*.46+np.gradient(d)[1]*.19,0,1)[...,None]
    light=np.clip(1.15-v*1.35,0,1)[...,None]
    speck=rng.normal(0,1.22,(h,w,1))
    def mix(a,b,t):return a*(1-t)+b*t
    def tint(a,b,t):return mix(rgb(a),rgb(b),t)
    if k<6:
        fronts=[('394F60','1B2C3A'),('FFDC94','EBA441'),('558594','234656'),('BCBDC1','7E848D'),('19303B','14232D'),('FEFFFF','C0C8CE')]
        base=tint(*fronts[k],1-light)
        base=base+np.exp(-((v-.18)*5.1)**2)[...,None]*(3 if k==4 else 7)+speck
        rim=tint('9FADB4','0A1019',f)
        key=mix(rim,rgb('080E15'),ramp(1,2.5))
        key=mix(key,tint('E4EDF3' if k!=1 else 'FFF7C8','53626A' if k!=1 else 'B97832',f),ramp(5,6))
        key=mix(key,base*.59,ramp(7.2,8.2))
        key=mix(key,base,ramp(8,13))
        if k==4:
            key=mix(tint('415568','283A4B',f),base,ramp(1.5,3.2))
        if k==5:
            key=mix(tint('8B939E','3C444C',f),base,ramp(3,8))
    else:
        # One shared sensor face, a brushed bezel, tinted cover glass and recessed key well.
        base=tint('1C3547' if k in (8,9) else '172938','08131C',1-light)+speck*.62
        if k in (6,7):
            metal=tint('93A4B2','243544',f)+speck*2
            key=mix(metal,rgb('070C12'),ramp(2,4))
            key=mix(key,tint('415461','182734',1-light)+speck,ramp(6,9))
            key=mix(key,metal*.81,ramp(15,17))
            key=mix(key,rgb('02070B'),ramp(18,20))
            key=mix(key,base,ramp(23,33))
        elif k in (8,9):
            key=mix(tint('89ABB8','334954',f),rgb('0D1B25'),ramp(1,2.5))
            key=mix(key,base,ramp(3,6))
        elif k==10:
            key=base
        else:
            key=mix(tint('80939D','222E36',f),rgb('03070D'),ramp(2,4))
            key=mix(key,tint('B6C1C6','637480',v[...,None])+speck,ramp(6,9))
    a=ramp(-.8,.75)
    if k in (8,9):a*=.938
    pixels=np.concatenate([key,a*255],axis=2)
    atlas.paste(Image.fromarray(np.clip(pixels+.5,0,255).astype('uint8')),(x0,y0))
for i in range(6):panel(i*320,0,312,144,i)
for i in range(6):panel(i*336,160,328,304,i+6)

def icon(i,name):
    S=4
    a=Image.new('RGBA',(128*S,128*S))
    p=ImageDraw.Draw(a)
    white='#ffffff'
    def line(*q,w=7):
        coords=[(v[0]*S,v[1]*S) for v in q]
        p.line(coords,white,width=int(w*S),joint='curve')
        for x,y in coords:
            r=w*S/2;p.ellipse((x-r,y-r,x+r,y+r),fill=white)
    def ellipse(x,y,w,h,t=6,fill=False):
        p.ellipse(((x-w)*S,(y-h)*S,(x+w)*S,(y+h)*S),outline=white,width=int(t*S),fill=white if fill else None)
    def arc(x,y,w,h,b,e,t=7):
        p.arc(((x-w)*S,(y-h)*S,(x+w)*S,(y+h)*S),b,e,fill=white,width=int(S*t))
    def rect(x,y,w,h,r,t=6):
        p.rounded_rectangle((x*S,y*S,(x+w)*S,(y+h)*S),r*S,outline=white,width=t*S)
    if name=='orbit':
        ellipse(64,64,36,36)
        for aa,bb in [(7,165),(192,349)]:
            line(*[(64+54*math.cos(t)*.88+19*math.sin(t)*.5,64-54*math.cos(t)*.5+19*math.sin(t)*.88) for t in np.arange(aa*math.pi/180,bb*math.pi/180,.07)],w=5)
        ellipse(111,37,8,8,fill=True)
    elif name=='guide':
        line((64,37),(64,104))
        for s in [-1,1]:
            line((64,37),(64+s*22,25),(64+s*48,23),(64+s*48,91),(64+s*22,93),(64,104))
    elif name=='target':
        ellipse(64,64,34,34)
        for j in range(4):
            p1,p2=math.cos(j*1.571),math.sin(j*1.571)
            line((64+p1*49,64+p2*49),(64+p1*27,64+p2*27))
        ellipse(64,64,7,7,fill=True)
    elif name=='lab':
        line((43,15),(85,15))
        line((50,15),(50,54),(22,98),(24,107),(104,107),(106,98),(78,54),(78,15))
        line((43,70),(86,70))
        ellipse(57,88,5,5,fill=True);ellipse(73,79,4,4,fill=True)
    elif name=='replay':
        arc(64,64,46,46,-145,147,9);line((18,23),(24,49),(50,44),w=8)
    elif name=='menu':
        for x in (20,71):
            for y in (20,71):rect(x,y,37,37,8)
    elif name=='check':line((17,64),(50,95),(110,29),w=12)
    elif name=='next':line((39,23),(81,64),(39,105),w=10)
    elif name=='close':line((28,28),(100,100),w=9);line((28,100),(100,28),w=9)
    elif name=='power':arc(64,65,44,44,-60,240,9);line((64,13),(64,66),w=9)
    elif name=='sun':
        ellipse(64,64,28,28,7)
        for j in range(8):
            x,y=math.cos(j*math.pi/4),math.sin(j*math.pi/4)
            line((64+x*42,64+y*42),(64+x*54,64+y*54))
    elif name=='home':
        line((12,59),(64,17),(116,59))
        line((26,48),(26,105),(102,105),(102,48));rect(53,68,22,37,4)
    elif name=='jet':
        line((44,73),(44,48),(55,25),(64,15),(73,25),(84,48),(84,73),(44,73))
        line((43,47),(26,67),(26,86),(44,73));line((85,47),(102,67),(102,86),(84,73))
        ellipse(64,48,8,8,4);line((54,88),(54,100));line((64,88),(64,113));line((74,88),(74,100))
    elif name=='cable':
        ellipse(62,60,42,42);ellipse(62,60,28,28);ellipse(62,60,9,9)
        line((62,99),(112,99))
    elif name=='radio':
        for j,h in enumerate((10,24,40,28,15,35,19,9)):line((15+j*14,64-h),(15+j*14,64+h),w=7)
    elif name=='camera':rect(13,35,102,71,13,7);ellipse(64,70,24,24);line((39,35),(48,21),(80,21),(89,35))
    elif name in ('shut','spread'):
        for j in (-1,0,1):
            x=64+j*29
            if name=='shut':rect(x-11,26,22,76,6,6)
            else:line((x-11,96),(x+11,32),w=10)
    elif name in ('left','right'):
        s=1 if name=='right' else -1
        arc(64,72,42,42,198 if s==1 else 12,349 if s==1 else 162,9)
        line((64+20*s,58 if s==1 else 86),(64+40*s,72),(64+50*s,45 if s==1 else 99),w=7)
    elif name=='route':
        line((17,106),(58,68),(84,83),(112,35))
        ellipse(17,106,9,9,fill=True);line((76,38),(112,35),(111,68))
    elif name=='gear':
        ellipse(64,64,44,44,7);ellipse(64,64,29,29,6)
        line((64,15),(64,31));line((64,97),(64,113));line((15,64),(31,64));line((97,64),(113,64))
    elif name=='wave':
        line((14,64),(36,64),(51,29),(69,96),(84,57),(93,64),(114,64))
    elif name=='lock':rect(27,51,74,58,9,7);arc(64,51,25,34,180,360,7);line((64,73),(64,86),w=9)
    elif name=='suit':
        rect(40,43,48,55,9,7);line((40,46),(22,53),(14,97));line((88,46),(106,53),(114,97))
        line((47,41),(40,21),(88,21),(81,41));line((54,69),(74,69));line((44,95),(37,112));line((84,95),(91,112))
    elif name=='helm':
        arc(64,58,45,46,125,415,7);rect(25,40,78,42,16,6);line((37,99),(91,99));line((46,111),(82,111))
    elif name=='exit':
        rect(19,17,90,94,20,7);line((64,90),(64,36));line((39,61),(64,36),(89,61))
    elif name=='flower':
        line((36,106),(85,52));line((41,99),(26,80),(27,56),(44,39),(102,20),(99,71),(78,94),(41,99))
    elif name=='air':
        for j in range(3):
            y=46+22*j; x=90-j%2*24
            line((17,y),(x,y));arc(x,y-10,13,13,-108,90,6)
    elif name=='charge':
        line((65,15),(28,72),(59,72),(56,112),(103,50),(71,50),(77,15),(65,15))
    elif name=='temp':
        line((52,78),(52,24),(64,15),(76,24),(76,78));arc(64,89,20,20,-43,225,7)
        line((64,52),(64,90));line((90,35),(102,35));line((90,52),(102,52))
    elif name=='flag':line((29,112),(29,21),(99,21),(82,46),(99,71),(29,71))
    elif name in ('vent','fill'):
        arc(64,65,50,50,105,435,7)
        s=1 if name=='vent' else -1
        line((64,63-s*28),(64,63+s*30),w=10)
        line((40,63+s*6),(64,63+s*30),(88,63+s*6),w=9)
    elif name=='droplet':
        line((64,13),(30,67),(30,85),(46,105),(64,111),(82,105),(98,85),(98,67),(64,13))
        arc(65,76,22,20,90,180)
    elif name=='read':
        rect(23,15,82,98,10)
        for y in (43,64,85):line((42,y),(85 if y<85 else 66,y))
    elif name=='tip':
        arc(64,50,36,37,123,417,8)
        line((46,83),(53,93),(76,93),(83,83));line((54,108),(74,108))
        line((64,91),(64,65),(75,54));line((64,65),(53,54))
    elif name=='fetch':
        line((21,69),(21,99),(107,99),(107,69))
        line((64,17),(64,78),(44,56));line((64,78),(84,56))
    elif name=='pump':
        rect(16,50,95,47,12)
        line((47,26),(81,26));line((64,26),(64,47));ellipse(64,73,13,13)
    elif name=='terminate':rect(27,27,74,74,8,12)
    elif name in ('down','up'):
        s=1 if name=='down' else -1
        line((26,64-18*s),(64,64+18*s),(102,64-18*s),w=10)
    elif name in ('more','less'):
        line((28,64),(100,64),w=11)
        if name=='more':line((64,28),(64,100),w=11)
    elif name=='flow':
        for j in (-1,0,1):
            ellipse(21,64+j*27,6,6,fill=True);line((43,64+j*27),(106,64+j*27))
    elif name=='pause':
        for x in (44,84):line((x,26),(x,102),w=14)
    elif name=='film':
        rect(18,25,92,79,5)
        line((19,44),(109,44));line((19,85),(109,85))
        for x in [43,64,85]:
            line((x,26),(x,44));line((x,85),(x,103))
    elif name=='compass':
        ellipse(64,64,51,51)
        line((84,29),(73,71),(44,99),(55,57),(84,29))
    atlas.paste(a.resize((128,128),Image.Resampling.LANCZOS),((i%16)*128,512+(i//16)*128))
for n,k in enumerate('orbit guide target lab replay menu check next close power sun home jet cable radio camera shut spread left right route gear wave lock suit helm exit flower air charge temp flag vent fill droplet read tip fetch pump terminate down up more less flow pause film compass'.split()):icon(n,k)
atlas.save(out/'Instruments.png')