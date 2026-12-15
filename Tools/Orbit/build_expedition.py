"""Field instruments and sun tracker. The panel pivots are shared with the Unity rig."""
from pathlib import Path
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).parent))
from flight_hardware import *

def housing(name,w,h,cy,tag,lug):
    # Four-point hinged electronics enclosure with pressure equalization fins.
    plate(0,cy,-.025,w-.048,h-.034,.121,'gun',.048,.009)
    plate(0,cy,-.018,w,h,.036,'silver',.036,.008)
    plate(0,cy,-.014,w-.008,h-.008,.012,'rubber',.036,.003)
    plate(0,cy,-.004,w-.006,h-.006,.013,'ivory',.034,.005)
    plate(0,cy,-.002,w-.094,h-.068,.01,'black',.022,.003)
    plate(0,cy,.001,w-.116,h-.09,.008,'seal',.016,.002)
    pinset(0,cy,-.003,w-.059,h-.062,.011)
    for j in (-1,1):
        for k in (-1,1):
            x=j*(w/2-.024)
            y=cy+k*(h/2-.067)
            plate(x,y,.007,.033,.042,.014,'carbon',.006,.002)
            bolt(x,y,.006,.008)
        for k in range(1 if mobile else 4):
            plate(j*(w/2-.016),cy,-.062-.016*k,.046,h-.155,.014,'steel',.006,.002)
        plate(j*(w/2-.025),cy,.008,.030,h-.245,.028,'gun',.009,.003)
        plate(j*(w/2-.025),cy,.011,.009,h-.257,.006,'yellow',.004,.001)
        if not mobile:
            for k in range(5):
                plate(j*(w/2-.025),cy+(k-2)*.024,.012,.027,.008,.006,'steel',.003,.0008,.42)
        x=lug*j
        # Upper and lower face safety rails, with bonding screws.
        for k in (-1,1):
            y=cy+k*(h/2-.019)
            plate(x,y,.011,.102,.027,.024,'steel',.006,.002)
            for m in (-1,1):
                bolt(x+m*.037,y,.012,.006,black=True)
            if k==1:
                path([(x-.026,y,.01),(x-.026,y,.027),(x-.019,y,.037),(x+.019,y,.037),(x+.026,y,.027),(x+.026,y,.01)],.006,'nickel',8)
        # Rear gimbal, brace and strain-relief conduit.
        path([(x,cy,-.114),(x,cy,-.186),(x*.85,cy,-.241),(x*.34,cy,-.29),(0,cy,-.29)],.026,'silver')
        for q in (0,1,2):
            ring(x,cy,-.142-q*.017,.046,.022,.017,['seal','brass','carbon'][q],20,.002)
        cable([(x,cy-h*.24,-.13),(x*.91,cy-h*.31,-.225),(x*.37,cy-.074,-.325),(0,cy,-.312)],.013,'rubber',8)
    label(tag,0,cy+h*.5-.018,.000,.162,.027)
    label('serial',0,cy-h*.5+.019,.000,.128,.022)
    disc(0,cy,-.278,.092,.047,'steel',32,.005)
    disc(0,cy,-.312,.061,.113,'carbon',32,.005)
    ring(0,cy,-.327,.073,.051,.018,'brass',32,.003)

