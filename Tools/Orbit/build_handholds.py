"""Rail shoe, insulating bushings and anodised handholds. Blender 5.x.
Build the original printed indices with mark_rails.py before FBX export.
The origin is the glove contact, Y follows the tube, Z points away from the vessel.
"""
from pathlib import Path
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).parent))
from flight_hardware import *
materials.update({
    'anodised':(.96,.675,.176,.57,.55),
    'flute':(.84,.506,.084,.52,.47),
    'tape':(1.,.815,.337,.20,.39),
    'wrap':(.115,.173,.222,.18,.31),
})
def rail(number):
    i=number-1
    x,y=i%4*256,i//4*192
    atlas['tag']=((x+6)/1024,(y+6)/1024,(x+250)/1024,(y+186)/1024)
    length=.22 if number==4 else .451 if number==5 else .301
    side=number>=9
    # The circumferential tubes span a chord. The two standoffs must
    # compensate for the 22 mm difference in skin height at the ends.
    depth=.120 if side else .100 if number in (6,7) else .097 if number==8 else .095
    coating='yellow' if not side else 'sky' if number<=10 else 'cream'
    for s in (-1,1):
        a=length*s
        seat=-depth
        plate(0,a,seat+.014,.134,.094,.024,'seal',.020,.003)
        plate(0,a,seat+.022,.129,.09,.013,'silver',.019,.004)
        plate(0,a,seat+.024,.11,.081,.006,'gun',.013,.001)
        disc(0,a,seat+.034,.036,.012,'nickel',22,.002)
        disc(0,a,-.009,.0195,depth-.036,'steel',18,.002)
        disc(0,a,seat+.043,.024,.013,'carbon',18,.001)
        disc(0,a,seat+.047,.022,.006,'brass',18,.001)
        if not mobile:
            for j in (-1,1):
                for k in (-1,1):bolt(.050*j,a+k*.028,seat+.024,.006)
        # Both axial shoes read in the direction of the outbound climb.
        plate(0,a,.026,.121,.075,.046,'gun',.012,.005)
        plate(0,a,.027,.098,.069,.005,'silver',.008,.001)
        plate(0,a,.028,.092,.067,.003,'seal',.005,.001)
        label('tag',0,a,.0285,.088,.064,pi if not side or s>0 else 0)
        if not mobile:
            for j in (-1,1):
                bolt(j*.053,a,.026,.005,black=True)
        for offset,r,w,c in ((.035,.022,.013,'steel'),(.047,.021,.012,'wrap'),(.064,.020,.019,coating),(.071,.019,.006,'seal')):
            disc(0,a-s*offset,0,r,w,c,20,.001,Y*s)
    stop=length-.042
    disc(0,stop,0,.016,stop*2,'anodised',28,.001,Y)
    # Tactile markers at the ends of the palm area, no new colliders.
    for s in (-1,1):
        for k in range(3 if not mobile else 1):
            y=s*(.112+.007*k)
            disc(0,y,0,.0172,.0035,'wrap' if k==0 else 'tape',20,.0006,Y*s)
    if not mobile:
        # The shallow longitudinal flutes share the same centre as the
        # glove solver. Bare metal is visible at each end of the grip tape.
        for cs,sn in circle(12):
            path([(.0159*cs,-.099,.0159*sn),(.0159*cs,.099,.0159*sn)],.00055,'flute',6)
    combine('Hold%02d'%number,((i%4-1.5)*.26,(1-i//4)*1.05,0))
for i in range(1,13):
    rail(i)
save('Handholds','RailMarks.png')
