
import bpy, bmesh, math, os
from mathutils import Vector, Quaternion
K = 1.72
def clear(prefix):
    for o in list(bpy.data.objects):
        if o.name.startswith(prefix): bpy.data.objects.remove(o, do_unlink=True)
def meta(name, ells, caps, res=0.012):
    mb = bpy.data.metaballs.new(name); mb.resolution = res; mb.threshold = 0.6
    mo = bpy.data.objects.new(name, mb); bpy.context.collection.objects.link(mo)
    for p, s, pitch in ells:
        e = mb.elements.new(type='ELLIPSOID'); e.co = p; e.size_x, e.size_y, e.size_z = s; e.radius = K; e.stiffness = 2
        e.rotation = Quaternion((1,0,0), math.radians(pitch))
    for a, b, r in caps:
        a=Vector(a); b=Vector(b); d=b-a
        e = mb.elements.new(type='CAPSULE'); e.co=(a+b)/2; e.radius=r*K; e.size_x=d.length/2; e.stiffness=2
        e.rotation = Vector((1,0,0)).rotation_difference(d.normalized())
    return mo
def skin(name, chains):
    V=[];E=[];R=[];roots=[]
    for ch in chains:
        s=len(V); roots.append(s)
        for i,(p,r) in enumerate(ch):
            V.append(p); R.append(r if isinstance(r,tuple) else (r,r))
            if i: E.append((s+i-1,s+i))
    me=bpy.data.meshes.new(name); me.from_pydata(V,E,[])
    ob=bpy.data.objects.new(name,me); bpy.context.collection.objects.link(ob)
    sk=ob.modifiers.new("Skin",'SKIN'); sk.use_smooth_shade=True
    for i,r in enumerate(R): me.skin_vertices[0].data[i].radius=r
    for i in roots: me.skin_vertices[0].data[i].use_root=True
    ob.modifiers.new("Sub",'SUBSURF').levels=2
    return ob
def fuse(name, objs, voxel=0.009, smooth=25, ratio=0.32):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active=objs[0]
    bpy.ops.object.convert(target='MESH')
    sel=list(bpy.context.selected_objects); bpy.context.view_layer.objects.active=sel[0]
    bpy.ops.object.join(); d=bpy.context.view_layer.objects.active; d.name=name
    rm=d.modifiers.new("R",'REMESH'); rm.mode='VOXEL'; rm.voxel_size=voxel; bpy.ops.object.modifier_apply(modifier="R")
    sm=d.modifiers.new("S",'CORRECTIVE_SMOOTH'); sm.factor=1; sm.iterations=smooth; sm.smooth_type='SIMPLE'; sm.use_only_smooth=True
    bpy.ops.object.modifier_apply(modifier="S")
    dc=d.modifiers.new("D",'DECIMATE'); dc.ratio=ratio; bpy.ops.object.modifier_apply(modifier="D")
    bpy.ops.object.shade_smooth()
    return d
def mat(n,c,rough=0.8):
    m=bpy.data.materials.get(n) or bpy.data.materials.new(n); m.use_nodes=True
    b=m.node_tree.nodes["Principled BSDF"]; b.inputs["Base Color"].default_value=(*c,1); b.inputs["Roughness"].default_value=rough
    return m
def ball(n,p,s,m,rot=(0,0,0)):
    bm=bmesh.new(); bmesh.ops.create_uvsphere(bm,u_segments=16,v_segments=10,radius=1)
    me=bpy.data.meshes.new(n); bm.to_mesh(me); bm.free()
    o=bpy.data.objects.new(n,me); bpy.context.collection.objects.link(o); o.location=p; o.scale=s; o.rotation_euler=rot; o.data.materials.append(m); return o
def rig(name, mesh, bones, parts):
    arm=bpy.data.armatures.new(name+"Rig"); ao=bpy.data.objects.new(name+"Rig",arm); bpy.context.collection.objects.link(ao)
    bpy.ops.object.select_all(action='DESELECT'); ao.select_set(True); bpy.context.view_layer.objects.active=ao
    bpy.ops.object.mode_set(mode='EDIT')
    for n,h,t,par,conn in bones:
        b=arm.edit_bones.new(n); b.head=h; b.tail=t; b.roll=0
        if par: b.parent=arm.edit_bones[par]; b.use_connect=conn
    bpy.ops.object.mode_set(mode='OBJECT')
    bpy.ops.object.select_all(action='DESELECT'); mesh.select_set(True); ao.select_set(True); bpy.context.view_layer.objects.active=ao
    bpy.ops.object.parent_set(type='ARMATURE_AUTO')
    for o,bn in parts:
        g=o.vertex_groups.new(name=bn); g.add(list(range(len(o.data.vertices))),1.0,'REPLACE')
    if parts:
        bpy.ops.object.select_all(action='DESELECT')
        for o,_ in parts: o.select_set(True)
        mesh.select_set(True); bpy.context.view_layer.objects.active=mesh
        bpy.ops.object.join()
    return ao
def quad_bones(body, neck, head, tail, fl, rl):
    # fl/rl: (x, hipTop, knee, foot) points for the left side; mirrored for right
    B=[("Body",body[0],body[1],None,False),("Neck",neck[0],neck[1],"Body",False),("Head",head[0],head[1],"Neck",False),("Tail",tail[0],tail[1],"Body",False)]
    for s,sx in (("L",1),("R",-1)):
        for tag,(a,k,f) in (("F",fl),("R",rl)):
            A=(a[0]*sx,a[1],a[2]); Kp=(k[0]*sx,k[1],k[2]); Fp=(f[0]*sx,f[1],f[2])
            B.append(("Hip_"+tag+s,A,Kp,"Body",False)); B.append(("Knee_"+tag+s,Kp,Fp,"Hip_"+tag+s,True))
    return B
def export(name, mesh, ao):
    bpy.ops.object.select_all(action='DESELECT'); mesh.select_set(True); bpy.context.view_layer.objects.active=mesh
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.003); bpy.ops.object.mode_set(mode='OBJECT')
    out=r"D:\Games\WandererUnity\Assets\Wanderer\Models\Animals"; os.makedirs(out,exist_ok=True)
    bpy.ops.object.select_all(action='DESELECT'); mesh.select_set(True); ao.select_set(True)
    bpy.ops.export_scene.fbx(filepath=out+"\\"+name+".fbx", use_selection=True, object_types={'ARMATURE','MESH'},
        apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=True,
        add_leaf_bones=False, bake_anim=False, use_armature_deform_only=True)
    return os.path.getsize(out+"\\"+name+".fbx")
