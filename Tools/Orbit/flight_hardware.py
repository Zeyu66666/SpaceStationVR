"""Blender 5.2 procedural flight hardware library for MainStation.
Run make_decals.py before building. All sizes in metres, +x right, +y up, +z out
of the face plate. Export as -Y forward, Z up in Blender, shared origin per kit.
One draw per part. TEXCOORD0 is the label atlas, TEXCOORD1 is metal/smoothness,
vertex colour is sRGB paint with precomputed local visibility in alpha.
"""
from pathlib import Path
from math import pi, cos, sin, sqrt, atan2, radians
import bpy, sys, json, random, time
from mathutils import Vector, Matrix
from mathutils.bvhtree import BVHTree
from array import array
here=Path(__file__).resolve().parent
out=here.parents[1]/"Assets/_Project/Dawn/Resources/Orbit"
out.mkdir(exist_ok=True,parents=True)
atlas=json.loads((here/"Plates.json").read_text(encoding='utf-8'))
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version=0
scene=bpy.context.scene
scene.unit_settings.system='METRIC'
scene.render.engine='CYCLES'
mobile='--lite' in sys.argv
rnd=random.Random(924)
palette={
    'ivory':('D9D8CF',.13,.42), 'linen':('E9E8DF',.03,.33), 'greige':('BDBEB6',.13,.38),
    'white':('F5F4E8',.10,.29), 'panel':('A5B1B5',.32,.36), 'ceramic':('E8E1D2',.05,.50),
    'silver':('B1B8B9',.83,.57), 'nickel':('C7CBCA',.75,.63), 'edge':('D3D8D7',.74,.7),
    'grey':('707A81',.40,.44), 'gun':('49525C',.6,.5), 'steel':('788894',.7,.58),
    'black':('20252C',.16,.32), 'rubber':('30343A',.05,.25), 'seal':('171D24',.08,.27),
    'ink':('091019',.04,.19), 'carbon':('313944',.52,.43), 'blank':('303D48',.27,.47),
    'gold':('D6984E',.71,.61),'brass':('DEB977',.7,.57), 'copper':('BD6843',.72,.61),
    'orange':('F68832',.07,.35),'umber':('B6471D',.18,.37), 'yellow':('F7C052',.07,.35),
    'red':('D43829',.05,.52), 'darkred':('92221C',.11,.42),'blue':('296397',.45,.49),
    'cobalt':('265C9F',.53,.49), 'sky':('56A4C0',.3,.37), 'teal':('2AB2A4',.22,.45),
    'cream':('F4EBD6',.12,.51),'cyan':('68DBEE',.01,1.34), 'amber':('FFBA53',.01,1.45),
    'mint':('8BF0B1',.02,1.46),'warm':('FFEDDA',0,1.72), 'ice':('C3E7FF',0,1.6),
    'text':('FFFFFF',.12,.32),'fabric':('989B97',.01,.14), 'rope':('E6DABC',.02,.19)
}
materials={}
for key,(col,m,s) in palette.items():
    materials[key]=tuple(int(col[j:j+2],16)/255 for j in (0,2,4))+(m,s)
origin=Vector((0,0,0))
X,Y,Z=[Vector(q) for q in ((1,0,0),(0,1,0),(0,0,1))]
def basis(axis):
    n=Vector(axis).normalized()
    x=((Y if abs(n.y)<.9 else Z).cross(n)).normalized()
    return x,n.cross(x),n

def unity(v):
    return (v[0],-v[2],v[1])
def circle(n):
    for k in range(n):
        a=k*2*pi/n
        yield cos(a),sin(a)

def init():
    global points, normals, ink, faces, stickers
    points=[]; normals=[]; ink=[]; faces=[]; stickers={}

def pt(p,n,c):
    points.append(Vector(p))
    normals.append(Vector(n).normalized() if n is not None else None)
    ink.append(c)
    return len(points)-1

def bridge(a,b,closed=True):
    for k in range(len(a) if closed else len(a)-1):
        j=(k+1)%len(a)
        faces.append((a[k],a[j],b[j],b[k]))
init()

