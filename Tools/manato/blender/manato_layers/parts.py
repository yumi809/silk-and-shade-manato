import bpy,bmesh,sys,numpy as np,json
from collections import Counter,defaultdict
import os; MODEL,S=map(os.path.abspath,sys.argv[-2:])
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=MODEL+"/Manato.fbx")
for o in bpy.data.objects: print("OBJ",o.type,o.name,len(o.data.vertices) if o.type=='MESH' else '',o.scale[:],[m.name for m in o.data.materials] if o.type=='MESH' else '')
o=[x for x in bpy.data.objects if x.type=='MESH' and x.name.startswith('Body')][0]
me=o.data; M=o.matrix_world
co=np.array([M@v.co for v in me.vertices])
key={}; rep=np.zeros(len(co),int)
for i,c in enumerate(co):
    k=tuple(np.round(c,5)); rep[i]=key.setdefault(k,i)
par=list(range(len(co)))
def f(a):
    while par[a]!=a: par[a]=par[par[a]]; a=par[a]
    return a
for p in me.polygons:
    v=[rep[i] for i in p.vertices]
    for a in v[1:]: par[f(a)]=f(v[0])
img={}
for n in('Body','Dress','Hair'):
    im=bpy.data.images.load(MODEL+f"/Textures/{n}_Diffuse.png"); a=np.empty(im.size[0]*im.size[1]*4,np.float32); im.pixels.foreach_get(a); img[n]=a.reshape(im.size[1],im.size[0],4)
uv=me.uv_layers[0].data; comp=defaultdict(list)
for p in me.polygons: comp[(p.material_index,f(rep[p.vertices[0]]))].append(p.index)
gn=[g.name for g in o.vertex_groups]
rows=sorted(comp.items(),key=lambda k:-len(k[1]))
print("NCOMP",len(rows)); ids={}
for ci,((m,_),ps) in enumerate(rows):
    vs={v for p in ps for v in me.polygons[p].vertices}; c=co[list(vs)]
    bc=Counter()
    for v in vs:
        for g in me.vertices[v].groups: bc[gn[g.group]]+=g.weight
    mat=me.materials[m].name; t=img['Hair' if 'Hair' in mat else 'Dress' if 'Dress' in mat else 'Body']; h,w=t.shape[:2]
    cols=[]
    for p in ps[:400]:
        u=np.mean([uv[l].uv for l in me.polygons[p].loop_indices],0)%1; cols.append(t[int(u[1]*(h-1)),int(u[0]*(w-1)),:3])
    if ci<75: print(f"C{ci} {mat} tris={len(ps)} lo={np.round(c.min(0),2).tolist()} hi={np.round(c.max(0),2).tolist()} rgb={np.round(np.mean(cols,0)*255).astype(int).tolist()} bones={[b for b,_ in bc.most_common(3)]}")
    for p in ps: ids[p]=ci
np.save(S+"/comp.npy",np.array([ids[p.index] for p in me.polygons]))
