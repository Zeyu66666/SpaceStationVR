"""SpaceStationVR maintenance racks. Authored to the live XRI socket coordinates."""
import sys
from pathlib import Path
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).parent))
from flight_hardware import *

def face(x,y,w,h,c='ivory',d=.0,rr=.021):
    plate(x,y,d-.012,w+.005,h+.005,.035,'seal',rr+.002,.002)
    plate(x,y,d,w,h,.032,c,rr,.005)
    pinset(x,y,d,w-.051,h-.052,.007)

def connector(x,y,z,r=.032,trim='gun'):
    disc(x,y,z+.005,r*1.21,.021,'seal',28,.002)
    disc(x,y,z+.013,r*1.08,.015,'silver',8,.001,offset=.3927)
    disc(x,y,z+.034,r,.024,trim,24,.003)
    for j in range(3):
        ring(x,y,z+.019+j*.006,r+.002,r-.003,.003,'steel',32,.0009)
    disc(x,y,z+.049,r*.78,.02,'black',24,.003)
    ring(x,y,z+.05,r*.74,r*.58,.009,'silver',24)
    disc(x,y,z+.062,r*.56,.018,'rubber',20,.002)

def snake(x1,x2,y1,y2,z,insulation,r=.014,lean=0):
    connector(x1,y1,z,r*2.2,'steel')
    connector(x2,y2,z,r*2.2,'steel')
    mx=(x1+x2)*.5+lean
    my=(y1+y2)*.5
    cable([(x1,y1,z+.05),(x1,y1,z+.17),(mx,y1-.036,z+.103),(mx,my,z+.103),
           (mx,y2+.036,z+.103),(x2,y2,z+.17),(x2,y2,z+.05)],r,insulation,12,11)
    for i in range(3):
        disc(mx,my+.012*(i-1),z+.103,r+.0017,.006,'linen' if i==1 else 'black',16,.0008,Y)

def gauge(x,y,z,key):
    disc(x,y,z+.012,.089,.037,'rubber',56,.005)
    ring(x,y,z+.022,.085,.066,.022,'steel',60,.002)
    ring(x,y,z+.028,.080,.066,.024,'carbon',60,.003)
    ring(x,y,z+.0285,.077,.072,.006,'silver',60,.001)
    dial(key,x,y,z+.023,.0685)
    # Gauge centre is a moving part attached in Unity.
    for a in [pi*.25+i*pi*.5 for i in range(4)]:
        bolt(x+.078*cos(a),y+.078*sin(a),z+.028,.0033,black=True)

def switch(x,y,z,key):
    disc(x,y,z+.011,.111,.029,'seal',48,.004)
    disc(x,y,z+.02,.104,.021,'silver',48,.004)
    ring(x,y,z+.031,.101,.075,.016,'yellow',48,.002)
    for j in range(16):
        a=j*pi/8
        plate(x+.088*cos(a),y+.088*sin(a),z+.0315,.021,.013,.002,'carbon',.001,.0008,a+.25,steps=1)
    ring(x,y,z+.04,.082,.068,.022,'carbon',48,.002)
    ring(x,y,z+.042,.072,.066,.011,'silver',56,.0015)
    disc(x,y,z+.039,.066,.045,'darkred',44,.004)
    label(key,x,y+.15,z+.004,.23,.057)
    for s in (-1,1):
        for t in (-1,1): bolt(x+s*.093,y+t*.093,z,.0065)

def stowage(life):
    for i,s in enumerate((-1,1)):
        x=s*.376
        face(x,-1.091,.739,.714,'greige',-.014)
        plate(x,-.858,-.003,.654,.152,.023,'ivory',.02,.004)
        plate(x,-.861,.003,.39,.113,.016,'rubber',.038,.003)
        plate(x,-.869,.004,.33,.084,.012,'carbon',.031,.004)
        grip(x,-.864,.005,.317,.014,'nickel')
        for k in (-1,1):
            disc(x+k*.256,-.862,.002,.038,.015,'gun',24)
            ring(x+k*.256,-.862,.013,.035,.021,.012,'silver',28)
            plate(x+k*.256,-.862,.019,.015,.056,.02,'steel',.005,.002)
        slot(x,-1.292,-.01,.658,.15,'grey')
        label('rack'+str(i+1+life*2),x-.08,-1.075,-.012,.42,.105)
        label('id'+str(life),x+.238,-1.075,-.012,.135,.059)
        for j in (-1,1):
            plate(x+j*.263,-1.438,-.002,.161,.045,.021,'gun',.006,.002)
            for k in (-1,1): bolt(x+j*.263+k*.058,-1.438,-.001,.006)
    if life:
        plate(.55,-.87,.012,.125,.186,.05,'steel',.009,.003)
        pinset(.55,-.87,.014,.094,.14,.005)
        plate(.55,-.865,.023,.068,.11,.02,'seal',.023,.002)
        ring(.55,-.865,.04,.029,.018,.026,'silver',22)

