"""First-person suit kit, metres. Each limb section pivots at its proximal joint.
Run blender --background --factory-startup --python Tools/Orbit/build_crew.py [-- --lite].
Neutral axis is -Y, front of the garment is +Z. No head/face is rendered in first person.
"""
from pathlib import Path
import sys
sys.dont_write_bytecode=True
sys.path.insert(0,str(Path(__file__).parent))
import flight_hardware as hw
from flight_hardware import *
materials.update({
    'navy':(.112,.185,.285,.018,.17),'lapis':(.172,.294,.424,.017,.23),
    'edgeBlue':(.314,.445,.567,.035,.29),'webbing':(.089,.124,.158,.016,.25),
    'cloth':(.865,.852,.821,.026,.213),'rim':(.681,.707,.715,.014,.224),
    'rib':(.435,.493,.545,.056,.22),'blueTape':(.125,.395,.725,.07,.39)})
segments=18 if mobile else 36
def cloth(profile,c,n=segments,wrinkles=.002,seed=0):
    # Contoured cross sections with staggered diagonal creases.
    previous=None; rows=[]
    for j,row in enumerate(profile):
        y,rx,rz=row[:3]; f=row[3] if len(row)>3 else 0
        ring=[]
        for i in range(n):
            a=i*pi*2/n; ca=cos(a); sa=sin(a)
            m=wrinkles*(sin(3*a+seed+j*.76)+.42*sin(11*a+seed+j*2.15))
            if not j or j==len(profile)-1:m=0
            p=((rx+m)*ca,y+.79*m+sin(a+seed)*wrinkles, (rz+m)*sa+f)
            ring.append(pt(p,None,c))
        if previous is not None: bridge(previous,ring)
        else: hw.faces.append(ring[::-1])
        previous=ring
        rows.append(ring)
    hw.faces.append(previous)
    # Use the draped surface for both the shader normals and the crease AO bake.
    # Blender's default normals averaged the end caps into the cuff and left
    # the weave inside the painted lock rings fully lit.
    for j,row in enumerate(rows):
        prev=rows[max(0,j-1)]; nxt=rows[min(len(rows)-1,j+1)]
        for i,k in enumerate(row):
            around=hw.points[row[(i+1)%n]]-hw.points[row[(i-1)%n]]
            along=hw.points[nxt[i]]-hw.points[prev[i]]
            hw.normals[k]=around.cross(along).normalized()

def band(y,rx,rz,h,c,z=0):
    cloth([(y+h*.5,rx-.002,rz-.002,z),(y+h*.5-.002,rx,rz,z),(y-h*.5+.002,rx,rz,z),(y-h*.5,rx-.002,rz-.002,z)],c,wrinkles=0)
def seam(x,y,z,w,h,c,th=.002):
    plate(x,y,z,w,h,th,c,th*.8,.0006)
def buckle(x,y,z,w):
    plate(x,y,z,w,.049,.018,'gun',.006,.002)
    plate(x,y,z+.002,w-.011,.036,.004,'steel',.004,.001)
    plate(x,y,z+.003,w*.62,.026,.004,'rubber',.003,.001)
    plate(x,y,z+.006,w*.34,.019,.007,'orange',.003,.001)

