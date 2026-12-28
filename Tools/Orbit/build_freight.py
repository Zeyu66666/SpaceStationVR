"""RMS exchange kit. Rigid pallets, central grappling pin and hinged catches.
Coordinates in metres with +Z toward the receiving berth, the end effector at -Z.
"""
from pathlib import Path
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).parent))
from flight_hardware import *

def case():
    # Removable equipment case. The two side faces remain readable from the 08 handrail.
    plate(0,0,.225,.586,.502,.45,'umber',.047,.018)
    plate(0,0,.214,.595,.512,.431,'yellow',.043,.016)
    for j in (-1,1):
        z=.197*j
        plate(0,0,z+.024,.614,.528,.044,'carbon',.036,.008)
        plate(0,0,z+.012,.621,.534,.023,'silver',.032,.004)
        for k in (-1,1):
            for m in (-1,1):
                plate(.268*k,.221*m,z+.037,.095,.094,.074,'steel',.021,.004)
                if not mobile: bolt(.267*k,.221*m,z+.038,.012)
        # Access panels on the broad amber side and two captive lock dogs.
        n=X*j
        plate(.301*j,0,0,.294,.336,.018,'orange',.022,.004,axis=n)
        plate(.306*j,0,0,.275,.314,.011,'yellow',.013,.003,axis=n)
        for s in (-1,1):
            plate(.311*j,.169*s,0,.317,.028,.011,'gun',.005,.002,axis=n)
            plate(.316*j,.169*s,0,.257,.012,.01,'nickel',.003,.001,axis=n)
            if not mobile: bolt(.316*j,.169*s,.141,.008,n)
        plate(.311*j,.052,0,.241,.13,.011,'ivory',.006,.002,axis=n)
        label('tray',.312*j,.075,0,.218,.059,axis=n)
        label('serial',.312*j,.021,0,.149,.028,axis=n)
        path([(.309*j,-.101,-.092),(.352*j,-.101,-.092),(.362*j,-.101,-.076),(.362*j,-.101,.076),(.352*j,-.101,.092),(.309*j,-.101,.092)],.013,'nickel')
        for k in (-1,1):
            plate(.118*j,.238*k,.238,.054,.065,.476,'ink',.008,.003)
            plate(.118*j,.239*k,.239,.033,.069,.478,'gun',.004,.002)
    for s in (-1,1):
        for j in (-1,1):
            plate(.225*s,.053*j,-.239,.073,.084,.028,'gun',.009,.002,axis=-Z)
            plate(.225*s,.053*j,-.246,.051,.041,.022,'brass',.004,.001,axis=-Z)
        label('caution',0,.256*s,0,.163,.056,pi if s<0 else 0,Y*s)
    for z,r,h,c in [(.248,.169,.028,'silver'),(.27,.119,.032,'gun'),(.303,.083,.04,'brass')]:
        disc(0,0,z,r,h,c,28,.004)
    for z,r,h,c in [(-.238,.187,.028,'gun'),(-.258,.142,.036,'steel'),(-.272,.095,.028,'brass'),
                    (-.293,.069,.039,'carbon'),(-.467,.02842,.183,'nickel'),(-.488,.061,.027,'steel'),(-.49,.053,.007,'orange')]:
        disc(0,0,z,r,h,c,32,.003,-Z)
    for x,y in circle(6): bolt(.161*x,.161*y,-.241,.009,-Z)
    combine('RmsCase')

