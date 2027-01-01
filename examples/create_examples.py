"""Build original, self-contained example files in a new demo folder with Blender --background."""
import math, sys
from math import sin, cos, pi
from pathlib import Path
import bpy
from mathutils import Vector
from mathutils import Euler

base = Path(sys.argv[sys.argv.index('--')+1]).resolve()
base.mkdir(parents=True, exist_ok=True)

def color(c):
    return tuple(((int(c[t:t+2],16)/255+.055)/1.055)**2.4 for t in [0,2,4]) + (1,)

def new():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    global materials, head_objects, parts
    materials={}; head_objects=set(); parts=[]

def mat(c):
    if c not in materials:
        m=bpy.data.materials.new('Pigment'+c)
        m.diffuse_color=color(c)
        m.use_nodes=True
        bs=m.node_tree.nodes.get('Principled BSDF')
        bs.inputs['Base Color'].default_value=color(c)
        bs.inputs['Roughness'].default_value=.76
        materials[c]=m
    return materials[c]

def shape(n,p,s,c,h=False,rot=(0,0,0),expo=1.,res=24,custom=None):
    # A continuous rounded profile with single poles.
    def sp(x):return math.copysign(abs(x)**expo,x)
    R=Euler(rot).to_matrix()
    def v(a,b):
        d=Vector((sp(cos(a))*sp(cos(b)),sp(cos(a))*sp(sin(b)),sp(sin(a))))
        if custom: d=Vector(custom(*d))
        return tuple(R@Vector((s[0]*d.x,s[1]*d.y,s[2]*d.z))+Vector(p))
    rings=res//2
    pts=[v(-pi/2,0)]+[v(pi*(j/rings-.5),2*pi*k/res) for j in range(1,rings) for k in range(res)]+[v(pi/2,0)]
    faces=[]
    for k in range(res):
        a=k+1;b=(k+1)%res+1
        faces.append((0,b,a))
        for j in range(rings-2):
            t=j*res
            faces.append((a+t,b+t,b+t+res,a+t+res))
        t=(rings-2)*res
        faces.append((a+t,b+t,len(pts)-1))
    return mesh(n,pts,faces,c,h)

def mesh(n,v,f,c,h):
    m=bpy.data.meshes.new(n);m.from_pydata(v,[],f);m.update()
    for q in m.polygons:q.use_smooth=True
    o=bpy.data.objects.new(n,m);bpy.context.collection.objects.link(o)
    o.data.materials.append(mat(c))
    if h:head_objects.add(o)
    parts.append(o)
    return o

def curve(n,points,r,c,h=False):
    cu=bpy.data.curves.new(n,'CURVE');cu.dimensions='3D';cu.resolution_u=12;cu.bevel_depth=r;cu.bevel_resolution=3;cu.use_fill_caps=True
    sp=cu.splines.new('BEZIER');sp.bezier_points.add(len(points)-1)
    for b,p in zip(sp.bezier_points,points):
        b.co=p;b.handle_left_type=b.handle_right_type='AUTO'
    o=bpy.data.objects.new(n,cu);bpy.context.collection.objects.link(o)
    bpy.context.view_layer.objects.active=o;o.select_set(True)
    bpy.ops.object.convert(target='MESH');o=bpy.context.object
    o.select_set(False);o.data.materials.append(mat(c));parts.append(o)
    if h:head_objects.add(o)
    for p in (points[0],points[-1]):shape(n+'Edge',p,(r,r,r),c,h,res=12)

def rig():
    data=bpy.data.armatures.new('Stem')
    arm=bpy.data.objects.new('Stem',data);bpy.context.collection.objects.link(arm)
    bpy.context.view_layer.objects.active=arm;arm.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    root=data.edit_bones.new('Root');root.head=(0,0,0);root.tail=(0,0,.76)
    head=data.edit_bones.new('Head');head.head=(0,0,.76);head.tail=(0,0,1.69);head.parent=root;head.use_connect=True
    bpy.ops.object.mode_set(mode='OBJECT')
    for ob in parts:
        ob.parent=arm
        g=ob.vertex_groups.new(name='Head' if ob in head_objects else 'Root')
        g.add(range(len(ob.data.vertices)),1.,'REPLACE')
        ob.modifiers.new('Skin','ARMATURE').object=arm
    bone=arm.pose.bones['Head'];bone.rotation_mode='XYZ'
    for f,yaw,tip,bow in [(1,0,0,0),(8,12,-6,1),(15,16,-8,7),(19,17,-8,0),(28,-12,5,1),(36,-15,7,0),(44,0,0,0)]:
        bone.rotation_euler=Euler(tuple(map(math.radians,(bow,yaw,tip))))
        bone.keyframe_insert(data_path='rotation_euler',frame=f)
    bpy.context.scene.frame_start=1;bpy.context.scene.frame_end=44
    bpy.context.scene.frame_set(1)