def jacket(eva):
    k=1 if eva else .935
    main='cloth' if eva else 'lapis'
    accent='rim' if eva else 'navy'
    edge='ivory' if eva else 'edgeBlue'
    contour=[(.042,.081,.066),(.011,.136,.095),(-.021,.185,.112),(-.067,.211,.126),(-.138,.204,.142),
             (-.193,.196,.144),(-.247,.189,.136),(-.296,.174,.12),(-.316,.181,.127),(-.335,.174,.122),
             (-.361,.178,.124),(-.395,.169,.119),(-.425,.167,.121),(-.445,.172,.124),(-.471,.168,.118),
             (-.519,.181,.123),(-.573,.166,.112),(-.605,.139,.086)]
    cloth([(y,x*k,z*k) for y,x,z in contour],main,wrinkles=.003)
    band(-.025,.175*k,.111*k,.029,accent)
    if eva:
        band(-.005,.144,.111,.023,'nickel')
        band(-.031,.194,.117,.016,'orange')
    # Centre closure, double stitching, folded seat belt and load-bearing straps.
    for dx in (-.009,0,.009):
        path([(dx,y,rz*k+.005) for y,_,rz in contour[2:15]],.003 if dx else .004,'carbon' if not dx else edge,8)
    for s in (-1,1):
        line=[(s*.139,-.037,.09*k),(s*.135,-.09,.117*k),(s*.132,-.168,.134*k),
              (s*.129,-.225,.126*k),(s*.12,-.316,.105*k),(s*.104,-.434,.104*k)]
        for d in (-1,0,1):
            path([(x+d*.012,y,z+.001) for x,y,z in line],.009,accent if d else 'webbing',8)
        plate(s*.134,-.158,.151*k,.051,.081,.026,'webbing',.006,.002)
        for i in (-1,1): plate(s*.134,-.158+i*.03,.155*k,.053,.009,.014,'nickel',.002,.001)
        for q in range(3):seam(s*.134,-.17+q*.013,.155*k,.029,.004,'rib')
        # Stitched utility pocket with rounded flap and snap.
        plate(s*.056,-.305,.133*k,.084,.115,.031,accent,.012,.005)
        plate(s*.056,-.278,.14*k,.089,.057,.016,main,.009,.003)
        disc(s*.056,-.296,.145*k,.006,.007,'gun',18)
        seam(s*.056,-.248,.143*k,.071,.005,edge)
        plate(s*.139,-.394,.094*k,.068,.11,.055,'webbing',.01,.003)
        plate(s*.14,-.39,.102*k,.03,.089,.028,accent,.004,.002)
        buckle(s*.119,-.428,.123*k,.056)
    band(-.46,.184*k,.136*k,.066,'webbing')
    band(-.476,.185*k,.137*k,.004,edge)
    buckle(0,-.457,.15*k,.095)
    if eva:
        # Angled life-support housing. A captive equipment bridge fastens it to the harness.
        plate(0,-.176,.17,.249,.146,.078,'rib',.022,.008)
        plate(0,-.179,.185,.236,.138,.045,'linen',.019,.006)
        plate(0,-.18,.191,.212,.104,.024,'carbon',.013,.005)
        for s in (-1,1):
            plate(s*.104,-.171,.204,.023,.152,.054,'steel',.006,.002)
            plate(s*.098,-.152,.205,.009,.037,.003,'orange',.002,.001)
            for y in (-.223,-.113):disc(s*.104,y,.208,.006,.007,'nickel',16)
            cable([(s*.149,-.218,.114),(s*.208,-.22,.221),(s*.165,-.348,.187),(s*.117,-.409,.094)],.014,'rib',10)
        plate(0,-.081,.16,.142,.045,.026,'carbon',.008,.002)
        for j in range(7):seam(-.048+.016*j,-.081,.166,.009,.012,'mint' if j<5 else 'gun')
    else:
        plate(.064,-.121,.146,.094,.059,.019,'navy',.005,.002)
        for j,c in enumerate(['ivory','edgeBlue','orange']):
            seam(.064,-.11-.011*j,.148,.072,.007,c)
        disc(-.071,-.129,.144,.039,.018,'navy',36)
        ring(-.071,-.129,.146,.034,.032,.003,'yellow',40)
        disc(-.072,-.128,.147,.013,.004,'orange',28)
        seam(-.072,-.134,.149,.051,.004,'ice')
    combine('EVAJacket' if eva else 'CabinJacket',(-1 if eva else 1,1.7,0))

