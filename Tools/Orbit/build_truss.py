"""Orbital maintenance arm. Each link consists of two rigid telescoping sections.
The paired pieces face +Z in their own local space. All dimensions in metres.
Use Blender in background mode with -- --lite for the reduced mesh kit.
"""
from pathlib import Path
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).parent))
from build_quarters import *

def bearing():
    # Double reduction drive, thermal blanket, keyed plates, retaining rings.
    disc(0,0,.214,.228,.428,'gun',48,.033)
    disc(0,0,.141,.236,.282,'ivory',48,.025)
    for s in (-1,1):
        a=Z*s
        for z,r,h,c in [(.164,.235,.038,'seal'),(.181,.241,.033,'silver'),(.191,.217,.021,'brass'),
                        (.221,.204,.034,'carbon'),(.239,.181,.035,'ivory'),(.248,.124,.021,'steel'),
                        (.255,.097,.019,'seal'),(.267,.082,.017,'nickel'),(.269,.067,.01,'gun')]:
            disc(0,0,z*s,r,h,c,44,.005,axis=a)
        for i,(x,y) in enumerate(circle(12)):
            if i%2 and mobile: continue
            bolt(x*.154,y*.154,.239*s,.0115,a,True)
            if i%3==0:
                plate(x*.206,y*.206,.194*s,.075,.025,.028,'orange',.004,.002,i*pi*s/6+pi/2,axis=a)
        for j in range(3):
            plate(0,.03*(j-1),.271*s,.074,.011,.006,'silver',.003,.001,axis=a)
    combine('RmsGimbal',(-.78,.4,0))

def link():
    # Hollow composite housing with redundant electrical raceways and clamps.
    ring(0,0,3.34,.166,.138,3.185,'panel',36,.008)
    for j in range(4):
        z=.22+.745*j
        ring(0,0,z+.736,.173,.162,.736,'linen' if j!=2 else 'ivory',36,.004)
    for z in (.215,.927,1.672,2.417,3.18):
        ring(0,0,z+.031,.182,.161,.065,'carbon',36,.004)
        ring(0,0,z+.023,.185,.18,.03,'nickel',36,.002)
        for s in (-1,1):
            plate(s*.199,0,z,.088,.186,.065,'gun',.012,.004,axis=X*s)
            for j in (-1,1):
                bolt(s*.199,.067*j,z,.011,X*s)
    for z,c in [(.32,'orange'),(.36,'black'),(3.13,'brass'),(3.27,'gun'),(3.32,'nickel')]:
        ring(0,0,z,.185,.147,.047,c,36,.005)
    for s in (-1,1):
        for j,c in enumerate(('ink','gold','nickel')):
            if mobile and j==2: continue
            u=s*.179; y=(j-1)*.029
            cable([(u*.57,y,.18),(u,y,.21),(u,y,.35),(u,y,.46),
                   (u,y,1.35),(u,y,2.64),(u,y,3.02),
                   (u,y,3.2),(u,y,3.25),(u*.8,y,3.28)],.012,c,10,5)
        plate(0,s*.177,1.295,.48,.119,.019,'carbon',.014,.004,axis=Y*s)
        label('robot',0,s*.178,1.295,.47,.108,pi if s<0 else 0,Y*s)
    for j in range(2):
        z=2.68+.106*j
        ring(0,0,z,.176,.173,.059 if j else .036,'blue' if j else 'darkred',40,.001)
    combine('RmsSleeve')
    # Retractable inner tube. Registration marks are physically inset into guide lands.
    disc(0,0,3.16,.132,3.03,'steel',32,.008)
    for j in range(4):
        ring(0,0,.9+.73*j,.134,.13,.721,'greige',32,.002)
    for z,r,c in [(.23,.179,'seal'),(.29,.175,'brass'),(.34,.15,'nickel'),(.38,.149,'carbon')]:
        ring(0,0,z,r,.123,.061,c,32,.004)
    for j in range(0,29,2 if mobile else 1):
        z=.42+j*.092
        plate(0,.135,z,.018,.072 if j%5==0 else .034,.007,'orange' if j%5==0 else 'gun',.003,.001,axis=Y)
    combine('RmsPiston',(.61,0,0))