def outline(x,y,r,n):
    for k in range(4):
        angle=k*pi/2
        cx=(x-r)*(1 if k in (0,3) else -1)
        cy=(y-r)*(1 if k<2 else -1)
        for i in range(n+1):
            a=angle+i*pi/(2*n)
            yield cx+r*cos(a),cy+r*sin(a),cos(a),sin(a)

def plate(x,y,z,w,h,depth,c,r=.006,b=.002,angle=0,axis=Z,steps=3):
    # Independent face radius and rolled lip. The z parameter is the front surface.
    o=Vector((x,y,z))
    u,v,n=basis(axis)
    if angle:
        u,v=u*cos(angle)+v*sin(angle),v*cos(angle)-u*sin(angle)
    r=min(r,.495*w,.495*h)
    b=min(b,r*.96,depth*.48)
    res=1 if mobile or r<=.003 else steps
    if b<.00015 or (mobile and b<.0018):
        cross=[(0,-depth,0),(0,0,0)]
    else:
        cross=[(b,-depth,-pi/2),(0,-depth+b,0),(0,-b,0)]
        if b>.002 and not mobile: cross.append((b*(1-.7071),-b*(1-.7071),pi/4))
        cross.append((b,0,pi/2))
    prev=None
    for inset,d,a in cross:
        work=[]
        for xx,yy,nx,ny in outline(w*.5-inset,h*.5-inset,r-inset,res):
            pos=o+u*xx+v*yy+n*d
            work.append(pt(pos,(u*nx+v*ny)*cos(a)+n*sin(a),c))
        if prev: bridge(prev,work)
        else:
            if len(cross)==2: faces.append([pt(points[k],-n,c) for k in reversed(work)])
            else: faces.append(work[::-1])
        prev=work
    if len(cross)==2: faces.append([pt(points[k],n,c) for k in prev])
    else: faces.append(prev)

