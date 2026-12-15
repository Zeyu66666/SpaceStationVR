"""Render the station for the title screen, using the same FBX as the player.
blender --background --factory-startup --python Tools/Orbit/build_aurora.py -- --final
The preview, blend file and final foreground are generated locally. Nothing fetched.
"""
import bpy, sys, math, random
from math import pi, cos, sin, radians
from mathutils import Vector, Quaternion
from pathlib import Path
root=Path(__file__).resolve().parents[2]
args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
final='--final' in args
def opt(k, fallback): return float(args[args.index(k)+1]) if k in args else fallback
rnd=random.Random(11)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene=bpy.context.scene
scene.render.engine='CYCLES'
scene.render.film_transparent=True
scene.render.image_settings.file_format='PNG'
scene.render.image_settings.color_mode='RGBA'
scene.render.image_settings.color_depth='8'
scene.render.resolution_x=3200 if final else 1120
scene.render.resolution_y=2320 if final else 812
scene.render.resolution_percentage=100
scene.cycles.samples=96 if final else 12
scene.cycles.use_adaptive_sampling=True
scene.cycles.adaptive_threshold=.014 if final else .04
scene.cycles.use_denoising=True
scene.cycles.max_bounces=5
scene.cycles.glossy_bounces=3
scene.cycles.diffuse_bounces=3
scene.cycles.sample_clamp_indirect=4
scene.view_settings.view_transform='AgX'
try:scene.view_settings.look='AgX - Medium High Contrast'
except:pass
scene.view_settings.exposure=opt('--exposure',-.50)
try:
    addon=bpy.context.preferences.addons['cycles'].preferences
    addon.compute_device_type='OPTIX'
    addon.refresh_devices()
    if any(d.type=='OPTIX' for d in addon.devices):
        for d in addon.devices:d.use=d.type=='OPTIX'
        scene.cycles.device='GPU'
except Exception as exc:print(exc)
bpy.ops.import_scene.fbx(filepath=str(root/'Assets/_Project/Art_Blender/Models/SpaceStation_Exterior.fbx'),use_anim=False)
bpy.ops.object.select_all(action='DESELECT')
for ob in list(scene.objects):
    if ob.type in ('LIGHT','CAMERA') or ob.name.startswith('Exterior_Earth'):
        bpy.data.objects.remove(ob,do_unlink=True)
def painted(name,base,metal=.24,rough=.38,emboss=0,scale=15):
    m=bpy.data.materials.get(name) or bpy.data.materials.new(name)
    if not m.use_nodes:m.use_nodes=True
    nt=m.node_tree;nt.nodes.clear()
    def node(t,x,y):
        n=nt.nodes.new(t);n.location=x,y;return n
    out=node('ShaderNodeOutputMaterial',440,0)
    p=node('ShaderNodeBsdfPrincipled',80,0)
    p.inputs['Base Color'].default_value=(*base,1)
    p.inputs['Metallic'].default_value=metal
    p.inputs['Roughness'].default_value=rough
    nt.links.new(p.outputs[0],out.inputs[0])
    if emboss:
        tc=node('ShaderNodeTexCoord',-810,-55)
        grain=node('ShaderNodeTexNoise',-575,-55)
        grain.inputs['Scale'].default_value=scale
        grain.inputs['Detail'].default_value=4.6
        grain.inputs['Roughness'].default_value=.68
        nt.links.new(tc.outputs['Object'],grain.inputs['Vector'])
        bump=node('ShaderNodeBump',-176,-86)
        bump.inputs['Strength'].default_value=emboss
        bump.inputs['Distance'].default_value=.024
        nt.links.new(grain.outputs['Fac'],bump.inputs['Height'])
        nt.links.new(bump.outputs['Normal'],p.inputs['Normal'])
        ramp=node('ShaderNodeValToRGB',-304,205)
        ramp.color_ramp.elements[0].color=(*(x*.60 for x in base),1)
        ramp.color_ramp.elements[1].color=(*(x*1.23 for x in base),1)
        nt.links.new(grain.outputs['Fac'],ramp.inputs['Fac'])
        nt.links.new(ramp.outputs[0],p.inputs['Base Color'])
    if 'Glow' in name:
        p.inputs['Emission Color'].default_value=(*base,1)
        p.inputs['Emission Strength'].default_value=3.7
    return m
