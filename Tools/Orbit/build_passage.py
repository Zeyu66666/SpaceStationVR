"""Transfer tunnel, airlock controls, medical and exercise equipment."""
import sys
from pathlib import Path
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).parent))
from build_quarters import *
def hatch():
    # Standard pressure frame, bolt circle and clamping lands. OD 1.64 m.
    for r,ri,z,d,c in [(.822,.462,-.021,.136,'gun'),(.81,.503,.012,.08,'greige'),
                         (.777,.578,.019,.028,'steel'),(.756,.681,.029,.03,'silver'),
                         (.713,.67,.039,.03,'ivory'),(.667,.585,.022,.017,'carbon'),
                         (.635,.557,.026,.03,'rubber'),(.594,.568,.034,.04,'gun'),
                         (.543,.516,.014,.026,'nickel'),(.49,.466,-.024,.079,'steel')]:
        ring(0,0,z,r,ri,d,c,96,.005)
    for j in range(24):
        a=j*pi/12; x,y=cos(a),sin(a)
        if not mobile or j%2==0:
            bolt(x*.728,y*.728,.03,.012)
        if j%3==0:
            plate(x*.633,y*.633,.042,.185,.106,.041,'gun',.018,.003,a)
            plate(x*.643,y*.643,.05,.179,.088,.024,'panel',.014,.003,a)
            plate(x*.586,y*.586,.057,.054,.082,.021,'yellow',.009,.003,a)
            bolt(x*.678,y*.678,.051,.014,black=True)
        elif j%3==1:
            plate(x*.64,y*.64,.03,.086,.022,.014,'orange',.006,.002,a)
    for s in [-1,1]:
        grip(s*.777,0,.04,.454,.016,'cobalt',pi/2,.12)
        for d in [-1,1]:
            hinge(s*.543,.31*d,.079,.148)
    sticker('seal',0,.75,.047,.312,.053)
    sticker('serial',0,-.744,.048,.205,.038)
    combine('HatchRim',(0,0,0))

    disc(0,0,.018,.547,.099,'panel',96,.006)
    # Outer retaining flange and the opposite side of the fused viewport.
    ring(0,0,-.09,.504,.463,.014,'steel',64,.002,-Z)
    ring(0,0,-.085,.454,.442,.01,'gun',64,.001,-Z)
    ring(0,.229,-.095,.156,.108,.02,'nickel',40,.003,-Z)
    disc(0,.229,-.086,.109,.01,'ink',40,.002,-Z)
    for j in range(12):
        a=j*pi/6
        bolt(.483*cos(a),.483*sin(a),-.09,.01,-Z,True)
    # Moving knuckles join the leaf to both guide pins throughout the stroke.
    for y in (-.31,.31):
        plate(.411,y,.092,.084,.071,.085,'gun',.012,.004)
        plate(.469,y,.107,.16,.058,.036,'steel',.013,.004)
        disc(.548,y+.04,.089,.031,.08,'nickel',18,.004,Y)
        bolt(.411,y,.107,.011,black=True)
    disc(0,0,.033,.527,.072,'linen',96,.009)
    ring(0,0,.042,.493,.46,.016,'silver',96,.003)
    ring(0,0,.042,.45,.445,.012,'grey',96,.002)
    for i in range(16):
        a=i*2*pi/16
        x,y=cos(a),sin(a)
        if not mobile or i%2==0:bolt(.477*x,.477*y,.043,.008)
        if i%4==2:
            plate(x*.38,y*.38,.041,.142,.046,.014,'greige',.016,.003,a)
            plate(x*.38,y*.38,.048,.108,.021,.012,'panel',.008,.003,a)
    # Fused viewport and retaining flange
    for r,ri,z,c in [(.171,.136,.045,'gun'),(.16,.128,.052,'nickel'),(.136,.10,.053,'rubber'),(.118,.107,.058,'steel')]:
        ring(0,.229,z,r,ri,.029,c,52,.003)
    disc(0,.229,.046,.107,.013,'ink',44,.002)
    ring(0,.229,.047,.102,.098,.007,'blue',42,.001)
    for j in range(10):bolt(.147*cos(j*pi/5),.229+.147*sin(j*pi/5),.053,.005)
    for s in [-1,1]:
        plate(s*.335,.02,.043,.114,.251,.023,'trim',.018,.005)
        plate(s*.335,.023,.053,.083,.211,.021,'grey',.012,.002)
        plate(s*.335,.023,.057,.064,.118,.023,'steel',.011,.002)
        bolt(s*.335,.103,.054,.008)
        bolt(s*.335,-.061,.054,.008)
        sticker('hatch' if s<0 else 'seal',s*.231,-.301,.041,.144,.026)
    sticker('leak',0,.418,.04,.206,.036)
    sticker('lock',0,-.405,.04,.174,.033)
    for r,depth,z,c in [(.115,.018,.042,'carbon'),(.095,.022,.061,'grey'),(.064,.055,.088,'nickel')]:
        disc(0,-.144,z,r,depth,c,30,.004)
    combine('HatchLeaf',(0,0,0))
    for r,ri,z,c in [(.21,.16,.098,'carbon'),(.206,.182,.108,'blue'),(.194,.175,.114,'cobalt')]:
        ring(0,0,z,r,ri,.026,c,56,.006)
    for i in range(5):
        a=i*2*pi/5+pi/2;x,y=cos(a),sin(a)
        plate(.105*x,.105*y,.094,.148,.033,.019,'silver',.011,.003,a)
        plate(.17*x,.17*y,.103,.048,.038,.024,'gun',.006,.002,a)
        bolt(.165*x,.165*y,.105,.006)
    disc(0,0,.12,.059,.066,'gun',24,.005)
    disc(0,0,.126,.047,.014,'panel',24,.003)
    disc(0,0,.135,.031,.025,'grey',6,.003)
    plate(0,.191,.12,.034,.033,.027,'yellow',.009,.002)
    combine('HatchWheel',(0,-.144,0))