def field():
    housing('ArrayBoard',.973,.623,0,'solar',.307)
    plate(0,.085,.007,.874,.366,.016,'carbon',.024,.004)
    plate(0,.085,.011,.850,.345,.011,'ink',.016,.003)
    for i in range(4):
        x=(i-1.5)*.214
        plate(x,-.18,.007,.215,.152,.013,'steel',.011,.003)
        plate(x,-.18,.011,.204,.143,.012,'seal',.009,.003)
        for direction in (-1,1):
            plate(x+.094*direction,-.18,.022,.008,.126,.016,'rubber',.003,.001)
    combine('ArrayBoard',(0,.48,0))
    plate(0,0,.024,.181,.125,.025,'carbon',.012,.004)
    plate(0,0,.027,.173,.115,.014,'blank',.009,.003)
    combine('ArrayKey',(-.32,.305,0))
    for i,name in enumerate(['FootBoard','BlanketBoard']):
        h=.382 if i==0 else .435
        w=.642
        housing(name,w,h,0,'arm' if i==0 else 'thermal',.194)
        plate(0,.072,.006,.537,h-.21,.012,'carbon',.012,.003)
        plate(0,.072,.009,.509,h-.235,.012,'ink',.009,.002)
        plate(0,-.085,.01,.371,.121,.012,'steel',.012,.002)
        plate(0,-.085,.018,.361,.114,.013,'blank',.011,.003)
        for j in (-1,1):
            disc(j*.219,-.085,.011,.033,.015,'grey',32,.003)
            ring(j*.219,-.085,.017,.027,.018,.011,'nickel',36,.002)
            disc(j*.219,-.085,.013,.018,.011,'carbon',24,.002)
        combine(name,((i-.5)*.69,-.14,0))

def drive():
    # Axial hub. Mesh X points at the centre of the station on the positive wing.
    for x,r,d,c in [(.208,.36,.094,'gun'),(.138,.338,.13,'grey'),(.056,.348,.07,'ivory'),
                    (.006,.339,.108,'ivory'),(-.063,.367,.043,'steel'),(-.066,.364,.025,'brass'),
                    (-.101,.328,.071,'carbon'),(-.168,.284,.084,'silver'),(-.229,.206,.123,'ivory'),
                    (-.31,.164,.125,'grey'),(-.39,.118,.771,'gun')]:
        disc(x,.0,.0,r,d,c,64,.007,X)
    for plane in [.184,.15,.014,-.018,-.047,-.12,-.151,-.18,-.21,-.26,-.291]:
        r=.368 if plane>0 else .344 if plane>-.08 else .333 if plane>-.16 else .292 if plane>-.22 else .218
        ring(plane,0,0,r,r-.026,.012,'nickel' if plane>-.1 else 'steel',64,.002,X)
    for j in range(16):
        t=2*pi*j/16
        v=Y*cos(t)+Z*sin(t)
        plate(*(-X*.003+v*.348),.041,.192,.024,'silver',.009,.003,pi*.5,axis=v)
        bolt(*(-X*.109+v*.34),.011,-X)
        bolt(*(-X*.26+v*.245),.012,-X)
        if j%4==1:
            plate(*(-X*.144+v*.389),.128,.215,.097,'carbon',.021,.007,pi*.5,axis=v)
            plate(*(-X*.144+v*.398),.125,.209,.018,'ivory',.019,.004,pi*.5,axis=v)
            label('id1',* (-X*.144+v*.399),.09,.033,axis=v)
            cable([(-.22,.385*cos(t),.385*sin(t)),(-.39,.432*cos(t),.432*sin(t)),
                   (-.52,.151*cos(t),.151*sin(t)),(-.615,.138*cos(t),.138*sin(t))],.015,'rubber',10)
    for i in range(13):
        d=-.404-i*.054
        ring(d,0,0,.139,.111,.036,'gold' if i%3 else 'brass',24,.004,X)
    combine('ArrayHub',(0,-1.03,0))

