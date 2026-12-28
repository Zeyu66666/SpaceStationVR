"""5.4 m radiator vanes, drive hatch and hand controller. Dimensions are metres.
The FBX importer reverses mesh X. Locations p() use the Unity wing frame."""
from pathlib import Path
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).parent))
from flight_hardware import *

def p(x,y,z,*args,**kw):
    plate(-x,y,z,*args,**kw)

def cabinet():
    p(0,0,-.015,.493,.277,.103,'gun',.038,.009)
    p(0,0,.003,.524,.311,.038,'silver',.028,.006)
    p(0,0,.008,.514,.303,.014,'ivory',.022,.003)
    p(0,0,.012,.483,.274,.019,'gun',.018,.004)
    p(0,.05,.015,.461,.162,.013,'ink',.011,.003)
    for s in (-1,1):
        for t in (-1,1):
            bolt(s*.244,t*.14,.006,.006)
        p(s*.248,0,.015,.012,.119,.019,'black',.005,.002)
        p(s*.248,0,.019,.006,.084,.009,'brass',.002,.001)
        path([(s*.159,.035,-.1),(s*.155,.031,-.143),(s*.06,0,-.191),(0,0,-.191)],.019,'steel')
        # Two bolted arm saddles and a protected feed from the rear connector.
        p(s*.159,.035,-.114,.109,.098,.017,'silver',.014,.002)
        disc(s*.159,.035,-.142,.033,.023,'carbon',16,.002,-Z)
        ring(s*.159,.035,-.145,.030,.019,.006,'brass',16,.001,-Z)
        for j in (-1,1):
            bolt(s*.159+j*.038,.035,-.136,.006,axis=-Z)
        disc(s*.092,-.052,-.139,.017,.023,'silver',12,.002,-Z)
        cable([(s*.092,-.052,-.137),(s*.092,-.052,-.186),(s*.055,-.046,-.203),
               (s*.031,-.027,-.209)],.009,'rubber',8,7)
    for x,w in [(.131,.193),(-.032,.119),(-.167,.119)]:
        p(x,-.083,.019,w+.009,.095,.023,'silver',.01,.003)
        p(x,-.083,.023,w,.086,.012,'seal',.009,.002)
    disc(0,0,-.18,.065,.061,'carbon',24,.004)
    ring(0,0,-.205,.067,.045,.014,'brass',20,.003)
    disc(0,0,-.253,.056,.022,'steel',20,.003,-Z)
    ring(0,0,-.256,.049,.033,.008,'silver',20,.001,-Z)
    ring(-.205,.098,.024,.017,.012,.015,'steel',20)
    combine('CoolPanel',(0,-1.14,0))
    # A fixed foot cast around the hull and a ball socket, clear of the gate sweep.
    disc(0,0,.013,.142,.097,'gun',24,.006)
    disc(0,0,.024,.134,.024,'silver',24,.004)
    ring(0,0,.032,.102,.089,.012,'brass',24,.002)
    disc(0,0,.062,.082,.041,'steel',20,.006)
    disc(0,0,.078,.061,.021,'gun',20,.003)
    disc(0,0,.086,.043,.022,'silver',16,.005)
    for i in range(8):
        a=i*pi/4
        bolt(.118*cos(a),.118*sin(a),.026,.007)
    combine('HeatSocket',(.48,-1.14,0))

