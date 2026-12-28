"""Habitation equipment. +Z points toward the passage, all components in metres."""
from pathlib import Path
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).parent))
import flight_hardware as f
from flight_hardware import *
from math import exp
atlas.clear()
atlas.update(json.loads((here/'CrewPlates.json').read_text('utf8')))
materials.update({
    'nomex':(.83,.822,.75,.005,.157),'linen2':(.70,.75,.755,.005,.116),
    'web':(.18,.24,.31,.001,.115),'indigo':(.25,.36,.49,.005,.175),
    'trim':(.84,.86,.855,.16,.40),'ochre':(.90,.45,.18,.013,.15)
})

def sticker(key,x,y,z,w,h,slant=0):
    plate(x,y,z,w+.005,h+.005,.0018,'gun',.002,.0004,slant,steps=1)
    label(key,x,y,z+.0004,w,h,slant)

def light(x,y,z,w,h='warm'):
    plate(x,y,z,w,.034,.018,'gun',.008,.003)
    plate(x,y,z+.002,w-.018,.021,.008,'seal',.006,.002)
    plate(x,y,z+.004,w-.028,.014,.009,h,.005,.002)

def hinge(x,y,z,h=.12):
    plate(x,y,z,.055,h,.016,'steel',.006,.002)
    for side in (-1,1):
        disc(x,y+side*h*.356+h*.114,z,.010,h*.228,'silver',14,.001,Y)
        if not mobile: bolt(x+side*.016,y+side*h*.31,z,.005)
    disc(x,y+h*.216,z,.0115,h*.433,'gun',14,.002,Y)

def screen(k,x,y,z,w):
    h=w*.425
    plate(x,y,z,w+.042,h+.043,.024,'rubber',.016,.003)
    plate(x,y,z+.002,w+.028,h+.028,.016,'silver',.014,.002)
    plate(x,y,z+.005,w+.022,h+.023,.009,'seal',.011,.002)
    label(k,x,y,z+.0055,w,h)
    light(x,y-h/2-.032,z-.003,w*.53,'cyan' if k!='temp' else 'amber')

def panel(x,y,z,w,h,c='ivory',pins=True):
    plate(x,y,z-.008,w,h,.062,'rubber',.018,.006)
    plate(x,y,z,w-.012,h-.012,.014,c,.016,.003)
    if pins: pinset(x,y,z,w-.054,h-.054,.006)