def chassis(life):
    s=1 if life else -1
    color='sky' if life else 'orange'
    plate(0,-.455,-.30,1.65,2.15,.29,'gun',.041,.008)
    for t in (-1,1):
        x=t*.791
        plate(x,-.46,.014,.085,2.159,.436,'silver',.02,.007)
        plate(x,-.46,.021,.047,2.119,.04,'gun',.009,.004)
        plate(x,-.46,.023,.019,2.093,.014,'seal',.008,.002)
        for j in range(15):
            if mobile and j%2: continue
            bolt(x,-1.428+j*.14,.026,.008)
        # Recessed mounting tracks, visible in the axial view down the cabin.
        for k in range(4):
            y=.329-k*.493
            plate(t*.839,y,-.192,.375,.482,.016,'grey',.012,.002,axis=X*t)
            for v in (-1,1):
                plate(t*.846,y+v*.2,-.192,.275,.025,.014,'silver',.005,.002,axis=X*t)
                for w in (-1,1): bolt(t*.846,y+v*.2,-.192+w*.114,.006,X*t)
            if k in (0,2):
                label('air' if life else 'power',t*.846,y+.096,-.19,.286,.0715,axis=X*t)
            if k==1:
                label('id'+str(life),t*.846,y-.1,-.19,.17,.074,axis=X*t)
            for i in range(4):
                plate(t*.844,y-.018*i,-.178,.224,.01,.012,'seal',.004,.001,axis=X*t)
    plate(0,-.46,-.057,1.55,2.12,.05,'carbon',.012,.003)
    plate(0,.551,-.013,1.49,.135,.096,'gun',.019,.004)
    plate(0,.494,-.007,1.298,.045,.018,'seal',.013,.003)
    for i in range(4):
        x=-.538+i*.359
        slot(x,.564,.001,.306,.055,'steel')
        for k in (-1,1): bolt(x+k*.167,.563,.001)
    for i in (-1,1):
        x=i*.687
        plate(x,.492,.009,.081,.049,.07,color,.005,.002)
    face(-s*.307,.17,.861,.547,'panel',.018)
    face(s*.449,.17,.618,.546,'ivory',.004)
    label('air' if life else 'power',s*.454,.261,.006,.493,.123)
    grip(s*.43,.384,.005,.5,.014,'cobalt')
    for j in (-1,1):
        plate(j*.746,-.4,.002,.017,1.98,.007,'steel',.006,.002)
    # Deeper service cavity behind each equipment module.
    plate(0,-.399,-.278,1.54,.628,.14,'seal',.011,.002)
    stowage(life)

def power():
    # Split battery loading bay and isolated DC breakers.
    face(-.638,-.399,.22,.569,'panel')
    face(.369,-.399,.754,.569,'ivory')
    plate(-.25,-.405,-.036,.52,.50,.057,'black',.024,.003)
    for i in (-1,1):
        plate(-.25+i*.23,-.4,.011,.046,.564,.273,'steel',.01,.003)
        plate(-.25+i*.23,-.4,.014,.018,.329,.028,'gun',.006,.003)
        for j in (-1,1):
            bolt(-.25+i*.23,-.4+j*.223,.012,.01)
            plate(-.25+i*.178,-.4+j*.138,-.013,.044,.042,.226,'black',.003,.001)
            plate(-.25+i*.165,-.4+j*.128,-.005,.029,.029,.209,'silver',.004,.001)
        plate(-.25,-.4+i*.242,.004,.428,.094,.248,'carbon',.012,.002)
        plate(-.25,-.4+i*.185,.007,.415,.041,.241,'seal',.005,.002)
        for j in (-1,1):
            bolt(-.25+j*.173,-.4+i*.242,.006,.008)
        disc(-.25+i*.077,-.4,-.026,.06,.034,'steel',40)
        ring(-.25+i*.077,-.4,-.005,.049,.022,.035,'brass',36)
        disc(-.25+i*.077,-.4,-.006,.02,.056,'copper',24)
    label('cell',-.25,-.156,.005,.242,.06)
    label('slot',-.25,-.643,.006,.214,.037)
    # Protective interlock lever has a matching moving grip on the XRI pivot.
    plate(-.666,-.126,.038,.148,.262,.08,'carbon',.02,.003)
    plate(-.666,-.127,.045,.101,.18,.022,'seal',.027,.004)
    ring(-.666,-.12,.074,.047,.024,.043,'silver',36)
    # Captive pivot. The grip rotates around the transverse axle, never through the escutcheon.
    disc(-.666,-.12,.096,.0235,.059,'steel',40,.002)
    for sign in (-1,1):
        plate(-.666+.035*sign,-.12,.129,.018,.062,.071,'gun',.008,.003)
    disc(-.615,-.12,.125,.016,.102,'nickel',28,.003,X)
    disc(-.612,-.12,.125,.009,.005,'carbon',6,.0005,X)
    label('on',-.666,-.014,.04,.112,.019)
    label('off',-.666,-.232,.04,.112,.019)
    label('id0',-.637,-.372,.002,.159,.07)
    slot(-.637,-.554,.003,.148,.143,'gun')
    gauge(.176,-.242,.004,'volts')
    gauge(.407,-.242,.004,'amps')
    switch(.38,-.517,.004,'close')
    label('caution',.142,-.427,.003,.191,.032)
    slot(.14,-.545,.002,.186,.13,'grey')
    for i in range(2):
        x=.565+i*.095
        snake(x,x,-.2,-.576,.004,'orange' if not i else 'seal',.014,.015)
    for j in range(4):
        x=-.551+j*.108
        plate(x,.042,.018,.098,.163,.038,'gun',.012,.002)
        plate(x,.078,.029,.079,.091,.025,'black',.01,.002)
        # Swing clearance for the four identical moving contactors.
        disc(x,-.013,.022,.012,.011,'black',16)
    label('main',-.440,.162,.006,.24,.058)
    label('id0',-.224,.162,.006,.124,.054)