def limb(name,length,top,bottom,arm,proximal,eva):
    k=1 if eva else .84
    main='cloth' if eva else 'lapis'; trim='rim' if eva else 'navy'
    a=top*k; b=bottom*k; n=14 if mobile else 27
    profile=[(a*.77,a*.52,a*.53),(a*.56,a*.82,a*.77),(a*.24,a*.968,a*.89)]
    bellows=eva and arm and not proximal
    if bellows:
        # Form the pleats from the sleeve itself. Separate capped grey bands
        # used to cut through both cloth shells when the elbow flexed.
        pleats=3 if mobile else 4
        steps=pleats*(4 if mobile else 6)
        for j in range(steps+1):
            t=j/steps
            ridge=.5-.5*cos(2*pi*t*pleats)
            r=.076-.005*t+.0055*ridge
            profile.append((-.072*t,r,r*.972))
    for j in range(n+1):
        q=j/n
        if bellows and q*length<.077: continue
        fold=sin(q*31+1.2+sin(q*13))* .0032+sin(q*17)*.0021
        r=(a*(1-q)+q*b)+fold+.006*sin(q*pi)
        if arm and not proximal:
            # Compress the fabric under the rigid locking ferrule at the wrist.
            limit=min(1,max(0,(q*length-length+.076)/.021))
            r=r*(1-limit)+(b-.006)*limit
        profile.append((-q*length,r,.956*r))
    profile+= [(-length-b*.33,b*.89,b*.83),(-length-b*.52,b*.56,b*.5)]
    cloth(profile,main,wrinkles=.0027,seed=1.8 if proximal else 3.1)
    if proximal:
        band(-.065,a+.008,a+.008,.033,'orange' if eva else trim)
        band(-.099,a+.007,a+.005,.009,'blueTape' if eva else 'edgeBlue')
    elif not bellows:
        for j in range(3 if mobile else 5):
            y=-.005-j*.015
            band(y,a+.005-.0009*j,a+.006-.0007*j,.011,trim)
    y=-length+.022
    if arm and not proximal:
        # Recessed fabric seal, compression lip, two retaining rings and
        # knurled latch. End the sleeve inside the existing skinned glove.
        y=-length
        band(y+.023,b+.007,b+.007,.066,'webbing')
        band(y+.051,b+.010,b+.010,.013,'silver' if eva else 'edgeBlue')
        band(y+.038,b+.0085,b+.0085,.006,'gun')
        band(y+.023,b+.010,b+.010,.010,'orange' if eva else 'blueTape')
        band(y+.006,b+.010,b+.010,.007,'gun')
        band(y-.005,b+.008,b+.008,.009,'nickel')
        band(y-.013,b-.0005,b-.0005,.014,'rubber')
        if not mobile:
            for l in range(24):
                a=l*pi/12
                path([((b+.0076)*cos(a),y+u,(b+.0076)*sin(a)) for u in (.011,.016)],.0011,'rib',6)
        plate(0,y+.029,b+.012,.026,.04,.011,'gun',.004,.002)
        for v in (.018,.024,.03,.036):
            seam(0,y+v,b+.013,.019,.003,'nickel')
    elif not proximal:
        band(y,b+.007,b+.007,.062,'webbing')
        band(y+.019,b+.009,b+.009,.016,'silver' if eva else 'edgeBlue')
        band(y-.011,b+.01,b+.01,.01,'orange' if eva else 'blueTape')
    elif not (eva and arm):
        band(y,b+.004,b+.004,.022,trim)
    panel=profile[3:-2] if not arm or proximal else [v for v in profile[3:-2] if v[0]>-length+.057]
    if eva and arm:
        # Stop the raised piping at the sewn edges, before the bending zone.
        panel=[v for v in panel if v[0]>-length+.046] if proximal else [v for v in panel if v[0]<-.076]
    path([(0,v[0],v[2]+.002) for v in panel],.0025,trim,6)
    if arm and not mobile:
        for side in [-1,1]:
            path([(side*.008,v[0],v[2]+.001) for v in panel],.0013,'rim' if eva else 'edgeBlue',6)
    if not arm:
        plate(0,-.177,a+.006,.121,.14,.045,trim,.017,.008)
        plate(0,-.176,a+.011,.106,.12,.015,main,.014,.005)
        seam(0,-.14,a+.013,.091,.006,trim)
        if proximal:
            for j,c in enumerate(['webbing','rib','webbing']):
                seam(-.028+j*.024,-.179,a+.015,.014,.042,c)
        else:
            plate(0,-.023,a+.01,.136,.123,.041,'rubber',.03,.008)
            plate(0,-.017,a+.019,.126,.108,.019,trim,.028,.006)
            for i in (-1,0,1):seam(0,-.019+i*.02,a+.022,.094,.006,'carbon')
    combine(('EVA' if eva else 'Cabin')+name,((-1 if eva else 1)+(.51 if arm else .14),1.24 if proximal else .79,.5 if arm else 0))

def boot(eva):
    main='cloth' if eva else 'navy'
    plate(0,-.055,.212,.152,.128,.289,'rubber',.052,.022)
    plate(0,-.109,.221,.158,.041,.304,'carbon',.019,.009)
    for j in range(10):
        z=-.049+.028*j
        plate(0,-.13,z,.148,.018,.013,'rubber',.005,.002)
    plate(0,-.027,.193,.139,.123,.262,main,.048,.019)
    plate(0,-.02,.205,.145,.081,.064,'rib' if eva else 'edgeBlue',.036,.01)
    band(.027,.08,.083,.054,'webbing')
    for j in range(3):
        z=.052+.037*j
        path([(-.064,-.06,z),(-.059,.011,z),(-.044,.033,z),(0,.042,z),(.044,.033,z),(.059,.011,z),(.064,-.06,z)],.01,'gun',10)
    plate(0,.042,.141,.051,.018,.038,'orange',.004,.001)
    combine('EVABoot' if eva else 'CabinBoot',(-1 if eva else 1,.27,0))

for eva in (False,True):
    jacket(eva)
    limb('Shoulder',.31,.093,.068,True,True,eva)
    limb('Sleeve',.245,.077,.051,True,False,eva)
    limb('Thigh',.399,.104,.079,False,True,eva)
    limb('Shin',.382,.082,.069,False,False,eva)
    boot(eva)
save('Crew')