for m in list(bpy.data.materials):
    painted(m.name,tuple(m.diffuse_color)[:3],m.metallic,m.roughness)
metal=painted('Mat_Titanium',(.32,.36,.42),.76,.29,.045,18)
painted('Mat_Ext_Radiator',(.62,.68,.78),.52,.35,.041,80)
painted('Mat_Chrome',(.70,.75,.79),.88,.19)
painted('Mat_EVA_GoldRail',(.95,.59,.115),.62,.26)
white=painted('Mat_Ext_ThermalWhite',(.76,.753,.712),.064,.56,.18,12)
gold=painted('Mat_Ext_MLI_Gold',(.89,.47,.073),.804,.269,.59,9)
seam=painted('Viton',(.026,.041,.062),.55,.33)
silver=painted('Inconel',(.53,.59,.66),.835,.22)
ink=painted('Marking',(.088,.13,.177),.08,.56)
pv=painted('Mat_Solar_PV',(.011,.024,.065),.36,.32)
cell=[painted('PV_'+str(k),(.015+.004*k,.031+.009*k,.126+.027*k),.38,.256) for k in range(5)]
bus=painted('PV traces',(.71,.457,.175),.62,.29)
# Photovoltaic cells with trimmed corners. Keep their axes in the plane of each
# blanket, independent of the orientation of the port and starboard yokes.
for ob in list(scene.objects):
    if not ob.name.startswith('Solar_Blanket_'):continue
    verts=[]; faces=[]; slots=[]
    xs=sorted([v[0] for v in ob.bound_box]);ys=sorted([v[1] for v in ob.bound_box]);zs=sorted([v[2] for v in ob.bound_box])
    print('blanket',ob.name,ob.dimensions,ob.scale,ob.rotation_euler,xs[0],xs[-1],ys[0],ys[-1],zs[0],zs[-1])
    def panel(u,v,w,h,cham,slot):
        x0=u-w/2;x1=u+w/2;y0=v-h/2;y1=v+h/2
        a=cham;b=cham*7.07
        poly=[(x0+a,y0),(x1-a,y0),(x1,y0+b),(x1,y1-b),(x1-a,y1),(x0+a,y1),(x0,y1-b),(x0,y0+b)]
        offset=len(verts);faces.append(tuple(range(offset,offset+8)));slots.append(slot)
        for x,y in poly: verts.append((xs[0]+(xs[-1]-xs[0])*x,ys[0]+(ys[-1]-ys[0])*y,zs[-1]+(.008 if slot==5 else .004)/abs(ob.scale.z)))
    cols=66;rows=9
    for i in range(cols):
        for j in range(rows):
            x=(i+.5)/cols;y=(j+.5)/rows
            panel(x,y,.951/cols,.943/rows,.0014,rnd.randrange(5))
            if final:
                for q in (-.28,.28):panel(x,y+q/rows,.932/cols,.012/rows,.000001,5)
    mesh=bpy.data.meshes.new('PV cells')
    mesh.from_pydata(verts,[],faces);mesh.update()
    for m in cell+[bus]:mesh.materials.append(m)
    for f,k in zip(mesh.polygons,slots):f.material_index=k
    pvob=bpy.data.objects.new('Solar cells',mesh)
    scene.collection.objects.link(pvob)
    pvob.matrix_world=ob.matrix_world.copy()
# Seam tapes, service raceways and cable clamps on the pressure vessel
def line(name,points,r,mat,closed=False):
    cv=bpy.data.curves.new(name,'CURVE');cv.dimensions='3D';cv.bevel_depth=r;cv.bevel_resolution=2
    path=cv.splines.new('POLY');path.points.add(len(points)-1)
    for pt,value in zip(path.points,points):pt.co=(*value,1)
    path.use_cyclic_u=closed
    ob=bpy.data.objects.new(name,cv);scene.collection.objects.link(ob);cv.materials.append(mat);return ob