def iris():
    # A recessed aperture carries the orbital material, independent of cabin lighting.
    disc(0,0,-.045,.47,.012,'ink',64,.002)
    combine('ZenithView',(0,0,-.18))
    for i in range(6):
        ring(0,0,-.04+i*.01,.508-i*.015,.493-i*.015,.032,['gun','steel','gun','grey','carbon','seal'][i],72,.002)
    for j in range(8):
        a=pi*j/4
        x,y=cos(a),sin(a)
        plate(.463*x,.463*y,.018,.014,.085,.014,'ice',.005,.001,a)
    combine('ZenithWell',(0,0,-.12))
    for side in [-1,1]:
        x=side*.421
        path([(x,0,-.53),(x,-.11,-.52),(x,-.2,-.49),(x,-.354,-.31),(x,-.54,-.114),(x,-.684,.042)],.023,'steel',14)
        path([(x,0,-.53),(x,-.087,-.62),(x,-.21,-.59),(x,-.233,-.492),(x,-.51,-.145)],.016,'blue',12)
        for n in range(3):
            plate(x,-n*.314,-.51+n*.27,.042,.077,.061,'gun',.012,.002)
    for n in range(4):
        y=-.105-n*.182;z=-.469+n*.164
        disc(.44,y,z,.025,.88,'silver',16,.005,X)
        for s in [-1,1]:
            disc((.32 if s>0 else -.103),y,z,.032,.218,'blue',16,.005,X)
            for k in range(2 if mobile else 6):
                xx=s*(.122+.031*k)
                disc(xx,y,z,.0325,.008,'cobalt',12,.002,X)
            disc(s*.365,y,z,.029,.029,'yellow',14,.004,X)
    combine('ZenithLadder',(1.61,0,0))

def press():
    # Origin at the centre of the digital readout. Controls sit on a canted shelf.
    plate(0,0,-.009,.782,.388,.141,'panel',.031,.008)
    panel(0,0,-.002,.74,.354,'steel')
    plate(0,0,.001,.675,.319,.032,'seal',.024,.005)
    sticker('air',0,.171,.003,.173,.043)
    for s in [-1,1]:
        grip(s*.37,-.016,.017,.207,.009,'blue',pi*.5,.033)
        path([(s*.286,.01,-.105),(s*.286,-.179,-.084),(s*.246,-.46,.05)],.025,'steel')
    plate(0,-.975,.162,.684,1.393,.433,'carbon',.03,.006)
    panel(0,-1.05,.21,.663,1.214,'ivory')
    slot(0,-1.517,.215,.494,.167,'steel')
    sticker('air',.135,-.564,.215,.231,.058)
    grip(-.11,-.546,.212,.184,.014,'blue')
    for s in [-1,1]:
        for j in range(3):
            x=s*(.181-.06*j);y=-.735
            disc(x,y,.217,.03,.014,'rubber',18,.002)
            disc(x,y,.23,.024,.018,'silver',16,.003)
            cable([(x,y,.229),(x,y,.376),(x*.71,-1.318,.381),(x*.71,-1.32,.251)],.012,['blue','orange','steel'][j],10,8)
            disc(x*.71,-1.32,.255,.021,.043,'gun',16,.003)
    plate(0,-1.04,.364,.433,.034,.047,'grey',.006,.002)
    for x in (-.203,.203):bolt(x,-1.04,.365)
    light(0,-.43,.219,.567)
    combine('LockConsole',(-1.44,0,0))
    plate(0,0,0,.696,.309,.096,'rubber',.024,.006)
    plate(0,0,.004,.682,.301,.02,'silver',.018,.005)
    panel(0,0,.011,.651,.282,'blank')
    for x in [-.16,0,.16]:
        plate(x,0,.019,.158,.203,.016,'gun',.012,.002)
        plate(x,0,.024,.146,.193,.016,'seal',.01,.002)
        for s in [-1,1]:
            plate(x+s*.068,0,.044,.009,.19,.026,'steel',.004,.001)
    for j in [-1,1]:
        for i in range(6):
            plate(j*.275,(i-2.5)*.031,.015,.046,.014,.012,'yellow' if i%2 else 'carbon',.003,.001,.31)
    combine('LockKeyboard',(-1.42,-.285,.22))
    plate(0,0,.037,.126,.174,.028,'carbon',.012,.005)
    plate(0,0,.042,.123,.17,.014,'grey',.01,.003)
    combine('LockKey',(-1.42,-.285,.22))