def galley():
    # x in [-.61,.61], y in [-1.04,.99], world door plane x=-1.18.
    plate(0,-.045,-.008,1.254,2.037,.398,'carbon',.05,.012)
    panel(0,.867,.128,1.236,.216,'greige')
    light(0,.784,.136,.962)
    sticker('galley',-.24,.883,.133,.38,.095)
    slot(.279,.885,.134,.392,.086,'grey')
    for s in [-1,1]:
        x=s*.596
        plate(x,-.142,.053,.048,1.769,.123,'steel',.011,.005)
        if not mobile:
            for n in range(10):bolt(x,-.949+n*.17,.054,.0065)
    # Cabinet side walls, corners, fan slots and plated socket manifolds.
    for s in [-1,1]:
        x=s*.284
        plate(x,.368,.128,.563,.762,.236,'panel',.027,.007)
        panel(x,.367,.156,.564,.753)
        panel(x,-.736,.067,.558,.564,'linen')
        slot(x,-.876,.071,.424,.139,'steel')
        grip(x,-.553,.07,.312,.012,'nickel')
        sticker('kit'+str(8 if s<0 else 9),x,-.693,.072,.16,.048)
        panel(x,-.218,.019,.564,.371,'greige')
        path([(s*.537,-.071,.014),(s*.537,-.325,.014),(s*.508,-.355,.014),(s*.10,-.355,.014)],.009,'steel')
    sticker('water',-.281,.674,.159,.31,.077)
    sticker('heater',.282,.674,.159,.31,.077)
    screen('dose',-.383,.515,.172,.245)
    screen('temp',.153,.508,.17,.174)
    sticker('how',.285,-.111,.024,.413,.178)
    # Two insulated drinking water outlets with hose quick-releases.
    plate(-.284,.218,.158,.487,.35,.021,'gun',.029,.005)
    plate(-.284,.218,.162,.467,.332,.018,'blank',.024,.004)
    plate(-.284,.218,.165,.435,.301,.014,'seal',.03,.006)
    for i,side in enumerate([-1,1]):
        x=-.284+.102*side
        for z,r,t,c in [(.176,.056,.022,'rubber'),(.192,.047,.018,'nickel'),
                (.202,.04,.013,['cobalt','red'][i]),(.239,.035,.037,'steel')]:
            disc(x,.283,z,r,t,c,24,.003)
        for y,r,t,c in [(.282,.022,.056,'nickel'),(.249,.033,.02,'carbon'),
                       (.229,.032,.017,['blue','red'][i]),(.212,.022,.022,'brass'),
                       (.191,.013,.039,'silver')]:
            disc(x,y,.215,r,t,c,24,.002,Y)
        sticker(['cold','warm'][i],x,.36,.193,.166,.029)
        if not mobile:
            for n in range(4):
                ring(x,.214+.006*n,.215,.028,.019,.002,'silver',18,.0007,Y)
    for i,c in enumerate(['cobalt','red']):
        x=-.189+.087*i
        disc(x,.511,.177,.036,.022,'gun',20,.003)
        disc(x,.511,.188,.031,.024,c,20,.003)
        ring(x,.511,.188,.029,.025,.006,'silver',24,.001)
        disc(x,.511,.189,.009,.009,'amber' if i else 'ice',16,.001)
    plate(-.284,.092,.263,.433,.041,.097,'silver',.009,.002)
    for i in range(7):
        plate(-.284+(i-3)*.048,.114,.221,.036,.037,.007,'seal',.006,.001,axis=Y)
    for x,clr in [(-.401,'cobalt'),(-.313,'red'),(-.197,'grey')]:
        disc(x,-.124,.033,.028,.02,'seal',16,.002)
        ring(x,-.124,.055,.023,.011,.034,'brass',16,.001)
        cable([(x,-.124,.051),(x,-.124,.157),(x+.044,-.28,.154),(x+.039,-.32,.034)],.014,clr)
        disc(x+.039,-.32,.046,.023,.023,'gun',16,.003)
    sticker('valve',-.292,-.063,.024,.164,.029)
    # Food warmer door, layered smoked window, interlocking dogs and vent trim.
    slot(.39,.517,.161,.211,.116,'grey')
    plate(.279,.232,.18,.492,.378,.031,'carbon',.032,.008)
    plate(.279,.232,.196,.47,.361,.027,'steel',.025,.007)
    plate(.279,.232,.20,.439,.329,.024,'greige',.021,.004)
    plate(.263,.232,.202,.326,.223,.014,'rubber',.023,.004)
    plate(.263,.232,.204,.295,.193,.018,'ink',.024,.003)
    for n in range(3):
        yy=.171+.058*n
        plate(.263,yy,.206,.244,.041,.012,'umber',.011,.003)
        plate(.263,yy-.013,.208,.241,.006,.008,'amber',.002,.001)
        pinset(.262,yy,.207,.214,.015,.004,True)
    for x in [.15,.223,.303,.375]:
        plate(x,.232,.21,.004,.174,.005,'gun',.001,.0004,steps=1)
    for y in [.133,.331]:hinge(.058,y,.211,.118)
    grip(.462,.23,.212,.188,.015,'black',pi*.5,.06)
    sticker('isolate',.262,.374,.203,.225,.034)
    sticker('latch',.269,.086,.203,.188,.031)
    # Tethered meal shelf and elastic retaining loops. Leave Dawn's existing food packs in place.
    plate(0,-.415,.485,1.166,.058,.56,'steel',.026,.007)
    plate(0,-.415,.493,1.153,.045,.028,'ivory',.019,.004)
    plate(0,-.374,.252,1.123,.405,.018,'linen',.03,.005,axis=Y)
    grip(0,-.413,.495,.82,.013,'blue',0,.05)
    for i in range(3):
        x=.029+(i-1)*.256
        plate(x,-.367,.235,.221,.188,.009,'rubber',.023,.003,axis=Y)
        plate(x,-.359,.235,.208,.174,.011,'panel',.022,.002,axis=Y)
        for s in [-1,1]:
            x1=x+s*.095
            path([(x1,-.358,.16),(x1,-.331,.165),(x1,-.33,.305),(x1,-.358,.312)],.005,'blue')
    for s in [-1,1]:
        x=s*.478
        path([(x,-.748,.073),(x,-.72,.113),(x,-.465,.412),(x,-.436,.415)],.012,'nickel')
        for y,z in [(-.746,.086),(-.46,.413)]:
            disc(x+.031,y,z,.026,.062,'gun',18,.003,X)
    combine('MessRack',(0,0,0))