def air():
    face(-.382,-.403,.73,.575,'ivory')
    face(.382,-.403,.719,.575,'panel')
    x,y=.25,-.4
    disc(x,y,.025,.22,.078,'gun',60)
    ring(x,y,.039,.207,.147,.031,'nickel',64,.005)
    ring(x,y,.042,.196,.167,.017,'carbon',60,.003)
    for i in range(12):
        a=i*pi/6
        bolt(x+.18*cos(a),y+.18*sin(a),.044,.009)
    ring(x,y,.02,.157,.138,.015,'seal',60)
    disc(x,y,.022,.13,.03,'ink',48)
    ring(x,y,.036,.112,.079,.02,'black',48)
    for j in range(8):
        a=pi*j/4
        plate(x+.114*cos(a),y+.114*sin(a),.078,.03,.024,.058,'gun',.003,.002,a)
    label('filter',x,-.159,.006,.241,.06)
    label('eclss',x,-.653,.004,.212,.036)
    plate(.532,-.399,.01,.059,.51,.023,'carbon',.016,.004)
    for t in (-1,1):
        snake(.64,.64,-.44+t*.168,-.44+t*.035,.012,'blue' if t<0 else 'white',.012,.01)
    label('id1',.631,-.207,.002,.135,.059)
    switch(-.225,-.53,.004,'lock')
    gauge(-.239,-.254,.004,'litre')
    # Band scales for the moving flow indicator.
    plate(-.027,-.426,.025,.112,.325,.044,'steel',.013,.003)
    plate(-.027,-.426,.029,.083,.294,.023,'seal',.011,.002)
    plate(-.027,-.224,.029,.16,.046,.06,'silver',.005,.001)
    label('flow',-.027,-.224,.032,.144,.036)
    for j in range(17):
        yy=-.516+j*.011
        plate(-.051,yy,.032,.023 if j%4==0 else .012,.002,.004,'white',.0003,.0001,steps=1)
    plate(-.576,-.402,.012,.302,.558,.046,'blank',.018,.003)
    pinset(-.576,-.402,.013,.266,.502)
    for j in range(3):
        slot(-.576,-.232-.14*j,.018,.246,.113,'steel')
    label('vent',-.576,-.617,.014,.223,.038)
    # Air outlet shoulder, louvres, quick-release fasteners.
    disc(.515,.045,.018,.151,.044,'seal',48)
    ring(.515,.045,.034,.148,.128,.03,'steel',52)
    for j in range(8):
        a=j*pi/4
        bolt(.515+.138*cos(a),.045+.138*sin(a),.035,.005)
    slot(.235,.049,.011,.149,.194,'gun')
    label('vent',.235,.179,.009,.138,.024)


