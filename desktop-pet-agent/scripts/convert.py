"""Read a trusted FBX inside a fresh Blender process. Write anonymous mesh data only."""
import bpy
from bpy_extras import image_utils
from mathutils import Matrix, Vector
from pathlib import Path
from collections import Counter, defaultdict
import sys, math, struct, json, re, os, zlib, argparse

def arguments():
    p=argparse.ArgumentParser()
    p.add_argument('source',type=Path)
    p.add_argument('destination',type=Path)
    p.add_argument('--front', choices=('front','left','right','back'),default='front')
    p.add_argument('--head',default='auto')
    p.add_argument('--texture-dir',type=Path)
    p.add_argument('--pose',type=int)
    return p.parse_args(sys.argv[sys.argv.index('--')+1:])

def import_file(src, texture_dir):
    if not bpy.app.background or bpy.data.filepath:
        raise RuntimeError('Use an isolated background instance.')
    bpy.ops.wm.read_factory_settings(use_empty=True)
    # Only packaged images or explicit, local base-color dependencies.
    # Do not follow machine-specific drive references or shares from an FBX.
    previous=image_utils.load_image
    def safe_image(filepath,*args,**kw):
        short=os.path.basename(filepath.replace('\\','/'))
        if not short or ':' in short or short in ('.','..'):
            short='missing.png'
        if texture_dir and Path(short).suffix.lower() in {'.png','.jpg','.jpeg','.tga','.tif','.tiff','.bmp','.webp'}:
            path=texture_dir/short
            if path.is_file() and not path.is_symlink() and path.resolve().parent==texture_dir:
                try: return bpy.data.images.load(str(path), check_existing=True)
                except RuntimeError: pass
        blank=bpy.data.images.new(short,width=8,height=8)
        blank.filepath=str(src.parent/'.desktop-pet-missing'/short)
        blank.source='FILE'
        return blank
    try:
        image_utils.load_image=safe_image
        status=bpy.ops.import_scene.fbx(filepath=str(src),use_image_search=False, use_anim=True,
                 use_custom_props=False, use_subsurf=False, automatic_bone_orientation=False)
    finally:
        image_utils.load_image=previous
    if 'FINISHED' not in status:
        raise ValueError('FBX import failed. Use binary FBX with meshes.')

def png_image(img,limit=1536):
    # Re-encode pixel data without path/EXIF metadata.
    if not img.packed_file and (img.source=='GENERATED' or '.desktop-pet-missing' in img.filepath):
        return b''
    w,h=img.size
    if w<=0 or h<=0 or w*h>67108864:
        return b''
    if max(w,h)>limit:
        ratio=limit/max(w,h)
        w=max(1,round(w*ratio));h=max(1,round(h*ratio))
        img.scale(w,h)
    import numpy as np
    vals=np.empty(w*h*4,dtype=np.float32)
    img.pixels.foreach_get(vals)
    vals=vals.reshape(h,w,4)[::-1].copy().clip(0,1)
    rgb=vals[:,:,:3]
    if not img.colorspace_settings.is_data:
        rgb[:]=np.where(rgb<=.0031308,12.92*rgb,1.055*rgb**(1/2.4)-.055)
    out=(vals*255+.5).astype(np.uint8)
    def chunk(tag,data):
        return struct.pack('>I',len(data))+tag+data+struct.pack('>I',zlib.crc32(tag+data)&0xffffffff)
    pixels=b''.join(b'\0'+row.tobytes() for row in out)
    header=struct.pack('>IIBBBBB',w,h,8,6,0,0,0)
    return b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',header)+chunk(b'IDAT',zlib.compress(pixels,4))+chunk(b'IEND',b'')

def rgb(col):
    def convert(x):
        x=max(0,min(1,float(x)))
        return round(255*(x*12.92 if x<=.0031308 else 1.055*x**(1/2.4)-.055))
    return tuple(convert(x) for x in col[:3])

def material_data(m,images,warnings):
    if m is None: return (201,214,210),b''
    col=rgb(m.diffuse_color)
    if not m.node_tree:return col,b''
    bs=next((n for n in m.node_tree.nodes if n.type=='BSDF_PRINCIPLED'),None)
    if not bs:return col,b''
    slot=bs.inputs['Base Color']
    col=rgb(slot.default_value)
    if slot.is_linked:
        t=slot.links[0].from_node
        if t.type=='TEX_IMAGE' and t.image:
            if t.image not in images:
                try: images[t.image]=png_image(t.image)
                except (ValueError,RuntimeError,MemoryError): images[t.image]=b''
            if images[t.image]: return col,images[t.image]
        warnings.add('base_color_unavailable')
    return col,b''