def spar():
    # Repeated mast section. x runs across a panel, y between leading/trailing ends.
    w=.93
    for y in (-.066,.066):
        disc(w/2,y,0,.036,w,'silver',16,.003,X)
        ring(.464,y,0,.05,.033,.065,'steel',20,.004,X)
    for k in range(4):
        x=(k-1.5)*.221
        s=1 if k%2 else -1
        path([(x-.108,-.062*s,0),(x+.108,.062*s,0)],.012,'brass',8)
    cable([(-w/2,0,.044),(-.21,.031,.042),(.262,-.008,.052),(w/2,.0,.044)],.015,'rubber',8)
    for j in (-1,1):
        y=.945*j
        plate(.44,y,.033,.047,1.69,.061,'silver',.009,.003)
        plate(.44,y,.036,.021,1.635,.008,'grey',.003,.001)
        plate(0,j*1.776,.024,w,.041,.052,'nickel',.006,.002)
        plate(0,j*.144,.026,w,.046,.046,'gold',.006,.002)
        for k in range(4):
            yy=j*(.144+k*.537)
            plate(.44,yy,.045,.065,.114,.09,'carbon',.016,.003)
            plate(.44,yy,.048,.062,.068,.009,'brass',.006,.002)
            if not mobile: bolt(.44,yy,.052,.01,black=True)
        # Slim frame and pronounced flex hinge plates, leaving the two cells as separate PBR laminate surfaces.
        for i in (-1,1):
            plate(i*.435,y,.015,.031,1.588,.032,'gold',.004,.001)
        plate(0,y,-.008,.876,1.593,.018,'ink',.01,.002)
        if not mobile:
            for i in range(4):
                plate(.24-(i%2)*.48,y+j*(i//2-.5)*1.54,.018,.064,.083,.026,'gun',.004,.003)
    combine('ArrayBeam',(0,-1.82,0),False)

def louver():
    plate(0,0,-.012,.361,.418,.09,'grey',.026,.006)
    plate(0,0,.003,.363,.419,.023,'silver',.029,.006)
    plate(0,0,.007,.342,.402,.017,'greige',.021,.003)
    plate(0,.012,.013,.292,.325,.015,'seal',.017,.004)
    plate(0,.012,.015,.270,.31,.012,'carbon',.004,.002)
    pinset(0,0,.007,.324,.37,.009)
    for i in (-1,1):
        plate(i*.153,.009,.043,.016,.326,.058,'steel',.005,.002)
        plate(i*.153,.009,.045,.008,.302,.02,'brass',.003,.001)
        path([(i*.08,-.181,-.07),(i*.23,-.115,-.098),(i*.301,-.115,-.098)],.016,'carbon')
        ring(i*.101,-.179,-.072,.03,.013,.052,'gold',20)
        for j in range(6):
            y=(j-2.5)*.052+.012
            disc(i*.164,y,.04,.016,.041,'gun',14,.002,i*X)
            bolt(i*.165,y,.04,.008,i*X)
    for i in range(15 if not mobile else 8):
        plate((i/(14 if not mobile else 7)-.5)*.241,.012,.019,.005,.293,.006,'steel',.002,.001)
    label('thermal',0,-.179,.009,.163,.028)
    combine('Radiator',(.514,-1,.22))
    plate(0,0,.003,.274,.05,.007,'silver',.003,.001)
    plate(0,0,.005,.268,.043,.003,'ivory',.003,.001)
    disc(.158,0,0,.006,.316,'gold',10,.001,X)
    plate(0,.019,.007,.26,.004,.003,'edge',.001,.0005)
    combine('Blade',(.514,-.985,.255))
    # Protective hatch, open position puts it on the opposite side of the hinge pin.
    plate(-.167,0,.003,.342,.414,.029,'ivory',.026,.006)
    plate(-.167,0,.009,.30,.374,.018,'grey',.018,.003)
    plate(-.167,0,.012,.287,.362,.015,'greige',.022,.003)
    for j in range(5):
        plate(-.167,(j-2)*.068,.017,.24,.057,.021,'silver',.016,.005)
    pinset(-.167,0,.004,.302,.373,.008)
    plate(-.167,0,.018,.199,.049,.012,'carbon',.004,.002)
    label('thermal',-.167,0,.019,.186,.037,pi)
    for j in (-1,1):
        disc(0,j*.129+.055,0,.02,.11,'steel',22,.004,Y)
        ring(0,j*.129+.019,0,.024,.018,.034,'gold',20,.001,Y)
    combine('HeatDoor',(.681,-1,.306))

louver()
field()
drive()
spar()
save("Expedition")