def frame():
    # Bed and insulated headers. The two vane spans share a centre bearing.
    p(0,0,.021,5.34,.987,.044,'steel',.032,.005)
    p(-.43,0,.031,4.31,.922,.023,'carbon',.012,.003)
    for j in range(6):
        y=(j-2.5)*.144
        p(-.43,y,.035,4.18,.133,.015,'gun',.005,.002)
        if not mobile:
            for k in (-1,1): p(-.43,y+k*.026,.037,4.18,.006,.007,'silver',.002,.001)
    for s in (-1,1):
        p(0,.474*s,.074,5.34,.049,.067,'ivory',.012,.004)
        p(0,.465*s,.079,5.21,.012,.011,'nickel',.004,.001)
        disc(2.62,.445*s,.066,.015,5.24,'brass',12,.003,X)
        for x in (-2.36,-.54,1.47,2.48):
            p(x,.473*s,.086,.117,.074,.051,'grey',.009,.002)
            if not mobile: bolt(-x,.476*s,.086,.009)
    for x,w in [(-2.552,.069),(-.54,.172),(1.686,.065)]:
        p(x,0,.147,w,.9,.12,'steel',.016,.003)
        p(x,0,.153,w*.65,.847,.015,'ivory',.011,.003)
        for j in range(6):
            y=(j-2.5)*.144
            p(x,y,.161,w,.058,.021,'carbon',.006,.002)
            p(x,y,.165,w*.43,.026,.012,'brass',.003,.001)
    # Motor bay under the service lid at the forward end.
    p(2.104,0,.052,.748,.855,.057,'seal',.027,.006)
    p(2.104,0,.064,.701,.82,.049,'gun',.018,.004)
    for y in (-.264,0,.264):
        disc(-2.024,y,.116,.102,.06,'silver',20,.005)
        disc(-2.024,y,.119,.084,.013,'black',20,.002)
        ring(-2.024,y,.123,.074,.052,.017,'brass',20,.002)
        bolt(-2.024,y,.123,.022)
        path([(-2.14,y,.081),(-2.25,y,.095),(-2.27,y+.047,.095),(-2.363,y+.047,.095)],.013,'brass',8)
    p(2.36,0,.105,.096,.72,.072,'steel',.007,.003)
    for s in (-1,1):
        disc(-2.498,.36*s+.047,.163,.033,.094,'steel',16,.003,Y)
        p(2.51,.36*s,.151,.072,.095,.111,'grey',.011,.003)
    p(1.804,0,.127,.045,.46,.071,'carbon',.006,.002)
    p(1.804,0,.13,.019,.316,.009,'mint',.003,.001)
    combine('HeatFrame')
    # The fixed half of the 5.4 m wing hinge.
    for x in (-2.35,-.54,1.48,2.49):
        disc(-x+.11,0,0,.064,.22,'silver',18,.005,X)
        ring(-x+.043,0,0,.069,.05,.086,'gold',16,.003,X)
        p(x,.043,-.012,.215,.164,.135,'steel',.018,.004)
        p(x,.092,.012,.187,.062,.094,'gun',.011,.003)
        if not mobile: bolt(-x,.092,.012,.016)
    combine('HeatHinge',(0,.51,0))
    # Long rigid white ceramic reflectors on a common journal.
    for left,right in ((-2.509,-.635),(-.444,1.642)):
        x=(left+right)/2+.4335
        w=right-left
        p(x,0,.007,w,.134,.016,'nickel',.006,.002)
        p(x,0,.011,w-.024,.120,.009,'ceramic',.004,.002)
        p(x,.059,.014,w-.05,.008,.012,'edge',.002,.001)
        for s in (-1,1):
            p(x+s*(w/2-.037),0,.014,.054,.126,.011,'silver',.004,.001)
            if not mobile: bolt(-(x+s*(w/2-.037)),0,.014,.008)
        disc(-x+w/2+.018,0,0,.014,w+.036,'brass',10,.002,X)
    combine('HeatVane',(.4335,-.614,0))
    p(-.372,0,.003,.746,.877,.032,'ivory',.028,.006)
    p(-.372,0,.012,.684,.837,.028,'ceramic',.018,.004)
    for j in range(6): p(-.369,(j-2.5)*.126,.021,.582,.109,.023,'greige',.009,.003)
    p(-.38,0,.03,.375,.094,.021,'black',.009,.003)
    label('thermal',.38,0,.032,.339,.084,pi)
    for y in (-.24,.24):
        disc(0,y+.055,0,.035,.11,'steel',16,.003,Y)
        ring(0,y+.021,0,.039,.028,.042,'brass',16,.002,Y)
        p(-.682,y,.041,.067,.097,.044,'gun',.008,.002)
        bolt(.682,y,.045,.012)
    combine('HeatGate',(-2.498,0,.163))

def bank():
    # Unattended heat rejection banks. Each has a single rigid ceramic wing
    # and a separate fixed hinge. Only the serviced bank has an exposed motor.
    p(0,0,.024,5.34,.994,.047,'steel',.034,.006)
    p(0,0,.032,5.28,.905,.016,'gun',.01,.003)
    for s in (-1,1):
        p(0,.474*s,.074,5.34,.049,.067,'ivory',.012,.004)
        disc(2.62,.445*s,.066,.015,5.24,'brass',12,.003,X)
    for x,w in ((-1.555,2.06),(1.058,3.031)):
        for j in range(6):
            y=(j-2.5)*.144
            p(x,y,.072,w,.134,.042,'nickel',.008,.002)
            p(x,y,.079,w-.037,.118,.012,'ceramic',.004,.002)
    for x,w in [(-2.613,.045),(-.54,.137),(2.611,.05)]:
        p(x,0,.09,w,.9,.061,'silver',.009,.003)
        p(x,0,.094,w*.6,.81,.008,'grey',.006,.002)
        if not mobile:
            for y in (-.36,0,.36): bolt(-x,y,.095,.008)
    combine('HeatBank',(0,1.18,0))

cabinet()
frame()
bank()
save('Cooling')