for lo,hi,r,z,n in [(-10.4,-2.46,2.009,.08,18),(-1.34,5.37,2.864,.28,22)]:
    def cylinder(a,t,d=0):return (cos(a)*(r+d),t,z+sin(a)*(r+d))
    for j in range(n):
        a=2*pi*(j+.42)/n
        line('Axial seams',[cylinder(a,lo),cylinder(a,hi)],.009,ink)
        if j%5==1:
            for k,m in enumerate([silver,white,metal]):
                line('Loom',[cylinder(a-.02+k*.025,lo,.034),cylinder(a-.02+k*.025,hi,.034)],.022,m)
            for k in range(13):
                line('Lashing',[cylinder(a+.014*q,lo+.13+(hi-lo-.38)*k/12,.058) for q in range(-4,5)],.019,metal)
    for t in range(1,6):
        line('Hoop seams',[cylinder(2*pi*k/180,lo+(hi-lo)*t/6) for k in range(180)],.013,silver,True)
# Capture sockets, compliant latches and castellated fasteners around all the
# actual docking rings, including the one facing the virtual camera.
from mathutils import Matrix
nodes={}
def panelbox(pos,axes,dims,mat,name,bevel=.008):
    key=(tuple(dims),mat.name)
    if key in nodes:
        ob=nodes[key].copy()
        scene.collection.objects.link(ob)
    else:
        me=bpy.data.meshes.new(name)
        X,Y,Z=(d*.5 for d in dims)
        vs=[(x*X,y*Y,z*Z) for z in [-1,1] for y in [-1,1] for x in [-1,1]]
        me.from_pydata(vs,[],[(0,2,3,1),(4,5,7,6),(0,1,5,4),(2,6,7,3),(0,4,6,2),(1,3,7,5)])
        me.materials.append(mat)
        ob=bpy.data.objects.new(name,me);scene.collection.objects.link(ob)
        mod=ob.modifiers.new('Edge radius','BEVEL');mod.width=bevel;mod.segments=2
        nodes[key]=ob
    ob.location=pos;ob.rotation_mode='QUATERNION';ob.rotation_quaternion=Matrix(axes).transposed().to_quaternion()
for center,normal in [((0,-11.13,.08),(0,-1,0)),((-2.44,-8.6,.08),(-1,0,0)),((2.44,-8.6,.08),(1,0,0)),((0,-8.6,2.52),(0,0,1))]:
    c=Vector(center);n=Vector(normal)
    u=n.orthogonal().normalized();v=n.cross(u)
    def polar(a,r,d=0):return c+(u*cos(a)+v*sin(a))*r+n*d
    for r,d,t,m in [(.661,.058,.015,gold),(.778,.061,.021,silver),(.786,-.07,.034,seam),
                    (.871,-.087,.033,metal),(.88,-.281,.022,gold),(.462,-.116,.032,metal),
                    (.39,-.112,.009,silver),(1.027,-.449,.043,silver)]:
        line('Capture ring',[polar(2*pi*k/108,r,d) for k in range(108)],t,m,True)
    for j in range(24):
        a=2*pi*j/24
        tangent=v*cos(a)-u*sin(a)
        radial=u*cos(a)+v*sin(a)
        panelbox(polar(a,.701,.064),(radial,tangent,n),(.033,.052,.037),metal,'Dock bolts')
        if j%2==0:
            panelbox(polar(a,.884,-.217),(radial,tangent,n),(.105,.132,.22),ink,'Latches')
            panelbox(polar(a,.933,-.112),(radial,tangent,n),(.038,.105,.078),gold,'Latch heads')
            line('Umbilical',[polar(a+.04,.881,-.1),polar(a+.04,.986,-.254),polar(a+.04,1.103,-.442)],.026,silver)
    if n.y<-.5:
        for j in range(32):
            a=2*pi*j/32
            line('Faceplate seams',[polar(a,1.052,-.48),polar(a,1.93,-.48)],.012,ink)
            tangent=v*cos(a)-u*sin(a)
            radial=u*cos(a)+v*sin(a)
            panelbox(polar(a,1.75,-.455),(radial,tangent,n),(.207,.091,.047),metal if j%4 else gold,'Mating pad')
        for radius in [1.31,1.723,1.89,1.947]:
            line('Outer gasket',[polar(2*pi*k/132,radius,-.47) for k in range(132)],.018,metal,True)
