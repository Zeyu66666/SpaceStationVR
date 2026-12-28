"""Printed, bilingual flight placards and crew memorabilia. All graphics are vector constructions."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import json,random,math
home=Path(__file__).resolve().parent
out=home.parents[1]/'Assets/_Project/Dawn/Resources/Orbit'
N=2048
im=Image.new('RGB',(N,N),'#192734')
d=ImageDraw.Draw(im)
seed=random.Random(9031)
tiles={}
charcoal='#152537'
slate='#374A5B'
cream='#EAE6D9'
white='#FCFAF2'
grey='#BAC9CF'
blue='#6FDAEC'
orange='#F5AC4F'
red='#DF4C36'
green='#94D9B6'
navy='#224D77'
def cell(k,x,y,w,h,tone):
    d.rectangle((x,y,x+w-1,y+h-1),tone)
    tiles[k]=[(x+4)/N,(y+4)/N,(x+w-4)/N,(y+h-4)/N]
def txt(x,y,t,s=28,c=white,align='lm',zh=False):
    file=out/'OrbitalSansSC.ttf' if zh or not t.isascii() else 'C:/Windows/Fonts/bahnschrift.ttf'
    d.text((x,y),t,c,ImageFont.truetype(str(file),s),anchor=align)
def bar(x,y,w,h,col):
    p=x
    while p<x+w-6:
        a=seed.choice([1,2,3,4])
        d.rectangle((p,y,p+a,y+h),col)
        p+=a+seed.randint(2,6)
for i,(k,id,zh,en,c) in enumerate([
    ('galley','G-01','食品复水','MEAL   /   REHYDRATION',orange),('heater','G-02','食物加热','FOOD   /   WARMER',orange),
    ('water','W-01','饮用水','POTABLE   /   DISPENSER',blue),('wash','H-02','卫生单元','PERSONAL   /   HYGIENE',blue),
    ('sleep','H-07','乘员休息','CREW   /   QUARTERS',blue),('spare','H-08','乘员休息','CREW   /   QUARTERS',blue),
    ('stow','S-03','载荷储物','CARGO   /   TRANSFER',orange),('med','M-05','医疗储备','MEDICAL   /   SUPPLIES',green),
    ('fit','E-02','在轨锻炼','CREW   /   CONDITIONING',green),('air','A-05','气闸控制','AIRLOCK   /   PRESSURE',orange),
    ('beacon2','D-02','数据中继','ORBITAL   /   RELAY',blue),('beacon3','D-03','数据中继','ORBITAL   /   RELAY',blue),
    ('beacon4','D-04','数据中继','ORBITAL   /   RELAY',blue),('wrist','EV-7','舱外活动','EVA   /   UNIT  07',orange),
    ('robot','R-04','在轨机械臂','MANIPULATOR   /   RMS',orange),('beacon','D-01','数据中继','ORBITAL   /   RELAY',blue)
]):
    x=i%4*512; y=i//4*128
    cell(k,x,y,512,128,charcoal)
    d.rectangle((x+11,y+11,x+147,y+116),fill=c)
    txt(x+79,y+62,id,52,charcoal,'mm')
    txt(x+170,y+40,zh,40)
    txt(x+171,y+90,en,23,grey)
    for m in range(3):
        d.line((x+441+m*15,y+53,x+452+m*15,y+21),fill=c,width=6)
for i,(k,msg) in enumerate([
    ('cold','常温  /  AMBIENT'),('warm','热水  /  HOT'),('valve','LOCK    /    FILL'),('isolate','HEATING   /   28 V'),
    ('latch','OPEN   /   PULL'),('lock','CLOSE   /   LOCK'),('seal','PRESSURE   SEAL'),('leak','CHECK   SEAL'),
    ('night','QUIET   /   22:00'),('vent','AIR   RETURN'),('keep','KEEP   CLEAR'),('stowable','STOW   AFTER   USE'),
    ('serial','ORBITAL   07'),('hatch','HATCH   /   01'),('right','向气闸   /   AIRLOCK'),('left','向穹顶   /   CUPOLA')
]):
    x=i%4*512; y=512+i//4*80
    bg,fg=(orange,charcoal) if i in [1,3,6,10] else (cream,charcoal) if i%2==0 else (charcoal,cream)
    cell(k,x,y,512,80,bg)
    txt(x+256,y+40,msg,min(46,int(790/len(msg))),fg,'mm')
for i in range(12):
    x=i%4*512; y=832+i//4*152
    cell('kit'+str(i),x,y,512,152,cream)
    d.rectangle((x+10,y+9,x+501,y+141),outline=charcoal,width=3)
    txt(x+24,y+36,['COMMUNICATION','OPTICAL','THERMAL','CABIN KIT','TEXTILES','LAB GEAR','MEDICAL','HYGIENE','SUPPLIES','CREW','CLOTHING','TOOL SET'][i],29,charcoal)
    d.rectangle((x+375,y+15,x+495,y+135), fill=[navy,slate,'#985232'][i%3])
    txt(x+435,y+76,('%02d'%(i+1)),78,white,'mm')
    bar(x+26,y+61,336,36,charcoal)
    txt(x+27,y+118,'CTB   S3 - '+str(1128+i)+'    /    07',22,charcoal)
for i,(k,head,unit,val,note) in enumerate([
    ('dose','饮用水分配','mL','150','定量出水'),('temp','加热器','°C','65','保温设定'),
    ('bpm','训练监测','BPM','84','心率参考'),('clock','在轨作息','UTC','06:30','晨班起床')]):
    x=i*512;y=1288; c=[blue,orange,green,blue][i]
    cell(k,x,y,512,220,charcoal)
    txt(x+24,y+40,head,34,grey)
    txt(x+482,y+40,note,27,c,'rm')
    d.line((x+24,y+70,x+488,y+70),fill=slate,width=3)
    txt(x+24,y+141,val,103,c)
    txt(x+480,y+126,unit,42,white,'rm')
    for j in range(15):
        d.rectangle((x+302+12*j,y+166,x+309+12*j,y+184),fill=c if j<9 else slate)
for i,(key,caption,rows,color) in enumerate([
    ('how','复水食品',['密封袋接入饮水口','注水后揉匀，避免水滴飘散'],blue),
    ('rest','在轨睡眠',['睡袋固定在舱壁上','防止入睡后漂向设备'],blue),
    ('dry','节约用水',['免冲洗清洁，收集冷凝水','净化后可重新利用'],green),
    ('exercise','为什么要锻炼',['微重力下肌肉负担变小','阻力锻炼有助于维持肌力'],orange)
]):
    x=i*512;y=1508
    cell(key,x,y,512,228,charcoal)
    d.rectangle((x+16,y+16,x+25,y+211),fill=color)
    txt(x+51,y+51,caption,43,color)
    txt(x+52,y+119,rows[0],32,white)
    txt(x+52,y+176,rows[1],32,white)
cell('postcard',0,1736,512,312,cream)
d.rectangle((17,1753,495,2029),fill=navy)
for j in range(47):
    x=seed.randint(24,483);y=seed.randint(1760,1980)
    d.ellipse((x,y,x+2,y+2),fill=cream)
d.ellipse((261,1784,393,1916),fill=orange)
for i,col in enumerate(['#548AA2','#255977','#103559']):
    pts=[(17,2029)]
    for j in range(31):
        x=17+j*478/30; y=1911+i*32+16*math.sin(j*.61+i*2)+8*seed.random()
        pts.append((x,y))
    d.polygon(pts+[(495,2029)],fill=col)
txt(38,1790,'EARTH   /   01',20,cream)
txt(39,1994,'山海之间',30,cream)
for i,(key,c) in enumerate([('mission',blue),('travel',orange)]):
    x=512+i*320;y=1736
    cell(key,x,y,320,312,charcoal)
    for rad,col in [(148,c),(137,charcoal),(124,cream),(121,navy)]:
        d.ellipse((x+160-rad,y+156-rad,x+160+rad,y+156+rad),fill=col)
    d.ellipse((x+125,y+92,x+202,y+169),fill=orange)
    d.pieslice((x+56,y+123,x+264,y+269),0,180,fill=charcoal)
    d.arc((x+40,y+154,x+280,y+256),180,360,fill=white,width=7)
    d.line((x+70,y+193,x+250,y+114),fill=c,width=4)
    d.polygon([(x+251,y+111),(x+222,y+137),(x+227,y+122),(x+211,y+117)],fill=white)
    txt(x+160,y+222,'ORBIT   07',27,white,'mm')
cell('shadow',1152,1736,896,312,slate)
for i in range(13):
    for j in range(38):
        xx=1150+j*24+12*(i%2); yy=1736+i*25
        if 1162<=xx<=2037 and yy<=2036:
            d.ellipse((xx-8,yy-7,xx+9,yy+10),fill='#697884')
            d.ellipse((xx-8,yy-8,xx+9,yy+8),fill='#101820')
im.save(out/'CrewPlates.png')
(home/'CrewPlates.json').write_text(json.dumps(tiles,indent=1),encoding='utf8')