def save(filename,animated=False,embed=False):
    file=base/filename
    if file.exists():raise FileExistsError(file)
    bpy.ops.export_scene.fbx(filepath=str(file),add_leaf_bones=False,
        path_mode='COPY' if embed else 'STRIP',embed_textures=embed,bake_anim=animated,
        bake_anim_use_all_actions=False,bake_anim_use_nla_strips=False,
        use_custom_props=False,use_metadata=False,object_types={'ARMATURE','MESH'},axis_forward='-Z', axis_up='Y')

new()
blue='156C70'; ink='123D46'; grass='5EBC75'; sun='FFB435'; cream='FFF1CD'; light='AFEAAB'
shape('Body',(0,.04,.523),(.50,.398,.485),blue,expo=.87,res=36)
shape('Belly',(0,-.213,.5),(.406,.21,.36),cream,expo=.9,res=32)
for i in [-1,1]:
    shape('Boot',(i*.267,-.107,.139),(.204,.253,.139),ink,expo=.77)
    shape('Arm',(i*.526,-.008,.516),(.143,.155,.267),blue,rot=(.22,-i*.40,0),expo=.93)
    shape('Glove',(i*.58,-.055,.37),(.14,.156,.14),'85CEC1')
shape('Collar',(0,0,.815),(.564,.485,.154),'F2764F',expo=.77)
shape('Pin',(0,-.494,.799),(.105,.043,.105),sun)
shape('PinLight',(-.026,-.536,.832),(.027,.011,.026),'FFF6BF',res=12)
shape('Hood',(0,.008,1.401),(.841,.635,.652),blue,True,expo=.765,res=48)
for i in [-1,1]:
    shape('Pod',(i*.796,.015,1.329),(.145,.225,.224),ink,True,expo=.76)
    shape('Pad',(i*.882,.006,1.328),(.086,.173,.163),sun,True,expo=.73)
shape('Face',(0,-.402,1.357),(.744,.306,.542),cream,True,expo=.81,res=48)
for i in [-1,1]:
    x=i*.272
    shape('Eye',(x,-.687,1.395),(.072,.050,.112),ink,True,rot=(0,0,i*.13),res=24)
    shape('Glint',(x-.014,-.727,1.437),(.018,.011,.024),'FFFFFF',True,res=12)
    shape('Blush',(i*.455,-.641,1.263),(.106,.031,.053),'FF9781',True,rot=(0,0,i*.35),res=24)
curve('Smile',[(-.084,-.709,1.322),(.0,-.713,1.276),(.084,-.709,1.322)],.018,ink,True)
curve('Antenna',[(0,0,2.007),(-.02,.0,2.158),(.007,0,2.268)],.042,ink,True)
shape('LeafLeft',(-.205,.012,2.28),(.282,.118,.116),grass,True,rot=(.22,.49,0),custom=lambda x,y,z:(x,y*(1-.23*x),z+.29*x*x))
shape('LeafRight',(.19,0,2.358),(.328,.158,.128),light,True,rot=(.17,-.72,0),custom=lambda x,y,z:(x,y*(1-.25*x),z+.19*x*x))
shape('Seed',(0,-.006,2.064),(.128,.119,.057),sun,True)
rig();save('Sprout.fbx',True)
new()
gold='FFAF32';brown='703F2B';cream='FFF0CC'
shape('Pear',(0,.03,.77),(.834,.656,.773),gold,expo=.95,res=48,custom=lambda x,y,z:(x*(1-.16*z),y,z))
shape('Chest',(0,-.365,.644),(.618,.332,.531),cream,expo=.92,res=38)
for i in [-1,1]:
    shape('Foot',(i*.307,-.2,.105),(.22,.248,.105),'CD622B',expo=.77)
    shape('Wing',(i*.747,-.026,.642),(.197,.389,.291),'F68329',rot=(.22,-i*.17,0))
    shape('Eye',(i*.238,-.659,.84),(.064,.044,.083),brown,res=20)
    shape('Glint',(i*.238-.013,-.699,.862),(.015,.010,.018),'FFFFFF',res=12)
    shape('Cheek',(i*.415,-.622,.701),(.094,.029,.045),'F68B75',rot=(0,0,i*.45))
shape('Bill',(0,-.723,.724),(.118,.119,.061),'F26924',expo=.85)
shape('Crest',(0,0,1.541),(.094,.092,.203),'D75E34',rot=(-.42,.36,.16))
shape('CrestSmall',(.134,.022,1.512),(.082,.089,.148),'EA722D',rot=(-.16,.68,.16))
save('Pip.fbx')