def berths():
    # Receiving shoulder. The opposing dogs move independently from their pivots.
    plate(0,0,.418,.728,.60,.078,'gun',.055,.009)
    plate(0,0,.35,.718,.585,.054,'greige',.04,.007,axis=-Z)
    for z,r,h,c in [(.343,.244,.02,'silver'),(.33,.204,.024,'carbon'),(.318,.142,.026,'nickel'),(.306,.102,.02,'gun')]:
        disc(0,0,z,r,h,c,28,.004,-Z)
    ring(0,0,.282,.137,.088,.039,'brass',28,.004,-Z)
    for s in (-1,1):
        plate(.351*s,0,.306,.047,.518,.104,'carbon',.012,.004)
        for k in (-1,1):
            plate(.302*s,.26*k,.371,.111,.084,.145,'grey',.012,.004)
            bolt(.308*s,.266*k,.224,.012,-Z)
            plate(.334*s,.202*k,.223,.014,.092,.015,'mint',.003,.001,axis=-Z)
        plate(0,.302*s,.341,.634,.04,.094,'gun',.01,.003)
        plate(0,.305*s,.245,.462,.017,.015,'mint',.004,.001,axis=-Z)
        disc(0,.332*s,.22,.042,.334,'steel',24,.003,X)
        disc(-.001,.332*s,.22,.042,.334,'steel',24,.003,-X)
    combine('RmsSocket',(0,0,.69))
    plate(0,0,.021,.189,.05,.156,'gun',.009,.003)
    plate(0,-.021,-.078,.167,.085,.039,'brass',.009,.004)
    plate(0,.024,-.054,.14,.009,.076,'yellow',.004,.002)
    # The green witness mark only faces outward on the fully seated latch.
    plate(0,.028,-.054,.099,.006,.042,'mint',.002,.001,axis=Y)
    combine('RmsLatch',(.554,0,0))
    plate(0,-.311,0,.697,.516,.061,'carbon',.026,.005,axis=-Y)
    for i in (-1,1):
        plate(.264*i,-.267,0,.084,.491,.021,'rubber',.01,.004,axis=Y)
        plate(.313*i,-.279,0,.053,.52,.039,'steel',.009,.003,axis=Y)
        plate(.339*i,-.28,0,.414,.032,.012,'brass',.006,.002,axis=X*i)
    combine('RmsTray',(0,-.05,0))
    # Metre-long bifilar trussed carrier with an insulated harness. +Z is the load direction.
    for s in (-1,1):
        for k in (-1,1):
            disc(.076*s,.076*k,1,.021,1,'silver',12,.002)
        plate(0,0,.5+s*.46,.244,.232,.052,'gun',.021,.004)
        plate(0,0,.5+s*.456,.247,.235,.023,'brass',.016,.003)
        for j in range(4):
            dy=.074 if j%2==0 else -.074
            path([(.076*s,-dy,.05+.22*j),(.076*s,dy,.27+.22*j)],.012,'greige',8)
            if not mobile: path([(-dy,.076*s,.05+.22*j),(dy,.076*s,.27+.22*j)],.011,'steel',8)
    disc(0,0,1,.04,1,'rubber',12,.003)
    combine('RmsCarrier',(.97,0,0),False)
    # The guide is drawn in depth, with emission supplied by the flight shader. No light or particles.
    disc(0,0,1,.0038,1,'mint',8,0)
    combine('RmsSight',(1.2,0,0),False)
    disc(0,0,1,.0038,1,'amber',8,0)
    combine('RmsGuide',(1.31,0,0),False)

def shoe():
    # Recessed support jack on the free side of the parked boot platform.
    # The top shoe is retracted during crew transfer, leaving the latch plate on the wrist.
    plate(0,0,.036,.177,.255,.065,'gun',.026,.008)
    plate(0,0,.042,.156,.231,.013,'silver',.017,.004)
    for x in (-.059,.059):
        for y in (-.093,.093): bolt(x,y,.044,.009)
    for s in (-.062,.062):
        disc(0,s,.21,.043,.175,'steel',20,.004)
        ring(0,s,.205,.046,.034,.029,'brass',20,.003)
    combine('RmsJack',(-.516,.52,0))
    plate(0,0,.004,.10,.247,.025,'carbon',.011,.005)
    plate(0,0,-.017,.099,.243,.026,'gold',.009,.003)
    plate(0,0,-.03,.09,.224,.049,'steel',.009,.003)
    for s in (-.062,.062):
        disc(0,s,-.06,.027,.189,'silver',20,.004)
        ring(0,s,-.078,.033,.022,.025,'gun',20,.002)
    combine('RmsShoe',(-.516,.52,.385))

def controls():
    # 475 x 290 mm bolted pendant. The screen and the five switches share one backplane.
    plate(0,0,-.004,.448,.257,.089,'gun',.027,.006)
    plate(0,0,.003,.475,.29,.035,'silver',.029,.005)
    plate(0,0,.006,.462,.279,.009,'ivory',.025,.002)
    plate(0,0,.011,.43,.256,.012,'ink',.017,.003)
    for i in (-1,1):
        for j in (-1,1):
            bolt(.221*i,.125*j,.009,.007)
            plate(.226*i,.076*j,.017,.013,.069,.015,'gun',.003,.001)
        plate(.226*i,0,.019,.01,.076,.018,'brass',.003,.001)
        path([(.164*i,.05,-.073),(.162*i,.052,-.124),(.051*i,0,-.17),(0,0,-.17)],.022,'steel')
        for j in range(2):
            k=i*(.05+j*.103)
            plate(k,-.078,.018,.097,.082,.015,'steel',.009,.002)
    plate(-.127,.024,.016,.163,.072,.012,'steel',.007,.002)
    disc(0,0,-.154,.071,.086,'black',24,.004)
    ring(0,0,-.202,.078,.064,.02,'brass',20)
    combine('RmsBoard',(-.845,0,0))

case()
berths()
shoe()
controls()
save('Freight')
