"""Plant research desk, pressurised window and three compatible line replaceable units.
The assets use the same PBR/atlas pipeline as Service.blend."""
import sys
from pathlib import Path
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).parent))
from flight_hardware import *

def cell():
    plate(0,0,.108,.330,.274,.274,'grey',.025,.006)
    for i in (-1,1):
        plate(.162*i,0,.106,.024,.285,.266,'carbon',.007,.002)
        for j in range(11):
            if mobile and j%2: continue
            plate(.174*i,0,.071-.019*j,.016,.236,.008,'steel',.003,.0015,steps=1)
        label('id0',i*.182,0,-.03,.147,.064,axis=i*X)
        # Polarity-coded keyed bayonet connectors.
        disc(i*.069,0,-.156,.044,.016,'seal',24)
        disc(i*.069,0,-.177,.032,.04,'brass',24)
        ring(i*.069,0,-.182,.029,.018,.013,'copper',28)
        plate(i*.085,.139,-.033,.132,.161,.015,'carbon',.009,.002,axis=Y)
    for z in [-.129,.076]:
        plate(0,0,z,.353,.290,.028,'black',.028,.004)
        plate(0,0,z-.008,.358,.298,.011,'silver',.026,.002)
    label('charge',0,.151,-.029,.212,.042,axis=Y)
    plate(0,0,.117,.359,.3,.042,'seal',.031,.005)
    plate(0,0,.125,.348,.293,.021,'steel',.023,.006)
    plate(0,0,.13,.325,.264,.014,'ivory',.018,.004)
    plate(0,-.016,.134,.298,.111,.014,'carbon',.023,.004)
    plate(0,-.015,.135,.206,.085,.005,'seal',.021,.001)
    grip(0,-.018,.137,.236,.012,'silver',lift=.05)
    disc(.081,-.018,.187,.017,.162,'rubber',24,.002,X)
    for j in range(11 if not mobile else 5):
        disc(.073-j*(.014 if not mobile else .032),-.018,.187,.018,.003,'black',16,.0007,X)
    label('cell',-.036,.086,.132,.178,.0445)
    label('id0',.096,.088,.132,.075,.033)
    pinset(0,0,.125,.316,.264,.006)
    plate(0,-.094,.135,.208,.039,.018,'seal',.007,.002)
    for i in range(6):
        plate(-.08+i*.032,-.094,.138,.022,.022,.005,'amber' if i<4 else 'gun',.004,.001)
    for i in (-1,1):
        plate(i*.135,-.089,.137,.026,.052,.019,'orange',.005,.002)
        bolt(i*.135,-.09,.138,.005,black=True)
    combine('CellPack',(-.56,.75,0))

def cartridge():
    # Pleated filter paper and double O-rings.
    disc(0,0,.11,.101,.247,'greige',44,.005)
    for a in range(40 if mobile else 68):
        angle=a*2*pi/(40 if mobile else 68)
        x=.102*cos(angle);y=.102*sin(angle)
        path([(x,y,-.103),(x,y,.08)],.004,'cream',6)
    for z in [-.097,.077]:
        disc(0,0,z,.118,.024,'gun',44,.004)
        ring(0,0,z+.004,.119,.098,.009,'silver',48)
    for a in range(8):
        angle=a*pi/4
        plate(.107*cos(angle),.107*sin(angle),.079,.008,.021,.186,'steel',.003,.002,angle)
    for z in [-.129,-.112]:
        ring(0,0,z,.123,.114,.009,'rubber',44,.002)
    disc(0,0,.114,.12,.034,'steel',52,.004)
    ring(0,0,.117,.116,.094,.019,'carbon',56,.002)
    ring(0,0,.119,.105,.102,.012,'sky',52,.001)
    disc(0,0,.117,.092,.019,'ivory',48,.003)
    grip(0,-.004,.119,.151,.009,'cobalt',lift=.04)
    for i in (-1,1):
        label('filter' if i>0 else 'eclss',0,i*.052,.118,.108,.027 if i>0 else .019)
    for j in range(6):
        a=pi*j/3.
        bolt(.111*cos(a),.111*sin(a),.118,.004)
    combine('AirCartridge',(-.04,.75,0))