def lathe(o,profile,c,n=32,axis=Z,cap=False,close=False,offset=0):
    u,v,t=basis(axis)
    o=Vector(o)
    if mobile and n>10: n=max(10,n//2)
    dirs=[u*cos(offset+i*2*pi/n)+v*sin(offset+i*2*pi/n) for i in range(n)]
    edge=profile+[profile[0]] if close else profile
    prev=first=None
    for i,(r,d) in enumerate(edge):
        j=(i-1 if i else len(profile)-1 if close else 0)
        k=i+1 if i+1<len(edge) else (1 if close else i)
        a=Vector((d-edge[j][1],edge[j][0]-r)).normalized()
        b=Vector((edge[k][1]-d,r-edge[k][0])).normalized()
        normal=(a+b).normalized()
        if cap and i==0: normal=Vector((0,-1))
        if cap and i==len(edge)-1: normal=Vector((0,1))
        row=[pt(o+q*r+t*d,q*normal.x+t*normal.y,c) for q in dirs]
        if prev: bridge(prev,row)
        else: first=row
        prev=row
    if cap: faces.extend((first[::-1],prev))

def disc(x,y,z,r,depth,c,n=28,b=.001,axis=Z,offset=0):
    b=min(depth*.43,r*.42,b)
    lathe((x,y,z),[(r-b,-depth),(r,-depth+b),(r,-b),(r-b,0)],c,n,axis,cap=True,offset=offset)

def ring(x,y,z,r,ri,depth,c,n=52,b=.0015,axis=Z):
    b=min(depth*.47,(r-ri)*.47,b)
    lathe((x,y,z),[(r,-depth),(r,-b),(r-b,0),(ri+b,0),(ri,-b),(ri,-depth)],c,n,axis,close=True)

def path(coords,r,c,n=10,closed=False):
    if mobile and n>6: n=max(6,n//2)
    vec=[Vector(p) for p in coords]
    prev=first=None
    for i,p in enumerate(vec):
        a=vec[i-1] if i or closed else vec[0]
        b=vec[(i+1)%len(vec)] if closed or i<len(vec)-1 else vec[-1]
        v=(b-a).normalized()
        if i==0: u,w,_=basis(v)
        else:
            w=v.cross(u).normalized()
            u=w.cross(v).normalized()
        row=[]
        for co,si in circle(n):
            d=u*co+w*si
            row.append(pt(p+d*r,d,c))
        if prev: bridge(prev,row)
        else: first=row
        prev=row
    if closed: bridge(prev,first)
    else: faces.extend((first[::-1],prev))

def cable(ctrl,r,c,n=10,count=8):
    ps=[Vector(q) for q in ctrl]
    coords=[]
    for i in range(0,len(ps)-1,3):
        a,b,c1,d=ps[i:i+4]
        for k in range(count):
            t=k/count; u=1-t
            coords.append(a*u**3+3*u*u*t*b+3*u*t*t*c1+d*t**3)
    path(coords+[ps[-1]],r,c,n)

def label(key,x,y,z,w,h,angle=0,axis=Z):
    u,v,n=basis(axis)
    if angle: u,v=u*cos(angle)+v*sin(angle),v*cos(angle)-u*sin(angle)
    o=Vector((x,y,z))
    r=atlas[key]
    quad=[]
    for a,b in ((0,0),(1,0),(1,1),(0,1)):
        k=pt(o+u*((a-.5)*w)+v*((b-.5)*h),n,'text')
        stickers[k]=(r[a*2],1-r[3-b*2])
        quad.append(k)
    faces.append(quad)

def dial(key,x,y,z,radius):
    r=atlas[key]
    loop=[]
    for co,si in circle(40 if not mobile else 24):
        idx=pt((x+co*radius,y+si*radius,z),Z,'text')
        stickers[idx]=(.5*(r[0]+r[2]+co*(r[2]-r[0])),1.-.5*(r[1]+r[3]-si*(r[3]-r[1])))
        loop.append(idx)
    faces.append(loop)

def bolt(x,y,z,r=.008,axis=Z,black=False):
    u,v,t=basis(axis)
    o=Vector((x,y,z))
    d=r*.42
    if mobile:
        disc(*o+t*d,r,r*.54,'gun',8,b=r*.14,axis=t)
        return
    disc(*o+t*(r*.1),r*1.25,r*.18,'seal',12,r*.04,t)
    disc(*o+t*d,r,d,'gun' if black else 'nickel',12,b=r*.24,axis=t)
    disc(*o+t*(d+.00033),r*.43,r*.08,'ink',6,r*.03,t,rnd.uniform(0,pi))

def pinset(x,y,z,w,h,r=.007,black=False):
    for i in (-1,1):
        for j in (-1,1):
            bolt(x+i*w*.5,y+j*h*.5,z,r,black=black)

def grip(x,y,z,w,r,c='steel',angle=0,lift=.045):
    u=X*cos(angle)+Y*sin(angle)
    o=Vector((x,y,z))
    for i in (-1,1):
        p=o+i*u*w*.5
        disc(*p+Z*.008,r*2.25,.011,'seal',20,.002)
        disc(*p+Z*.013,r*1.78,.01,'nickel',20,.001)
    a=o-u*w*.5; b=o+u*w*.5
    cable([a,a+Z*lift,a+Z*lift,a+Z*lift+u*.05,(a+b)*.5+Z*lift,b+Z*lift-u*.08,
           b+Z*lift-u*.05,b+Z*lift,b+Z*lift,b],r,c,12,6)

def slot(x,y,z,w,h,c='gun'):
    plate(x,y,z,w,h,.008,'seal',.012,.001)
    count=max(2,int(h/.014))
    for i in range(count):
        yy=y+(i-.5*(count-1))*h/count
        plate(x,yy,z+.004,w-.018,.006,.007,c,.0025,.0009,steps=1)


parts=[]
def combine(name,preview=(0,0,0),visibility=True):
    start=time.perf_counter()
    mesh=bpy.data.meshes.new(name)
    mesh.from_pydata([unity(p) for p in points],[],faces)
    mesh.update()
    ob=bpy.data.objects.new(name,mesh)
    scene.collection.objects.link(ob)
    ob.location=unity(preview)
    parts.append(ob)
    paint=mesh.color_attributes.new(name="Paint",type='FLOAT_COLOR',domain='CORNER')
    mesh.uv_layers.new(name='Artwork')
    mesh.uv_layers.new(name='Finish')
    # Compute contact shadows against the actual closed geometry. Distance falloff
    # prevents large mutually facing panels from blackening the whole cabinet.
    visibility_map=[1.]*len(points)
    if visibility:
        bvh=BVHTree.FromPolygons(points,faces)
        samples=5 if mobile else 12
        dirs=[]
        for j in range(samples):
            t=2*pi*j*.61803399
            s=sqrt((j+.3)/samples)
            dirs.append((s*cos(t),s*sin(t),sqrt(1-s*s)))
        for i,p in enumerate(points):
            if not normals[i]: continue
            n=normals[i]
            u,v,_=basis(n)
            src=p+n*.0005
            occ=0
            for a,b,c in dirs:
                hit=bvh.ray_cast(src,u*a+v*b+n*c,.085)[3]
                if hit is not None: occ+=1/(1+hit*24.)
            visibility_map[i]=max(.18,1-.93*occ/samples)
    col,params,uv=array('f'),array('f'),array('f')
    for loop in mesh.loops:
        i=loop.vertex_index
        r,g,b,m,s=materials[ink[i]]
        col.extend((r,g,b,visibility_map[i]))
        params.extend((m,s))
        uv.extend(stickers.get(i,(-1.,-1.)))
    mesh.color_attributes['Paint'].data.foreach_set('color',col)
    mesh.uv_layers['Artwork'].data.foreach_set('uv',uv)
    mesh.uv_layers['Finish'].data.foreach_set('uv',params)
    mesh.polygons.foreach_set("use_smooth",[True]*len(faces))
    mesh.normals_split_custom_set_from_vertices([unity(n) if n else (0.,0.,0.) for n in normals])
    mesh.update()
    print(name,len(points),'vertices',len(mesh.loop_triangles),'triangles',round(time.perf_counter()-start,1),'s',flush=True)
    init()
    return ob

def save(stem,art='Plates.png'):
    if not mobile:
        # Preview material uses the same vertex paint and placards as the Unity shader.
        m=bpy.data.materials.new('Flight finish')
        m.use_nodes=True
        tree=m.node_tree
        pbr=tree.nodes.get('Principled BSDF')
        def node(name,x,y):
            nd=tree.nodes.new('ShaderNode'+name)
            nd.location=(x,y)
            return nd
        a=node('VertexColor',-900,360);a.layer_name='Paint'
        uv=node('UVMap',-1160,70);uv.uv_map='Artwork'
        tex=node('TexImage',-900,70)
        tex.image=bpy.data.images.load(str(out/art)); tex.extension='CLIP'
        mix=node('MixRGB',-500,300)
        tree.links.new(uv.outputs[0],tex.inputs[0])
        tree.links.new(tex.outputs[1],mix.inputs[0]);tree.links.new(a.outputs[0],mix.inputs[1])
        tree.links.new(tex.outputs[0],mix.inputs[2])
        tree.links.new(mix.outputs[0],pbr.inputs['Base Color'])
        uv2=node('UVMap',-860,-320);uv2.uv_map='Finish'
        split=node('SeparateXYZ',-465,-90)
        tree.links.new(uv2.outputs[0],split.inputs[0])
        tree.links.new(split.outputs[0],pbr.inputs['Metallic'])
        inv=node('Math',-230,-210);inv.operation='SUBTRACT';inv.inputs[0].default_value=1
        tree.links.new(split.outputs[1],inv.inputs[1]);tree.links.new(inv.outputs[0],pbr.inputs['Roughness'])
        for q in parts: q.data.materials.append(m)
        bpy.ops.file.pack_all()
        bpy.ops.wm.save_as_mainfile(filepath=str(here/(stem+'.blend')),compress=True)
        for q in parts: q.data.materials.clear()
    for q in parts:
        q.location=(0,0,0)
        q.select_set(True)
    file=out/(stem+('Lite' if mobile else '')+'.fbx')
    bpy.ops.export_scene.fbx(filepath=str(file),object_types={'MESH'},use_selection=True,colors_type='LINEAR',
        apply_scale_options='FBX_SCALE_ALL',use_space_transform=True,axis_forward='-Z',axis_up='Y',
        bake_space_transform=True,mesh_smooth_type='OFF',use_triangles=True,bake_anim=False)
    print('Exported',file,flush=True)