def medic():
    panel(0,-.045,-.012,1.136,1.887,'greige')
    plate(0,.068,.223,.909,1.138,.261,'gun',.039,.008)
    panel(0,.071,.236,.88,1.098,'ivory')
    sticker('med',-.101,.534,.242,.397,.099)
    light(.265,.53,.25,.211,'mint')
    for s in [-1,1]:
        x=s*.194
        panel(x,.096,.253,.384,.672,'trim',False)
        plate(x,.093,.26,.34,.579,.018,'linen',.025,.008)
        for y in (-.18,.374):hinge(s*.384,y,.268)
        if s==-1:
            label('mission',x,.165,.262,.19,.19)
            sticker('kit6',x,-.046,.263,.235,.07)
        else:
            plate(x,.13,.268,.242,.073,.009,'teal',.005,.002)
            plate(x,.13,.269,.074,.247,.009,'teal',.005,.002)
            sticker('seal',x,-.073,.264,.171,.029)
        plate(x,-.347,.251,.31,.118,.023,'panel',.016,.003)
        grip(x,-.35,.252,.19,.012,'gun')
    for j in [-.138,.338]:
        plate(0,j,.277,.092,.095,.033,'grey',.009,.002)
        plate(0,j,.29,.052,.077,.022,'steel',.011,.003)
        plate(0,j,.293,.038,.018,.008,'yellow',.003,.001)
    panel(0,-.701,.026,.929,.324,'trim')
    slot(0,-.715,.03,.646,.173)
    grip(0,-.53,.023,.77,.014,'blue')
    combine('CrewMed',(2.916,-.14,0))

def fitness():
    panel(0,-.282,-.002,1.13,2.181,'panel')
    panel(0,.336,.089,.881,.661,'ivory')
    screen('bpm',-.146,.385,.107,.409)
    sticker('fit',-.163,.596,.092,.332,.082)
    sticker('exercise',.235,.388,.098,.325,.146)
    slot(.228,.557,.093,.286,.07)
    light(-.009,.069,.095,.463)
    grip(0,-.067,.092,.721,.017,'blue',0,.103)
    for i in range(2):
        panel(0,-.394-.552*i,.04,.72,.526,'greige')
        quilt(0,-.394-.552*i,.041,.664,.459,.064,'indigo',20,14,1)
        plate(0,-.394-.552*i,.117,.644,.052,.025,'web',.009,.002)
    for j in [-1,1]:
        x=j*.441
        plate(x,-.41,.058,.093,1.879,.124,'gun',.018,.004)
        disc(x,.48,.09,.023,1.744,'silver',18,.003,Y)
        for y in (-1.136,-.437,.411):
            disc(x,y+.054,.09,.041,.113,'gun',19,.003,Y)
            disc(x,y+.052,.09,.042,.02,'blue',19,.003,Y)
            bolt(x,y,.133,.012)
        ring(x,-.509,.153,.07,.036,.064,'silver',24,.004)
        disc(x,-.509,.159,.046,.044,'carbon',22,.003)
        for t in [-1,1]:
            cable([(x+.014*t,-.499,.157),(x+.008*t,-.599,.356),
                   (x*.74+.01*t,-.61,.465),(x*.57+.014*t,-.483,.56)],.008,'blue',8)
        plate(x*.57,-.48,.586,.052,.087,.048,'gun',.011,.002)
        path([(x*.57,-.458,.56),(x*.57+.086,-.319,.56),(x*.57-.086,-.319,.56),(x*.57,-.458,.56)],.011,'web',9)
        disc(x*.57+.084,-.32,.56,.017,.169,'rubber',14,.002,X)
        disc(x*.57+.079,-.32,.56,.018,.011,'yellow',12,.002,X)
    plate(0,-1.41,.746,1.086,.165,.693,'gun',.05,.009)
    plate(0,-1.396,.762,1.052,.112,.059,'trim',.023,.006)
    plate(0,-1.309,.391,.523,.916,.043,'rubber',.044,.004,axis=Y)
    for j in [-1,1]:
        plate(j*.48,-1.31,.382,.638,.07,.058,'silver',.018,.009,axis=Y)
        plate(0,-1.302,.396+j*.252,.488,.011,.019,'yellow',.003,.001,axis=Y)
    if not mobile:
        for k in range(25):
            plate((k-12)*.033,-1.308,.382,.47,.004,.012,'gun',.001,.00025,axis=Y)
    combine('ExerciseBay',(-2.593,0,0))