def growtray():
    # Transparent viewing slots between coir plugs. Fine hydrophilic wicks actually reach the reservoir.
    plate(0,-.041,0,.296,.253,.038,'gun',.018,.004,axis=Y)
    plate(0,-.065,0,.299,.26,.026,'silver',.013,.003,axis=Y)
    plate(0,.02,-.093,.286,.139,.026,'grey',.012,.002)
    plate(0,-.023,.108,.288,.063,.04,'steel',.006,.002)
    for i in (-1,1):
        plate(i*.137,.003,.11,.024,.129,.22,'carbon',.008,.003)
        plate(i*.138,.008,.116,.019,.102,.014,'silver',.004,.002)
        for j in (-1,1): bolt(i*.138,j*.034,.118,.004)
        plate(i*.109,-.036,.128,.027,.039,.033,'teal',.004,.001)
    plate(0,-.028,.128,.181,.059,.021,'ivory',.006,.001)
    label('tray',0,-.026,.129,.146,.0365)
    for j in range(3):
        x=.079*(j-1)
        z=[-.026,.025,-.018][j]
        disc(x,.037,z,.038,.068,'rubber',32,.004,Y)
        disc(x,.043,z,.036,.011,'greige',32,.002,Y)
        ring(x,.05,z,.036,.028,.01,'ivory',28,.002,Y)
        disc(x,.046,z,.027,.009,'umber',24,.002,Y)
        for k in range(9 if mobile else 26):
            a=rnd.random()*2*pi
            r=rnd.random()*.022
            disc(x+cos(a)*r,.046+rnd.random()*.003,z+sin(a)*r,.004,.004,rnd.choice(['gun','umber','grey','seal']),6,.0008,Y)
        for i in (-1,1):
            cable([(x+i*.012,.045,z+.018),(x+i*.021,.048,z+.053),(x+i*.023,.022,z+.04),(x+i*.021,-.021,z+.046)],.0036,'rope',8,7)
    combine('RootCassette',(.45,.75,0))

