import bpy,sys,numpy as np
from collections import defaultdict,Counter
import os; MODEL,S=map(os.path.abspath,sys.argv[-2:])
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=MODEL+"/Manato.fbx")
o=bpy.data.objects['Body']; me=o.data; M=o.matrix_world
co=np.array([M@v.co for v in me.vertices]); uv=me.uv_layers[0].data
comp=np.load(S+"/comp.npy")
# UV islands (raw vertex connectivity; seams split vertices)
par=list(range(len(co)))
def f(a):
    while par[a]!=a: par[a]=par[par[a]]; a=par[a]
    return a
for p in me.polygons:
    v=p.vertices
    for a in v[1:]: par[f(a)]=f(v[0])
isl=defaultdict(list)
for p in me.polygons: isl[f(p.vertices[0])].append(p.index)
im=bpy.data.images.load(MODEL+"/Textures/Body_Diffuse.png"); a=np.empty(2048*2048*4,np.float32); im.pixels.foreach_get(a); T=a.reshape(2048,2048,4)
gn=[g.name for g in o.vertex_groups]
out=np.zeros(len(me.polygons),int)
rows=sorted([v for v in isl.values() if comp[v[0]] in(0,3)],key=lambda v:-len(v))
for i,ps in enumerate(rows,1):
    for p in ps: out[p]=i
    vs=list({v for p in ps for v in me.polygons[p].vertices}); c=co[vs]; bc=Counter()
    for v in vs:
        for g in me.vertices[v].groups: bc[gn[g.group]]+=g.weight
    u=np.array([np.mean([uv[l].uv for l in me.polygons[p].loop_indices],0) for p in ps]); 
    col=np.mean([T[int(y%1*2047),int(x%1*2047),:3] for x,y in u],0)
    if i<=40: print(f"I{i} c{comp[ps[0]]} n={len(ps)} lo={[round(float(x),2) for x in c.min(0)]} hi={[round(float(x),2) for x in c.max(0)]} uv={[int(900*x) for x in (u[:,0].min(),1-u[:,1].max(),u[:,0].max(),1-u[:,1].min())]} rgb={[int(255*x) for x in col]} {[b for b,_ in bc.most_common(2)]}")
np.save(S+"/isl.npy",out)
arm=[x for x in bpy.data.objects if x.type=='ARMATURE'][0]
for b in arm.data.bones:
    if any(k in b.name for k in('Spine','Neck','Clavicle','UpperArm','Forearm','Hand','Thigh','Calf','Foot','Pelvis','Head','胸')) and 'Twist' not in b.name:
        h=arm.matrix_world@b.head_local; print("B",b.name,[round(float(x),3) for x in h])