def tunnel():
    # A 1 m pressure duct section. Repeated in the centre aisle, not over the handrails.
    plate(0,0,-.019,.824,1,.104,'carbon',.012,.003)
    for x in [-.322,.322]:
        plate(x,0,.023,.145,.967,.051,'ivory',.018,.004)
        plate(x,0,.028,.043,.852,.015,'grey',.009,.002)
        plate(x,0,.03,.019,.749,.017,'warm',.006,.002)
        for s in [-1,1]:
            bolt(x,s*.446,.024,.009)
    panel(0,0,.016,.476,.96,'trim',False)
    sticker('vent',0,.371,.02,.206,.036)
    for i in range(2):
        y=.152-.312*i
        plate(0,y,.019,.415,.284,.026,'gun',.015,.002)
        label('shadow',0,y,.02,.385,.251)
        for j in range(4 if mobile else 9):
            plate(0,y+(j-(1.5 if mobile else 4))*(.063 if mobile else .029),.03,.379,.01,.023,'steel',.002,.0004,steps=1)
    disc(0,-.379,.025,.054,.019,'grey',24,.003)
    ring(0,-.379,.031,.048,.027,.015,'carbon',24,.002)
    disc(0,-.379,.032,.027,.013,'seal',18,.003)
    disc(.013,-.362,.033,.005,.008,'mint',10,.001)
    combine('ReturnStrip',(1.061,1.63,0))

    plate(0,0,.005,.64,.987,.017,'gun',.019,.003)
    for i in range(3):
        y=(i-1)*.309
        plate(0,y,.011,.603,.29,.012,'carbon',.013,.002)
        label('shadow',0,y,.0115,.584,.267)
        for s in [-1,1]:
            plate(s*.169,y,.014,.013,.272,.013,'grey',.002,.0005,steps=1)
    for s in [-1,1]:
        plate(s*.314,0,.013,.033,.984,.024,'steel',.007,.002)
        for k in (-1,1):
            bolt(s*.313,k*.379,.013,.007,black=True)
    combine('HeelGrid',(0,1.66,0))

    # Split raceway with thermal insulation fittings and coloured line identification.
    plate(0,0,-.039,1.525,.343,.106,'carbon',.02,.003)
    for i in range(4):
        y=(i-1.5)*.069
        r=[.018,.032,.024,.015][i]
        disc(.766,y,0,r,1.532,['indigo','steel','ivory','orange'][i],12,.001,X)
        for s in [-1,1]:
            for k in range(2 if mobile else 4):
                x=s*.513+(k-1.5)*.024
                disc(x,y,0,r+.007,.021,['nickel','gun','steel','blue'][k],12,.001,X)
    for x in [-.692,0,.692]:
        plate(x,0,.048,.054,.328,.107,'panel',.009,.002)
        plate(x,0,.053,.036,.229,.021,'grey',.007,.002)
        for s in [-1,1]:bolt(x,s*.135,.049,.009)
    sticker('keep',.23,0,.043,.279,.047)
    combine('PipeTray',(-1.09,1.286,0))
    # Cargo workbench pad away from the hatch.
    panel(0,0,0,1.27,1.749,'greige')
    for i in range(3):
        y=(i-1)*.492
        plate(0,y,.033,1.171,.465,.081,'indigo',.025,.008)
        quilt(0,y,.033,1.14,.424,.061,'linen2',20,11,1)
        for x in (-.355,.355):
            plate(x,y,.095,.038,.446,.021,'web',.006,.001)
            plate(x,y,.108,.058,.073,.024,'steel',.006,.002)
            bolt(x,y,.109)
        sticker('kit'+str(i+4),-.116,y,.1,.228,.066,-.025*i)
    grip(0,.785,.011,.842,.013,'blue')
    combine('Liner',(2.77,1.867,0))

if __name__=='__main__':
    hatch()
    iris()
    press()
    medic()
    fitness()
    tunnel()
    save('Passage','CrewPlates.png')