def sprouts():
    for i in range(24):
        # A gradient follows each leaf from the fold into its curling tip.
        t=i/23.
        materials[i]=(.125+t*.44,.36+t*.425,.085+t*.126,.0,.31+.14*t)
    for j in range(3):
        x=.079*(j-1); z=[-.026,.025,-.018][j]
        stem=Vector((x,0,z))
        h=[.106,.139,.09][j]
        def centre(t): return stem+Vector((.006*sin(4*t+j),h*t,.011*(t*t-.35*t)))
        path([centre(t/10.) for t in range(11)],.0021,13,9)
        for l in range(7):
            angle=j*2.1+l*2.38
            t=.33+.099*l
            base=centre(t)
            dir=X*cos(angle)+Z*sin(angle)
            wide=Y.cross(dir)
            size=(1.04-l*.06)*rnd.uniform(.93,1.12)
            start=base+dir*.015+Y*.011
            bend=(.058+.004*l)*size
            def leaf(a,b):
                r=.019*size*max(.01,sin(pi*a))**.74*(1.+.058*cos(a*8*pi))
                curl=.048*a-.042*a*a+.007*sin(pi*a)
                ripple=.002*sin(a*15+l)*b*b + .004*b*a
                return start+dir*(bend*a)+wide*r*b+Y*(curl*size-.006*abs(b)+ripple)
            rows=6 if mobile else 11
            cols=4 if mobile else 6
            path([base,start,leaf(.25,0),leaf(.5,0),leaf(.75,0)],.0011,19,6)
            prev=[None,None]
            hue=rnd.randint(1,6)
            for i in range(rows+1):
                a=i/rows
                front=[];back=[]
                for k in range(cols+1):
                    b=(2*k-cols)/cols
                    p=leaf(a,b)
                    n=(leaf(a+.002,b)-leaf(a-.002,b)).cross(leaf(a,b+.002)-leaf(a,b-.002)).normalized()
                    color=min(23,int(hue+7*a+4*abs(b)+1.5*sin(28*a-5*abs(b)))+(4 if k==cols//2 else 0))
                    front.append(pt(p,n,color))
                    back.append(pt(p,-n,min(23,color+4)))
                if prev[0]:
                    bridge(front,prev[0],False)
                    bridge(prev[1],back,False)
                prev=[front,back]
            if not mobile:
                for b in (-1,1):
                    for a in (.22,.42,.6):
                        path([leaf(a+.145*i/3,b*.29*i)+Y*.00026 for i in range(4)],.00019,18,4)
    combine('LeafCanopy',(.45,.796,0))

def deck():
    # Desktop centre at y=-.60, z=-6.70, 184 cm wide, 70 cm deep.
    plate(0,-.656,.34,1.86,.127,.68,'grey',.032,.009)
    plate(0,-.629,.35,1.84,.068,.70,'ivory',.021,.006)
    plate(0,-.597,0,1.79,.637,.025,'rubber',.027,.005,axis=Y)
    plate(0,-.672,.352,1.806,.018,.024,'carbon',.008,.002)
    label('bio',0,-.637,.351,.282,.07)
    for i in (-1,1):
        for j in range(4):
            bolt((.292+j*.191)*i,-.637,.351,.007)
        plate(.764*i,-1.105,.226,.246,.855,.529,'ivory',.019,.006)
        plate(.764*i,-1.092,.23,.18,.716,.017,'silver',.016,.003)
        pinset(.764*i,-1.092,.232,.142,.666)
        slot(.764*i,-1.321,.238,.145,.104,'grey')
        # Sliding support rail.
        plate(.586*i,-1.09,.055,.074,.834,.125,'gun',.014,.004)
        plate(.586*i,-1.09,.068,.041,.815,.016,'carbon',.012,.003)
    plate(0,-1.108,.024,1.26,.786,.3,'panel',.035,.005)
    for i in (-1,1):
        plate(.276*i,-1.093,.047,.513,.693,.074,'greige',.023,.006)
        pinset(.276*i,-1.093,.05,.45,.628)
        slot(.276*i,-1.288,.05,.355,.173,'grey')
        grip(.276*i,-.844,.046,.287,.01,'steel')
        label('id2',.276*i,-1.026,.05,.22,.097)
    combine('LabDesk')


def greenhouse():
    x=-.45
    plate(x,-.546,-.202,.48,.075,.038,'steel',.016,.004)
    plate(x,-.345,-.218,.512,.485,.026,'carbon',.029,.005)
    plate(x,-.344,-.211,.423,.388,.014,'grey',.024,.005)
    # Reflective louvre back and shallow nutrient reservoir.
    for i in range(10):
        plate(x,-.49+.033*i,-.199,.389,.016,.035,'panel',.005,.001,steps=1)
    plate(x,-.525,.172,.403,.083,.364,'carbon',.018,.003)
    plate(x,-.556,.214,.455,.069,.064,'grey',.016,.003)
    plate(x,-.536,.189,.421,.022,.05,'silver',.009,.002)
    for i in (-1,1):
        plate(x+.174*i,-.509,.185,.041,.136,.373,'ivory',.008,.002)
        plate(x+.172*i,-.509,.19,.024,.079,.015,'steel',.005,.001)
        bolt(x+.172*i,-.499,.192,.005)
        for j in (-1,1):
            plate(x+i*.25,-.345,j*.217+.018,.029,.48,.036,'silver',.008,.002)
            plate(x+i*.25,-.345,j*.217+.022,.014,.448,.022,'carbon',.006,.001)
            for k in (-1,1): bolt(x+i*.25,-.345+k*.183,j*.217+.025,.005)
        cable([(x+i*.19,-.514,-.15),(x+i*.255,-.418,-.088),(x+i*.226,-.21,-.19),(x+i*.188,-.104,-.18)],.011,'blue' if i>0 else 'white',10,9)
    plate(x,-.089,.242,.558,.071,.478,'silver',.022,.005)
    plate(x,-.086,.251,.541,.052,.464,'ivory',.017,.003)
    plate(x,-.127,.215,.492,.022,.447,'seal',.007,.002)
    for i in (-1,1):
        label('id2' if i>0 else 'eclss',x+.179*i,-.086,.252,.129,.031)
        bolt(x+i*.25,-.09,.252)
    label('tray',x,-.086,.253,.181,.045)
    # Self-test button and sealed electrical connector to the root sensor.
    plate(x,-.447,.257,.122,.126,.039,'carbon',.022,.004)
    plate(x,-.447,.261,.108,.113,.012,'panel',.018,.002)
    pinset(x,-.447,.261,.086,.09,.005)
    disc(x,-.432,.279,.04,.026,'seal',28)
    ring(x,-.432,.289,.036,.027,.02,'silver',36)
    label('probe',x,-.483,.264,.082,.02)
    cable([(x,-.494,.241),(x,-.573,.275),(x+.186,-.545,.241),(x+.185,-.54,.185)],.009,'seal')
    # Leave the front open for inserting the test cartridge and for photography.
    combine('GrowthChamber')
    for i in range(4):
        plate(x,-.145,-.131+.084*i,.415,.026,.019,'warm' if i%2==0 else 'ice',.005,.002,axis=-Y)
    combine('GrowLights')

def panel():
    plate(.36,-.465,.157,.825,.263,.34,'carbon',.033,.009)
    plate(.36,-.466,.176,.795,.238,.048,'silver',.023,.007)
    plate(.36,-.463,.181,.762,.211,.029,'ivory',.018,.005)
    pinset(.36,-.463,.182,.709,.165)
    plate(.284,-.46,.185,.143,.184,.014,'gun',.019,.002)
    dial('water',.284,-.461,.19,.065)
    ring(.284,-.461,.195,.075,.064,.018,'steel',48,.002)
    for j in range(2):
        xx=.089+.076*j
        disc(xx,-.452,.194,.032,.029,'silver',16)
        disc(xx,-.452,.202,.026,.009,'seal',24)
        ring(xx,-.452,.212,.024,.016,.016,'nickel',24)
        end=-.252+j*.039
        disc(end,-.564,.223,.021,.039,'steel',20,.003)
        ring(end,-.564,.227,.022,.014,.019,'nickel',20)
        cable([(xx,-.452,.204),(xx,-.452,.377),(end,-.574,.354+j*.02),(end,-.564,.222)],.009,'blue' if j==0 else 'orange')
    label('inlet',.127,-.391,.184,.13,.033)
    label('outlet',.127,-.524,.184,.13,.034)
    for i in (-1,1):
        plate(.56+i*.084,-.461,.201,.022,.153,.037,'carbon',.009,.002)
    disc(.56,-.462,.193,.097,.019,'carbon',40)
    ring(.56,-.462,.202,.089,.072,.019,'yellow',48,.002)
    ring(.56,-.462,.209,.075,.062,.016,'gun',48,.002)
    label('pump',.423,-.458,.184,.173,.043,angle=pi/2)
    plate(.36,-.325,-.044,.745,.041,.185,'gun',.013,.004)
    for x in (.049,.677):
        disc(x+.032,-.321,-.071,.038,.08,'nickel',32,.003,axis=X)
        disc(x+.029,-.321,-.071,.043,.045,'carbon',32,.003,axis=X)
    combine('LabBoard')

def window():
    # The aperture remains clear of the original sliding covers and their actual travel.
    for radius,inner,z,d,c in [(1.565,1.306,.089,.131,'gun'),(1.533,1.351,.106,.039,'grey'),
                               (1.499,1.404,.128,.035,'ivory'),(1.409,1.355,.12,.038,'carbon'),
                               (1.373,1.328,.141,.065,'silver'),(1.340,1.316,.137,.064,'seal')]:
        ring(0,0,z,radius,inner,d,c,128,.006)
    for i in range(48):
        a=(i+.5)*pi/24
        bolt(1.45*cos(a),1.45*sin(a),.133,.015,black=i%3==1)
        if i%4==0:
            plate(1.381*cos(a),1.381*sin(a),.142,.051,.021,.033,'yellow',.003,.002,a)
        if i%6==0:
            for t in (-1,1):
                aa=a+t*.079
                plate(1.553*cos(aa),1.553*sin(aa),.143,.186,.086,.102,'steel',.014,.006,aa)
                bolt(1.576*cos(aa),1.576*sin(aa),.146,.017)
    for i in (-1,1):
        for k in range(2):
            radius=1.516+.03*k
            coords=[]
            for j in range(32):
                a=radians(17+j*4.7)*i
                coords.append((radius*cos(a),radius*sin(a),.151))
            path(coords,.011,'seal' if k else 'silver',10)
    combine('PortRing',(0,2.93,-.59))

def shutters():
    # Each rigid slat slides under the neighbouring slat instead of scaling along its height.
    for k in range(4):
        plate(0,0,-.011,2.857,.342,.018,'seal',.012,.004)
        plate(0,0,.0,2.855,.333,.024,'gun',.017,.003)
        for i in (-1,1):
            plate(i*.696,.007,.009,1.34,.259,.012,'grey',.018,.004)
            plate(i*.696,.006,.015,1.293,.214,.014,'steel',.013,.004)
            for t in (-1,1):
                plate(i*.696,.006+t*.051,.021,1.257,.017,.026,'grey',.006,.002)
            pinset(i*.696,0,.014,1.305,.232,.007)
        plate(0,.0,.021,.095,.324,.019,'carbon',.009,.003)
        bolt(0,.101,.021,.011)
        bolt(0,-.101,.021,.011)
        if k==0:
            plate(0,-.12,.021,2.72,.031,.018,'yellow',.005,.002)
            plate(0,.013,.034,.555,.163,.017,'seal',.013,.002)
            label('window',0,.013,.035,.541,.136)
        elif k==1:
            plate(0,0,.028,.374,.071,.024,'carbon',.009,.002)
            label('warn',0,.0,.029,.342,.059)
        combine('Slat'+str(k),(0,3.1+k*.34,-.598))

cell()
cartridge()
growtray()
sprouts()
deck()
greenhouse()
panel()
window()
shutters()
save('LifeScience')