def pedestal():
    disc(0,0,.066,.383,.185,'carbon',32,.015)
    for z,r,d,c in [(.073,.361,.047,'panel'),(.088,.27,.055,'seal'),(.102,.244,.052,'orange'),(.159,.215,.069,'ivory')]:
        disc(0,0,z,r,d,c,40,.009)
    for x,y in circle(10):
        bolt(x*.324,y*.324,.074,.019)
    for i in range(2):
        s=2*i-1
        plate(s*.255,0,.319,.073,.284,.29,'steel',.025,.012)
        plate(s*.27,0,.32,.053,.192,.186,'ivory',.017,.007)
    combine('RmsFoot',(-.72,-.46,0))

def service(index):
    # Strap-mounted telemetry & junction enclosures. Back side sits down on a curved shell.
    for x in (-.215,.215):
        plate(x,0,.033,.10,.89,.137,'gun',.024,.008)
        for s in (-1,1): bolt(x,s*.386,.033,.019)
    plate(0,0,.113,.59,.69,.106,'greige',.042,.015)
    plate(0,0,.124,.565,.662,.035,'seal',.033,.005)
    plate(0,0,.169,.554,.653,.061,'linen',.031,.011)
    pinset(0,0,.17,.492,.591,.011)
    sticker('beacon' if index==1 else 'beacon'+str(index),0,.213,.172,.404,.098)
    plate(0,-.048,.18,.436,.302,.019,'gun',.02,.005)
    for j in range(9):
        plate(0,j*.03-.166,.194,.391,.021,.021,'panel',.007,.003)
    for x in (-.15,0,.15):
        for z,r,c in [(.186,.026,'ink'),(.207,.022,'steel'),(.22,.017,'gold')]:
            disc(x,-.263,z,r,.023,c,12,.003)
        u=x+.043
        cable([(x,-.263,.22),(x,-.263,.305),(x+.035,-.31,.328),(x+.035,-.38,.236),
               (x+.035,-.46,.135),(u,-.5,.108),(u,-.5,.045)],.012,'rubber',10,7)
        # Sealed hull penetration, compression nut and stepped strain relief.
        disc(u,-.5,.009,.044,.058,'gun',16,.002)
        disc(u,-.5,.017,.039,.012,'silver',16,.002)
        disc(u,-.5,.033,.027,.018,'steel',8,.002)
        disc(u,-.5,.038,.023,.006,'brass',16)
        disc(u,-.5,.064,.017,.027,'carbon',12)
        for k in range(3):
            ring(u,-.5,.046+k*.007,.019,.015,.004,'gun',12,.0008)
        if not mobile:
            for s in (-1,1):bolt(u+s*.032,-.5,.017,.004)
    combine('RelayPod'+str(index),(-1.75,.1+(index-1)*1.26,0))

def conduit():
    # Dorsal cable carrier, one metre long. A single draw for a whole rail segment.
    plate(0,0,.021,.215,.998,.085,'gun',.012,.005)
    # Folded truss cheeks sit inside the envelope of the carrier clamps.
    for s in (-1,1):
        x=.102*s
        path([(x,-.5,.084),(x,.5,.084)],.011,'silver',8)
        for k in range(6):
            y=-.5+k/6
            path([(x,y,.022),(x,y+1/12,.084),(x,y+1/6,.022)],.009,'steel',8)
        for y in (-.49,0,.49):
            plate(x,y,.095,.041,.033,.102,'panel',.004,.001)
            bolt(x,y,.095,.006)
    for x,c in [(-.056,'silver'),(.003,'nomex'),(.056,'brass')]:
        path([(x,-.5,.052),(x,.5,.052)],.024,c,12)
    for y in (-.39,.39):
        plate(0,y,.085,.256,.064,.079,'steel',.011,.004)
        for x in (-.101,.101):
            bolt(x,y,.085,.012)
    combine('DorsalRun',(-2.3,.13,0))
    # Captive insulated fasteners at panel seams.
    for side in (-1,1):
        x=side*.062
        plate(x,0,.019,.1,.218,.056,'panel',.014,.003)
        for y in (-.074,.074): bolt(x,y,.02,.011)
    plate(0,0,.042,.175,.068,.033,'silver',.014,.005)
    combine('Cleat',(-2.75,.13,0))

bearing()
link()
pedestal()
for index in range(1,5):
    service(index)
conduit()
save('Truss','CrewPlates.png')