def match_head(name, target):
    if target!='auto':
        return target!='none' and name==target
    n=re.split(r'[:|/]',name.casefold())[-1].strip()
    return bool(re.fullmatch(r'(?:(?:def|mixamorig|j|bip\d*|bone|cc_base|j_bip_c)[ ._-]*)?(?:head|头|頭|头部)(?:[._ -]0*1)?',n))

def export(a):
    src=a.source.resolve(strict=True)
    dest=a.destination.resolve(strict=True)
    if not src.is_file() or src.suffix.lower()!='.fbx' or not dest.is_dir(): raise ValueError('FBX input and destination folder required.')
    import_file(src,a.texture_dir.resolve(strict=True) if a.texture_dir else None)
    scene=bpy.context.scene
    objects=[ob for ob in scene.objects if ob.type=='MESH' and not ob.hide_render and ob.data.polygons]
    if not objects:raise ValueError('The FBX contains no usable mesh.')
    # Import enumeration can vary across processes. Keep draw order and joint IDs stable.
    objects.sort(key=lambda ob:ob.name)
    rigs=sorted((ob for ob in scene.objects if ob.type=='ARMATURE'),key=lambda ob:ob.name)
    actions=[ob.animation_data.action for ob in rigs if ob.animation_data and ob.animation_data.action]
    warnings=set()
    if len(rigs)>1:warnings.add('multiple_rigs')
    start=min((act.frame_range[0] for act in actions),default=1.)
    end=max((act.frame_range[1] for act in actions),default=start)
    scene.frame_set(a.pose if a.pose is not None else math.floor(start))
    bpy.context.view_layer.update()
    angle={'front':0,'back':180,'left':90,'right':-90}[a.front]
    basis=Matrix.Rotation(math.radians(angle),4,'Z')
    axes=Matrix(((1,0,0,0),(0,0,1,0),(0,-1,0,0),(0,0,0,1)))@basis
    deps=bpy.context.evaluated_depsgraph_get()
    # Export evaluated positions at the selected frame, then skin relative to that frame.
    bone_ids={};bases={};heads=[];head_bones=set()
    for arm in rigs:
        for bone in sorted(arm.pose.bones,key=lambda b:b.name):
            key=(arm,bone.name)
            bone_ids[key]=len(bone_ids)+1
            bases[key]=arm.matrix_world@bone.matrix
            if match_head(bone.name,a.head):
                heads.append(key)
                head_bones.add(bone_ids[key])
    if len(bone_ids)>4095:raise ValueError('Too many joints for a desktop preview. Simplify the rig first.')
    if len(heads)==1:
        ar,nm=heads[0]
        head_bones.update(bone_ids[ar,b.name] for b in ar.pose.bones[nm].children_recursive)
    else:
        head_bones.clear()
        if len(heads)>1:warnings.add('ambiguous_head')
    batches=defaultdict(lambda:[[],{},[]]); used=Counter()
    triangles=0;materials={};images={};n_shape=0
    bbox_min=Vector((1e30,)*3);bbox_max=-bbox_min
    for ob in objects:
        if ob.data.shape_keys:n_shape+=max(0,len(ob.data.shape_keys.key_blocks)-1)
        obj=ob.evaluated_get(deps)
        mesh=obj.to_mesh(preserve_all_data_layers=True,depsgraph=deps)
        try:
            mesh.calc_loop_triangles()
            if not mesh.loop_triangles:continue
            arm=ob.find_armature()
            groups={g.index:bone_ids.get((arm,g.name),0) for g in ob.vertex_groups}
            rigid=bone_ids.get((ob.parent,ob.parent_bone),0) if ob.parent_type=='BONE' else 0
            mat=axes@obj.matrix_world
            normal_mat=mat.to_3x3().inverted_safe().transposed()
            flip=mat.to_3x3().determinant()<0
            uv=mesh.uv_layers.active
            points=[]
            for v in mesh.vertices:
                pt=mat@v.co
                if not all(math.isfinite(x) for x in pt):raise ValueError('Nonfinite mesh coordinates.')
                for d in range(3):
                    bbox_min[d]=min(bbox_min[d],pt[d]);bbox_max[d]=max(bbox_max[d],pt[d])
                ws=[(g.weight,groups[g.group]) for g in v.groups if g.weight>.00001 and groups.get(g.group)]
                if len(ws)>4:warnings.add('four_weight_limit')
                ws=sorted(ws,reverse=True)[:4] or [(1.,rigid)]
                total=sum(x for x,_ in ws)
                weights=tuple((i,x/total) for x,i in ws)
                used.update(i for i,_ in weights)
                points.append((tuple(pt),weights))
            normals=mesh.corner_normals
            for tri in mesh.loop_triangles:
                ids=tri.loops[:]
                if flip:ids=ids[::-1]
                m=mesh.materials[tri.material_index] if tri.material_index<len(mesh.materials) else None
                if m not in materials: materials[m]=material_data(m,images,warnings)
                textured=bool(uv and materials[m][1])
                if not uv and materials[m][1]:warnings.add('no_uv')
                batch=batches[m,textured]
                for idx in ids:
                    k=mesh.loops[idx].vertex_index
                    normal=(normal_mat@normals[idx].vector).normalized()
                    tex=uv.data[idx].uv if textured else (0.,0.)
                    key=(points[k][0],tuple(round(x,5) for x in normal),(float(tex[0]),1.-float(tex[1])),points[k][1])
                    if key not in batch[1]:
                        batch[1][key]=len(batch[0]);batch[0].append(key)
                    batch[2].append(batch[1][key])
                triangles+=1
        finally:obj.to_mesh_clear()
    if not triangles:raise ValueError('The FBX contains no triangles.')
    if triangles>120000:warnings.add('dense_mesh')
    center=(bbox_max+bbox_min)*.5
    size=bbox_max-bbox_min
    scale=max(size.y,size.x/1.06,size.z*.85)
    if not math.isfinite(scale) or scale<1e-8:raise ValueError('Model has no measurable extent.')
    norm=Matrix.Scale(1/scale,4)@Matrix.Translation(-center)
    X=norm@axes
    head=(0.,0.,0.)
    if not any(i in used for i in head_bones) or all(i in head_bones for i in used):
        head_bones.clear()
    if head_bones:
        head=tuple(X@bases[heads[0]].translation)
        if not all(abs(v)<.9 for v in head):
            head_bones.clear();warnings.add('head_pivot_outside')
    if rigs and not head_bones:warnings.add('no_separate_head')
    ids=[0]+sorted(i for i in used if i)
    remap={i:j for j,i in enumerate(ids)}
    active_keys=[k for k in bone_ids if bone_ids[k] in remap]
    frames=[];seconds=0
    I=Matrix.Identity(4)
    if actions and active_keys and end>start and a.pose is None:
        fps=scene.render.fps/scene.render.fps_base
        last=min(end,start+fps*4.)
        if last<end:warnings.add('clip_trimmed')
        seconds=(last-start)/fps
        count=min(81,max(2,math.ceil(seconds*18)+1));motion=False;safe=True
        for j in range(count):
            frame=start+(last-start)*j/(count-1)
            scene.frame_set(math.floor(frame),subframe=frame-math.floor(frame))
            mats=[I]
            for key in active_keys:
                ar,nm=key
                tr=X@(ar.matrix_world@ar.pose.bones[nm].matrix)@bases[key].inverted_safe()@X.inverted_safe()
                if any(not math.isfinite(v) for row in tr for v in row) or tr.translation.length>1.5:safe=False
                if max(abs(tr[r][c]-I[r][c]) for r in range(3) for c in range(4))>.0002:motion=True
                mats.append(tr)
            frames.append(mats)
        if not safe or not motion:
            frames=[];seconds=0;warnings.add('clip_not_suitable')
    if bpy.data.actions and not frames:warnings.add('no_playable_skeletal_clip')
    if n_shape:warnings.add('morphs_frozen')
    report={'format':1,'input':'binary FBX','meshes':len(objects),'triangles':triangles,'materials':len(batches),
       'textures':sum(1 for b in images.values() if b),'armatures':len(rigs),'bones':len(bone_ids),
       'weighted_bones':len(ids)-1,'head_tracking':bool(head_bones),'actions_found':len(bpy.data.actions),
       'clip_samples':len(frames),'clip_seconds':round(seconds,3),'shape_keys':n_shape,'front':a.front,
       'mode':'skeletal' if frames or head_bones else 'whole-body','warnings':sorted(warnings)}
    with (dest/'body.pet').open('xb') as f:
        w=lambda fmt,*args:f.write(struct.pack('<'+fmt,*args))
        f.write(b'DPA1')
        w('iif3ffi',len(ids),len(frames),seconds,*head,size.y/scale,len(batches))
        f.write(bytes(int(i in head_bones) for i in ids))
        for frame in frames:
            for matrix in frame:w('12f',*(matrix[r][c] for r in range(3) for c in range(4)))
        for (m,tex),(verts,_,indices) in batches.items():
            color,png=materials[m]
            if not tex:png=b''
            w('3Bi',*color,len(png));f.write(png)
            w('ii',len(verts),len(indices))
            for point,normal,uv,weights in verts:
                weights=weights+((0,0.),)*(4-len(weights))
                w('8f4H4f',*(norm@Vector(point)),*normal,*uv,*(remap[i] for i,_ in weights),*(v for _,v in weights))
            from array import array
            array('I',indices).tofile(f)
    (dest/'report.json').write_text(json.dumps(report,indent=2,ensure_ascii=False),encoding='utf-8')
    print('PET_REPORT',json.dumps(report))

if __name__=='__main__':
    export(arguments())