# Removable thermal blankets and service connectors
for a in [1.02,1.84,2.41,2.91,3.43,4.13]:
    for y in [-9.72,-7.51,-5.74,-3.19,.24,3.55]:
        if abs(a-2.91)<.2 and -6<y<-3.2:continue
        n=Vector((cos(a),0,sin(a)));u=Vector((sin(a),0,-cos(a)));v=Vector((0,1,0))
        c=Vector((0,y,.28 if y>0 else .08))+n*(2.858 if y>0 else 2.002)
        panelbox(c+n*.021,(u,v,n),(.42,.56,.077),metal,'Junction plate',.022)
        panelbox(c+n*.069,(u,v,n),(.35,.51,.048),white if rnd.random()>.23 else gold,'Patch cover',.017)
        for j in range(3):
            panelbox(c+n*.094+v*(.126-.037*j),(u,v,n),(.205,.017,.008),ink,'Equipment label',.003)
        for j in [-1,1]:
            line('Harness branches',[c+n*.045+u*(.179*j),c+n*.164+u*(.251*j),
               c+n*.051+u*(.282*j)-v*.274,c+n*.013+u*(.288*j)-v*.475],.019,seam if j<0 else silver)
for x in [-1,1]:
    for j in range(16):
        a=j*pi/8
        p=Vector((1.91*x,-4.55+.633*cos(a),.18+.633*sin(a)))
        line('Solar wing harness',[p,p+Vector((.384*x,0,0)),(2.988*x,-4.55+.223*cos(a),.18+.223*sin(a))],.036,metal if j%3 else gold)
world=bpy.data.worlds.new('Orbital light');scene.world=world;world.use_nodes=True
world.node_tree.nodes.get('Background').inputs[0].default_value=(.055,.088,.161,1)
world.node_tree.nodes.get('Background').inputs[1].default_value=.39
def lamp(name,kind,pos,energy,colour,size):
    d=bpy.data.lights.new(name,kind);ob=bpy.data.objects.new(name,d);scene.collection.objects.link(ob)
    ob.location=pos;ob.rotation_euler=(-Vector(pos)).to_track_quat('-Z','Y').to_euler()
    d.energy=energy;d.color=colour
    if kind=='AREA':d.shape='DISK';d.size=size
    else:d.angle=radians(size)
lamp('Direct solar','SUN',(5.8,-3.9,4.75),8.5,(1,.82,.64),.68)
lamp('Earth albedo','AREA',(-5,5,-10),1950,(.33,.55,1),16)
lamp('Earth limb','AREA',(-12,5,4),1650,(.47,.73,1),10)
lamp('Forebody bounce','AREA',(8,10,4),610,(.98,.93,.89),14)
cam=bpy.data.objects.new('Observation camera',bpy.data.cameras.new('Title 75 mm'))
scene.collection.objects.link(cam);scene.camera=cam
cam.data.lens=opt('--lens',62)
cam.location=(opt('--x',-21),opt('--y',-30),opt('--z',21))
target=Vector((0,-1.7,0))
cam.rotation_mode='QUATERNION'
cam.rotation_quaternion=(target-cam.location).to_track_quat('-Z','Y')@Quaternion((0,0,1),radians(opt('--roll',-16)))
bpy.context.view_layer.update()
from bpy_extras.object_utils import world_to_camera_view
def bounds():
    pts=[world_to_camera_view(scene,cam,o.matrix_world@Vector(c)) for o in scene.objects if o.type=='MESH' for c in o.bound_box]
    return min(q.x for q in pts),max(q.x for q in pts),min(q.y for q in pts),max(q.y for q in pts)
for j in range(3):
    bpy.context.view_layer.update()
    x,x1,y,y1=bounds()
    cam.data.shift_x+=(x+x1-1)*.5
    cam.data.shift_y+=(y+y1-1)*.5*scene.render.resolution_y/scene.render.resolution_x
    if j==0:
        cam.data.lens*=.961/max(x1-x,y1-y)
        cam.data.shift_x=cam.data.shift_y=0
print('composition',bounds(),cam.data.lens)
result=root/('Assets/_Project/Dawn/Resources/Orbit/Aurora.png' if final else 'Builds/AuroraQA/ship.png')
scene.render.filepath=str(result)
if final:
    bpy.context.preferences.filepaths.save_version=0
    bpy.ops.wm.save_as_mainfile(filepath=str(root/'Tools/Orbit/Aurora.blend'),compress=True)
bpy.ops.render.render(write_still=True)