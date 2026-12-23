import bpy,sys,numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import os; MODEL,S=map(os.path.abspath,sys.argv[-2:])
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.fbx(filepath=MODEL+"/Manato.fbx")
o=bpy.data.objects['Body']; me=o.data; isl=np.load(S+"/isl.npy"); comp=np.load(S+"/comp.npy")
co=[o.matrix_world@v.co for v in me.vertices]
def tree(ids,c=0): return BVHTree.FromPolygons(co,[tuple(p.vertices) for p in me.polygons if comp[p.index]==c and isl[p.index] in ids])
ids0=sorted(set(isl[comp==0])); print("T islands",ids0)
LU,LF,LH=[Vector(v) for v in((.231,.025,1.507),(.413,.036,1.346),(.584,-.006,1.194))]
allc=BVHTree.FromPolygons(co,[tuple(p.vertices) for p in me.polygons if comp[p.index]==0])
NT=48; th=np.arange(NT)*2*np.pi/NT
# arms: rays from the bone axis outward; angle 0 = front (-Y), pi/2 = up/out
def arm(sx):
    out=[]
    for a,b,n in((LU,LF,24),(LF,LH,24)):
        for k in range(n):
            t=k/n; p=a.lerp(b,t); d=(b-a).normalized(); fr=Vector((0,-1,0)); fr=(fr-d*fr.dot(d)).normalized(); s=d.cross(fr)
            if s.z<0: s=-s
            r=[]
            for q in th:
                v=fr*np.cos(q)+s*np.sin(q); m=lambda u:Vector((u.x*sx,u.y,u.z)); h=allc.ray_cast(m(p),m(v),.2); r.append(h[3] if h[0] else np.nan)
            out.append(r)
    return np.array(out)
R=arm(-1); L=arm(1); np.save(S+"/hull_arm.npy",np.stack([R,L]))
for nm,q in(("right",R),("left",L)):
    print("T arm",nm,"front",np.round(q[::4,0],3),"\nT  up",np.round(q[::4,12],3),"\nT  back",np.round(q[::4,24],3),"\nT  down",np.round(q[::4,36],3))
zs=np.arange(1.04,1.66,.01); T=[]
for z in zs:
    r=[]
    for q in th:   # angle 0 = front, pi/2 = +x
        v=Vector((np.sin(q),-np.cos(q),0)); h=allc.ray_cast(Vector((0,-.01,z)),v,.6); r.append(h[3] if h[0] else np.nan)
    T.append(r)
T=np.array(T); np.save(S+"/hull_torso.npy",T)
for i in range(0,len(zs),4): print("T z%.2f"%zs[i],"front %.3f fd %.3f side %.3f bd %.3f back %.3f"%tuple(T[i,k] for k in(0,6,12,18,24)))
