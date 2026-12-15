"""Blender 5.x. Run in a fresh background process with --factory-startup, never in an open art file.
Dimensions are metres. Front is -Y, up is +Z. The FBX is imported as one set of
material-grouped parts and assembled at full scale by the flight deck component.
"""
import bpy
import bmesh
import math
from mathutils import Vector
from pathlib import Path

out = Path(__file__).resolve().parent
assets = out.parent.parent / "Assets/_Project/Dawn/Resources/Orbit"
assets.mkdir(parents=True, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
sc.unit_settings.system = 'METRIC'
sc.unit_settings.scale_length = 1.0
sc.render.engine = 'CYCLES'
swatches = {
    'Ivory': (0.57,0.61,0.62,0.3,0.38), 'Graphite': (.028,.04,.055,.5,.32),
    'Aluminium': (.25,.31,.34,.75,.3), 'Ink': (.005,.013,.026,.05,.6),
    'Ochre': (.86,.30,.046,.4,.37), 'Soft': (.025,.047,.064,.02,.54),
    'Teal': (.02,.52,.60,.2,.4), 'Stem': (.14,.36,.046,0,.58),
    'Sprout': (.24,.55,.06,0,.4), 'Frond': (.032,.29,.12,0,.44),
    'Vein': (.49,.62,.17,0,.48), 'Soil': (.12,.066,.034,0,.85)
}
mats = {}
for name, (r,g,b,m,rough) in swatches.items():
    mat = bpy.data.materials.new("Orb_" + name)
    mat.diffuse_color = r,g,b,1
    mat.metallic=m
    mat.roughness=rough
    mats[name]=mat

def finish(o,material,b=.0,segments=3):
    o.data.materials.append(mats[material])
    if b>0:
        mod=o.modifiers.new('Machined edges','BEVEL')
        mod.width=b
        mod.segments=segments
        mod.harden_normals=True
        mod.limit_method='ANGLE'
        mod.angle_limit=math.radians(32)
        bpy.ops.object.modifier_apply(modifier=mod.name)
        normal=o.modifiers.new('Area normals','WEIGHTED_NORMAL')
        normal.keep_sharp=True
        bpy.ops.object.modifier_apply(modifier=normal.name)
    return o

def box(loc, dim, mat, b=.003, angle=0):
    bpy.ops.mesh.primitive_cube_add(size=1,location=loc)
    ob=bpy.context.object
    ob.scale=dim
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    finish(ob, mat, b)
    if angle: ob.rotation_euler[1]=angle
    return ob

def panel(x,y,z,w,d,h,r,mat, bevel=.002):
    # Rounded outline and independent shallow front chamfer.
    corners=[(w/2-r,h/2-r),(-w/2+r,h/2-r),(-w/2+r,-h/2+r),(w/2-r,-h/2+r)]
    verts=[]
    for xx,zz in corners:
        a=math.atan2(1 if zz>0 else -1,1 if xx>0 else -1)
        for j in range(7):
            th=a-math.pi/4 + j*math.pi/12
            verts.append((xx+r*math.cos(th),-d/2,zz+r*math.sin(th)))
    n=len(verts)
    verts += [(xx,d/2,zz) for xx,_,zz in verts]
    faces=[list(range(n)),list(range(2*n-1,n-1,-1))]
    for i in range(n): faces.append((i+n,(i+1)%n+n,(i+1)%n,i))
    ob=mesh("Shell", verts, faces, (x,y,z))
    return finish(ob,mat,bevel)

def mesh(name, verts, faces, pos=(0,0,0)):
    me=bpy.data.meshes.new(name)
    me.from_pydata(verts,[],faces)
    me.update()
    ob=bpy.data.objects.new(name,me)
    sc.collection.objects.link(ob)
    ob.location=pos
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active=ob
    return ob

def drum(pos,r,d,mat,n=20,b=.001):
    bpy.ops.mesh.primitive_cylinder_add(vertices=n,radius=r,depth=d,location=pos,rotation=(math.pi/2,0,0))
    return finish(bpy.context.object,mat,b,2)

def rod(a,b,r,mat):
    start=Vector(a)
    end=Vector(b)
    delta=end-start
    bpy.ops.mesh.primitive_cylinder_add(vertices=7,radius=r,depth=delta.length,location=(start+end)*.5)
    ob=bpy.context.object
    ob.rotation_euler=delta.to_track_quat('Z','Y').to_euler()
    return finish(ob,mat)

done=set()
objects=[]
def merge(group, local=(0,0,0)):
    members=[o for o in sc.objects if o.type=='MESH' and o not in done]
    bpy.ops.object.select_all(action='DESELECT')
    for o in members: o.select_set(True)
    bpy.context.view_layer.objects.active=members[0]
    bpy.ops.object.join()
    ob=bpy.context.object
    ob.name=group
    ob.data.name=group
    sc.cursor.location=local
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
    done.add(ob)
    objects.append(ob)
    print(group, 'local dimensions', tuple(round(v,4) for v in ob.dimensions))
    return ob

# Flight line instrument. Keep real thickness and a gasket between the removable
# module and the outer case. LCD is drawn over the recessed dark glass in Unity.
panel(0,.036,0,.812,.086,.514,.042,'Graphite',.007)
panel(0,.004,0,.805,.033,.504,.040,'Ivory',.006)
panel(0,-.013,0,.780,.017,.482,.032,'Aluminium',.003)
panel(0,-.021,0,.770,.016,.472,.030,'Graphite',.003)
panel(0,-.026,.063,.707,.017,.315,.016,'Soft')
panel(0,-.035,.063,.690,.008,.298,.010,'Ink',.001)
for sx in [-1,1]:
    for sz in [-1,1]:
        x=.366*sx
        z=.208*sz
        drum((x,-.030,z),.012,.005,'Ink')
        drum((x,-.034,z),.009,.004,'Aluminium',12)
        box((x,-.0367,z),(.012,.0015,.0026),'Ink',0,math.radians(30*sx*sz))
    for j in range(8):
        box((sx*.365,-.029,.101-j*.016),(.014,.004,.006),'Ink',.001,math.radians(sx*17))
    box((sx*.365,-.031,.152),(.009,.004,.044),'Ochre',.001)
    box((sx*.337,-.016,-.246),(.060,.019,.008),'Ochre',.002)
for x in [-.230,0,.230]:
    panel(x,-.031,-.157,.221,.020,.111,.018,'Soft')
    panel(x,-.040,-.157,.211,.015,.100,.012,'Aluminium')
    panel(x,-.048,-.157,.206,.012,.094,.011,'Ink')
    panel(x,-.052,-.157,.198,.018,.085,.009,'Graphite')
for x in [-.115,.115]:
    box((x,-.043,-.159),(.007,.035,.090),'Ivory',.003)
merge("Deck")

# A small duct fan for the airflow trainer, separately driven rotor.
drum((0,.018,0),.129,.046,'Graphite',48,.004)
drum((0,-.006,0),.119,.009,'Aluminium',48)
drum((0,-.013,0),.113,.012,'Ink',48)
for a in range(4):
    t=math.pi/4+a*math.pi/2
    drum((.124*math.cos(t),-.012,.124*math.sin(t)),.004,.016,'Ivory',8)
merge("Vent")
for i in range(9):
    pts=[]
    for j in range(5):
        r=.021+.021*j
        for side in (-1,1):
            a=i*math.tau/9-.07*j+side*(.24-.020*j)
            pts.append((r*math.cos(a),-.029+side*(.003+j*.0014),r*math.sin(a)))
    faces=[(i,i+1,i+3,i+2) for i in (0,2,4,6)]
    o=mesh('blade',pts,faces)
    solid=o.modifiers.new('Stamped','SOLIDIFY')
    solid.thickness=.002
    bpy.ops.object.modifier_apply(modifier=solid.name)
    finish(o,'Aluminium',.0007,2)
drum((0,-.026,0),.031,.037,'Graphite',24,.003)
drum((0,-.047,0),.022,.006,'Ochre',24)
drum((0,-.050,0),.008,.004,'Ink',8)
merge("Rotor")
for i in range(3):
    a=i*math.tau/3
    box((.064*math.cos(a),-.055,.064*math.sin(a)),(.118,.007,.006),'Graphite',.002,-a)
for r in [.049,.08,.107]:
    bpy.ops.mesh.primitive_torus_add(major_radius=r,minor_radius=.0018,major_segments=48,minor_segments=5,location=(0,-.057,0),rotation=(math.pi/2,0,0))
    finish(bpy.context.object,'Aluminium')
merge("Guard")

# Three different seedling silhouettes. Curved blades with a raised midrib.
def sprout(x,y,h,index):
    a=(x,y,0)
    b=(x+.008,y-.002,h*.49)
    c=(x-.004,y+.006,h)
    rod(a,b,.0025,'Stem')
    rod(b,c,.002,'Stem')
    for j in range(6):
        base=Vector(b).lerp(Vector(c),j/5)
        az=j*2.4+index*1.95
        f=Vector((math.cos(az),math.sin(az),0))
        p=Vector((-math.sin(az),math.cos(az),0))
        length=.047-.003*j+.003*index
        origin=base+f*.009+Vector((0,0,.008))
        rod(base,origin,.0011,'Stem')
        pts=[]
        axis=[]
        for k in range(7):
            t=k/6
            width=(.0005+math.sin(math.pi*t)**.80)*(.018-j*.001)
            point=origin+f*length*t+Vector((0,0,length*((.32+j*.12)*t+.2*math.sin(math.pi*t))))
            axis.append(point)
            for side in [-1,0,1]:
                v=point+side*width*p+Vector((0,0,-abs(side)*width*.23))
                pts.append(tuple(v))
        faces=[]
        for k in range(6):
            q=3*k
            faces.extend([(q,q+3,q+4,q+1),(q+1,q+4,q+5,q+2)])
        o=mesh('leaf',pts,faces)
        solid=o.modifiers.new('Cuticle','SOLIDIFY')
        solid.thickness=.0005
        bpy.ops.object.modifier_apply(modifier=solid.name)
        finish(o,'Frond' if j<3 else 'Sprout')
        for k in range(0,4,2): rod(axis[k],axis[k+2],.00065,'Vein')
for i,(x,y,h) in enumerate([(-.074,.012,.080),(0,-.012,.106),(.071,.006,.089)]):
    sprout(x,y,h,i)
merge("Seedlings")

# Export as a shared modelling kit. In the source file space the modules apart.
for o in objects:
    if o.name in ['Rotor','Vent','Guard']: o.location.x=.63
    if o.name == 'Seedlings': o.location.x=-.65
sc.cursor.location=(0,0,0)
bpy.ops.object.select_all(action='SELECT')
bpy.ops.wm.save_as_mainfile(filepath=str(out / "FlightDeck.blend"))
for o in objects: o.location=(0,0,0)
bpy.ops.export_scene.fbx(filepath=str(assets/"FlightDeck.fbx"), object_types={'MESH'},use_selection=True,
                         apply_scale_options='FBX_SCALE_ALL',use_space_transform=True,axis_forward='-Z',axis_up='Y',
                         bake_space_transform=True,mesh_smooth_type='OFF',use_triangles=True,bake_anim=False)