def interactive():
    disc(0,0,.027,.064,.029,'darkred',48,.006)
    disc(0,0,.032,.061,.022,'red',48,.005)
    ring(0,0,.0328,.051,.049,.002,'cream',48,.0005)
    # White standard standby symbol.
    pts=[]
    for j in range(41):
        a=radians(126+288*j/40)
        pts.append((.025*cos(a),.025*sin(a),.0326))
    path(pts,.0027,'white',8)
    plate(0,.024,.035,.006,.03,.004,'white',.0029,.001)
    combine('Ignition',(-.84,-.517,.045))
    # Moving instrument needle, pivot at zero.
    plate(.028,0,.001,.063,.0039,.002,'darkred',.0012,.0004)
    plate(-.009,0,.001,.022,.006,.002,'carbon',.002,.0005)
    disc(0,0,.002,.009,.006,'seal',24)
    disc(0,0,.003,.004,.003,'nickel',16)
    combine('Index',(-1.044,-.242,.028),False)
    disc(0,0,0,.038,.033,'gun',28)
    plate(0,-.09,0,.036,.184,.027,'steel',.009,.004)
    plate(0,-.084,.004,.016,.122,.006,'carbon',.005,.001)
    plate(0,-.178,.028,.144,.05,.056,'rubber',.017,.007)
    plate(0,-.178,.031,.133,.045,.056,'orange',.013,.006)
    for j in (-1,1):
        for i in range(3):
            plate(j*(.035+i*.01),-.178,.033,.003,.031,.008,'black',.001,.0008)
    bolt(0,0,.003,.013)
    combine('Breaker',(-1.89,-.12,.124))
    ring(0,0,.026,.171,.146,.106,'gun',56,.006)
    ring(0,0,.029,.169,.157,.014,'silver',56,.002)
    for j in range(16):
        a=j*pi/8
        plate(.16*cos(a),.16*sin(a),.036,.038,.022,.048,'carbon',.006,.002,a)
    plate(0,.16,.038,.015,.046,.012,'yellow',.003,.002)
    combine('CamLock',(1.47,-.4,.076))
    plate(0,0,.015,.033,.091,.031,'orange',.011,.004)
    for j in range(5): plate(0,-.034+.009*j,.018,.027,.003,.004,'black',.001,.0004)
    bolt(0,.022,.016,.008)
    combine('LockTab',(1.77,-.89,.062))
    disc(0,0,.012,.027,.025,'orange',32,.004)
    ring(0,0,.013,.023,.021,.006,'black',28)
    disc(0,0,.013,.013,.016,'silver',20)
    combine('Probe',(0,.04,.08))

def flight():
    face(0,.0,1.505,1.06,'grey',-.104)
    plate(0,0,-.006,1.195,.666,.163,'rubber',.032,.008)
    plate(0,0,-.003,1.169,.636,.125,'carbon',.03,.006)
    plate(0,0,-.002,1.1,.56,.096,'seal',.021,.003)
    pinset(0,0,-.003,1.132,.582,.009)
    label('flight',0,.422,-.101,.506,.126)
    for s in (-1,1):
        x=s*.68
        slot(x,.14,-.092,.092,.29,'gun')
        slot(x,-.154,-.092,.092,.207,'gun')
        grip(x,0,-.086,.65,.014,'cobalt',pi/2,.094)
        label('id3',s*.53,.413,-.099,.173,.075)
        slot(s*.427,-.429,-.091,.384,.087,'gun')
        for i in range(3):
            x=s*(.077+i*.052)
            disc(x,-.418,-.097,.017,.018,'black',24)
            disc(x,-.418,-.091,.011,.014,'mint' if i==1 else 'black',16)
    # Flush lower service doors below the existing desk shelf.
    for s in (-1,1):
        x=s*.385
        face(x,-1.053,.758,.826,'grey',-.114)
        plate(x,-1.04,-.102,.686,.74,.018,'panel',.025,.004)
        pinset(x,-1.04,-.101,.618,.668,.008)
        slot(x,-1.224,-.095,.524,.171,'gun')
        grip(x,-.83,-.099,.25,.012,'nickel')
    combine('FlightCabinet',(0,2.,0.))

for i in (0,1):
    chassis(i)
    combine('AirShell' if i else 'PowerShell',((2*i-1)*1.22,0,0))
    if i: air()
    else: power()
    combine('AirFace' if i else 'PowerFace',((2*i-1)*1.22,0,0))
# X is the captive hinge. The recessed ivory witness remains visible at either stop.
plate(0,0,.016,.056,.063,.025,'steel',.007,.002)
plate(0,.016,.018,.035,.005,.0025,'mint',.002,.0006)
plate(0,-.017,.018,.032,.004,.0025,'black',.001,.0005)
disc(.034,0,0,.006,.068,'nickel',16,.001,X)
combine('PowerRocker',(-1.771,.084,.042))
interactive()
flight()
save("Service")