def quilt(x,y,z,w,h,depth,c='nomex',nx=26,ny=22,style=0):
    # Wrinkles narrow towards the edges. Stitch channels and strap compression use
    # real height and computed normals, including in the mobile mesh.
    phase=rnd.uniform(.7,4.7)
    def bulge(u,v):
        a=1-u*u;b=1-v*v
        p=max(0,a*b)
        ripple=.022*(sin(14*u+4*v+phase)*sin(8*v+2*u)+.6*sin(27*v+phase+3*u))
        volume=(1-pow(abs(u),6))*(1-pow(abs(v),6))
        if style==0:
            track=exp(-((abs(u)-.58)*14)**2)*.19
            wrinkle=.07*cos(27*u+5*v+phase)*abs(v)**4+.07*cos(21*v+7*u)*abs(u)**4
        elif style==1:
            track=.295*exp(-((v+.09)*8)**2)
            wrinkle=.12*sin(18*u+2*v)*abs(v)**3
        else:
            track=0
            wrinkle=.05*cos(8*v+phase)
        return depth*(.44*volume**.24+.56*p**.62+wrinkle+ripple-track)
    def surface(u,v):
        return Vector((x+w*.5*u*(1+.024*(1-v*v)*sin(7*v+phase)),
                       y+h*.5*v*(1+.022*(1-u*u)*sin(6*u+phase)),z+bulge(u,v)))
    if mobile: nx=max(6,nx//2);ny=max(6,ny//2)
    grid=[[surface(2*i/nx-1,2*j/ny-1) for i in range(nx+1)] for j in range(ny+1)]
    prev=None
    for j in range(ny+1):
        row=[]
        for i in range(nx+1):
            dx=grid[j][min(i+1,nx)]-grid[j][max(i-1,0)]
            dy=grid[min(j+1,ny)][i]-grid[max(j-1,0)][i]
            row.append(pt(grid[j][i],dx.cross(dy),c))
        if prev: bridge(prev,row,False)
        prev=row
    border=grid[0][:-1]+[g[-1] for g in grid[:-1]]+grid[-1][:0:-1]+[g[0] for g in grid[:0:-1]]
    path(border,.004 if w<.5 else .006,'rope' if c=='nomex' else 'fabric',6,True)
    return surface

def ctb(index):
    # Zip case, nylon piping, tension webbing and recessed latch plates.
    cloth=['nomex','indigo','linen2'][index]
    plate(0,0,-.01,.391,.326,.259,cloth,.052,.024)
    p=quilt(0,0,-.012,.372,.30,.047,cloth,26,16)
    for s in (-1,1):
        x=s*.11
        for k in (-1,0,1):
            if mobile and k!=0:continue
            u=s*.58+k*.073
            path([p(u,2*j/12-1)+Z*.004 for j in range(13)],.005 if k else .012,'web',6)
        for j in (-1,1):
            plate(x,j*.15,.018,.036,.027,.063,'web',.003,.001)
            plate(x,j*.162,-.064,.036,.008,.178,'web',.003,.001)
        plate(x,.074,.032,.044,.045,.021,'gun',.007,.002)
        plate(x,.074,.035,.029,.024,.01,'rubber',.003,.001)
        plate(x,.074,.036,.028,.009,.005,'steel',.002,.001)
    plate(0,.039,.042,.163,.083,.019,'linen',.005,.002,-.033)
    label('kit'+str(index),0,.039,.043,.153,.052,-.033)
    cable([(-.075,-.075,.023),(-.072,-.057,.083),(.062,-.082,.08),(.071,-.078,.022)],.009,'web',8,10)
    for s in (-1,1):
        plate(s*.069,-.078,.031,.034,.036,.016,'web',.006,.002)
        plate(s*.068,-.077,.034,.029,.007,.008,'ochre',.002,.001)
    combine('CargoBag'+str(index),(-.47+index*.47,-1.58,0))

def stores():
    # Top row has a preserved powered driver and kit at x=-.46,0.
    plate(0,-.452,-.23,1.657,2.123,.264,'gun',.041,.009)
    panel(0,.53,.011,1.61,.168,'trim')
    sticker('stow',-.413,.017+.51,.018,.38,.093)
    slot(.221,.534,.013,.356,.081)
    light(.607,.512,.019,.18,'cyan')
    for s in [-1,1]:
        x=s*.766
        plate(x,-.516,.015,.069,2.044,.334,'panel',.013,.004)
        plate(x,-.53,.018,.031,1.956,.011,'rubber',.006,.002)
        for j in range(9 if not mobile else 4):bolt(x,-1.419+j*(.22 if not mobile else .53),.019,.008)
        cable([(x,.269,.011),(x,.29,.105),(.712*s,.269,.081),(.716*s,.182,-.163)],.013,'blue')
        for j in (-1,1):
            bolt(x,.29+j*.042,.018)
    grip(0,.377,-.008,1.325,.016,'cobalt',0,.067)
    light(0,.415,-.024,1.18,'warm')
    for i,y in enumerate([-.206,-.716,-1.31]):
        panel(0,y+.237,-.222,1.471,.466,'fabric',False)
        plate(0,y,.026,1.492,.047,.39,'steel',.009,.003)
        plate(0,y,.034,1.471,.031,.011,'carbon',.007,.002)
        for j in range(3):
            x=(j-1)*.46
            plate(x,y+.024,-.118,.42,.276,.013,'seal',.016,.002,axis=Y)
            for s in (-1,1):
                plate(x+s*.182,y+.047,.018,.038,.056,.017,'grey',.005,.002)
                bolt(x+s*.182,y+.042,.018,.005)
            label('kit'+str(i*3+j),x,y,.035,.084,.024)
        if i==0: continue
        for x in (-.735,.735):
            disc(x,y+.203,.025,.029,.032,'black',16,.002)
            bolt(x,y+.203,.025,.009)
    combine('StowRack',(1.72,0,0))
    for j in range(3):ctb(j)

def berth():
    # The Dawn animated bag still occupies the open centre. Side panels have
    # deliberate asymmetry, cloth ties, reading light, watch shelf and personal photograph.
    plate(0,.91,.032,1.28,.203,.20,'gun',.021,.007)
    panel(0,.91,.054,1.262,.197,'ivory')
    light(0,.836,.059,.665)
    sticker('sleep',-.216,.93,.06,.34,.085)
    slot(.326,.918,.059,.332,.073)
    plate(0,-.104,-.585,1.24,1.91,.118,'grey',.022,.008)
    for i in range(4):
        quilt(0,-.792+i*.44,-.561,1.186,.425,.031,'nomex',18,9,1)
    for j in [-1,1]:
        x=j*.611
        plate(x,-.119,-.017,.084,1.905,.599,'panel',.016,.004)
        plate(x,-.107,.006,.055,1.831,.041,'ivory',.008,.003)
        for i in range(6 if not mobile else 3):
            bolt(x,-.945+i*(.32 if not mobile else .67),.006,.006)
        grip(x,-.092,.015,.544,.011,'blue',pi/2)
    plate(-.454,-.118,.01,.305,1.804,.07,'carbon',.026,.008)
    panel(-.455,-.113,.021,.291,1.774,'greige')
    screen('clock',-.452,.572,.033,.183)
    sticker('rest',-.451,.372,.028,.237,.108)
    for i in range(3):
        y=-.764+i*.302
        plate(-.45,y,.044,.246,.27,.036,'indigo',.016,.005)
        quilt(-.45,y,.047,.23,.238,.042,'indigo',13,13,1)
        plate(-.454,y-.016,.087,.24,.025,.016,'web',.006,.001)
        label('kit'+str(i+7),-.476,y-.016,.088,.071,.022)
    sticker('postcard',-.46,.158,.035,.211,.13,radians(6))
    for x,y in [(-.537,.211),(-.381,.107)]:
        plate(x,y,.04,.08,.019,.004,'rope',.002,.001,-.21)
    slot(-.451,-.012,.034,.185,.10)
    plate(.467,.716,-.12,.211,.12,.262,'panel',.017,.006)
    light(.467,.715,-.113,.17)
    for i in range(3):
        x=.327+i*.083
        path([(x,.676,-.387),(x+.032,.675,-.28),(x+.03,.65,-.24)],.011,'rope',8)
    combine('CrewBunk',(-1.48,0,0))

def closedDoor():
    plate(0,-.071,-.012,1.28,2.098,.572,'gun',.036,.011)
    for side in (-1,1):
        x=side*.607
        plate(x,-.076,.004,.048,2.08,.075,'steel',.011,.003)
        plate(x,-.076,.006,.018,2.02,.032,'black',.004,.002)
        for i in range(6 if not mobile else 3):bolt(x,-1.048+i*(.38 if not mobile else .91),.006,.006)
    panel(0,.897,.036,1.238,.226,'trim')
    light(.329,.907,.05,.266,'cyan')
    panel(0,-.123,.025,1.152,1.784,'ivory')
    panel(0,-.097,.044,.973,1.372,'panel',False)
    for i in range(3):
        y=-.53+i*.432
        quilt(0,y,.046,.889,.421,.038,'nomex',27,14,1)
        for s in [-1,1]:
            x=s*.391
            plate(x,y,.077,.038,.425,.03,'rope',.006,.002)
            for h in [-.172,.177]:
                plate(x,y+h,.084,.049,.037,.018,'greige',.006,.002)
                bolt(x,y+h,.085,.007)
    grip(.521,-.119,.041,.548,.014,'blue',pi*.5,.054)
    for j in [-.79,.54]:hinge(-.553,j,.038,.175)
    slot(-.161,-.887,.031,.535,.119,'grey')
    sticker('latch',.352,-.895,.032,.175,.03)
    sticker('kit9',-.227,.698,.035,.241,.08)
    combine('CabinDoor',(-2.86,0,0))

def doorDetails(index):
    sticker(['spare','wash'][index],-.212,.899,.044,.346,.086)
    sticker(['night','stowable'][index],.185,.691,.039,.222,.043)
    plate(0,.318,.083,.625,.306,.028,'web',.015,.003)
    if index:
        label('dry',0,.318,.084,.601,.277)
        for j in range(2):
            ring(.311-j*.61,.181,.09,.018,.01,.019,'ivory',16,.003)
    else:
        label('postcard',-.072,.32,.085,.401,.245,-.052)
        label('mission',.207,.313,.086,.148,.148,.054)
    combine('Sanitation' if index else 'CrewBadge',(-2.86,0,0) if not index else (-4.22,0,0))


def overhead(index):
    plate(0,0,-.013,1.185,.436,.318,'carbon',.044,.011)
    panel(0,0,.0,1.173,.418,'greige',False)
    for j in [-1,1]:
        x=j*.286
        panel(x,0,.016,.555,.373,'linen',False)
        plate(x,.051,.021,.455,.172,.012,'trim',.027,.003)
        sticker('kit'+str(2*index+int(j>0)),x-.062,.045,.026,.249,.075)
        plate(x,-.096,.023,.219,.062,.018,'gun',.016,.002)
        grip(x,-.097,.027,.156,.009,'silver',0,.024)
        for s in [-1,1]:hinge(x+s*.173,.159,.028,.045)
        plate(x+.155,.054,.026,.055,.083,.01,'blue',.006,.002)
    light(0,-.19,.019,.743)
    combine('OverheadBin'+str(index),(1.25*(index-2),1.35,0))

def telemetry():
    # The live waveform stays on the original 1.04 x .72 m glass.
    # All solid parts behind its display plane, with a hollow front bezel.
    plate(0,0,-.022,1.139,.817,.109,'gun',.043,.008)
    plate(0,0,-.125,1.079,.753,.058,'carbon',.036,.005)
    for s in (-1,1):
        plate(0,s*.381,.023,1.118,.049,.081,'silver',.012,.003)
        plate(s*.543,0,.023,.049,.765,.083,'silver',.012,.003)
        plate(0,s*.361,.025,1.054,.016,.032,'seal',.005,.001)
        plate(s*.521,0,.025,.016,.715,.032,'seal',.004,.001)
        for x in (-.528,0,.528): bolt(x,s*.387,.023,.006)
        plate(.261*s,0,-.171,.124,.652,.185,'steel',.018,.004)
        plate(.261*s,0,-.326,.232,.727,.133,'panel',.022,.006)
        for i in range(6):
            plate(.569*s,.145-i*.058,-.066,.066,.021,.011,'seal',.004,.001,axis=s*X)
    plate(-.384,-.383,.025,.085,.008,.005,'cyan',.003,.001)
    combine('TelemetryFrame',(0,2.24,0))

def main():
    galley()
    berth()
    closedDoor()
    doorDetails(0)
    doorDetails(1)
    stores()
    telemetry()
    for index in range(6):
        overhead(index)
    save('Quarters','CrewPlates.png')
if __name__=='__main__': main()
