import bpy,sys,numpy as np,openvdb as vdb,math
from mathutils import Vector
import os; MODEL,S=map(os.path.abspath,sys.argv[-2:]); h=.005
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=MODEL+"/Manato.fbx")
o=bpy.data.objects['Body']; me=o.data
isl=np.load(S+"/isl.npy"); comp=np.load(S+"/comp.npy")
lo=np.array([-.66,-.22,1.04]); n=np.array([265,100,140])
X,Y,Z=np.meshgrid(*[lo[i]+h*np.arange(n[i]) for i in range(3)],indexing='ij'); X=X.astype(np.float32);Y=Y.astype(np.float32);Z=Z.astype(np.float32); A=abs(X)
def smin(a,b,k): t=np.clip(.5+.5*(b-a)/k,0,1); return b*(1-t)+a*t-k*t*(1-t)
def ell(c,r,ax=None):
    P=[A-c[0],Y-c[1],Z-c[2]]
    if ax is not None:
        a=np.array(ax,float);a/=np.linalg.norm(a); f=np.array([0,-1,0.]); f=f-a*(f@a); f/=np.linalg.norm(f); s=np.cross(a,f)
        P=[sum(P[i]*v[i] for i in range(3)) for v in(a,f,s)]
    k0=np.sqrt(sum((P[i]/r[i])**2 for i in range(3))); k1=np.sqrt(sum((P[i]/r[i]**2)**2 for i in range(3)))
    return k0*(k0-1)/np.maximum(k1,1e-6)
def cap(a,b,ra,rb):
    a=np.array(a);b=np.array(b);d=b-a;t=np.clip(((A-a[0])*d[0]+(Y-a[1])*d[1]+(Z-a[2])*d[2])/(d@d),0,1)
    return np.sqrt((A-a[0]-t*d[0])**2+(Y-a[1]-t*d[1])**2+(Z-a[2]-t*d[2])**2)-(ra+(rb-ra)*t)

def gs(a,sg,ax,mode):
    r=int(3*sg)+1; k=np.exp(-.5*(np.arange(-r,r+1)/sg)**2); k/=k.sum(); pad=[(0,0)]*a.ndim; pad[ax]=(r,r); q=np.pad(a,pad,mode)
    return np.apply_along_axis(lambda v:np.convolve(v,k,'valid'),ax,q)
def fill(a):
    a=a.copy()
    for r in a:
        m=np.isnan(r)
        if m.any() and not m.all(): i=np.arange(len(r)); r[m]=np.interp(i[m],i[~m],r[~m],period=len(r))
    return a
NT=48; TH=2*np.pi/NT
def polar(R,s,th):      # R[station,angle], s in station units, th in radians
    s=np.clip(s,0,R.shape[0]-1.001); i=s.astype(int); u=s-i; t=(th/TH)%NT; j=t.astype(int)%NT; v=t-np.floor(t); j2=(j+1)%NT
    return (R[i,j]*(1-v)+R[i,j2]*v)*(1-u)+(R[i+1,j]*(1-v)+R[i+1,j2]*v)*u
# --- torso radii: the game's own jacket between waist and armpit, trousers waistband below, neck and shoulders above
T=np.load(S+"/hull_torso.npy"); zs=np.arange(1.04,1.66,.01); ang=np.arange(NT)*TH
T=np.nanmean(np.stack([T,T[:,(-np.arange(NT))%NT]]),0); T[T>.24]=np.nan
def oval(w,yf,yb,p):    # radius of a superellipse seen from (0,-.01)
    out=[]
    for q in ang:
        r=np.linspace(0,.3,601); x=r*np.sin(q); y=-.01-r*np.cos(q); c=(yf+yb)/2; d=(yb-yf)/2; k=(abs(x)/w)**p+(abs(y-c)/d)**p; out.append(r[np.argmax(k>1)])
    return np.array(out)
ZT=np.arange(1.04,1.78,.01); RT=np.zeros((len(ZT),NT))
low=np.array([[1.04,.160,-.118,.100],[1.10,.152,-.118,.092],[1.16,.137,-.116,.070],[1.20,.131,-.117,.064],[1.25,.128,-.119,.060]])
top=np.array([[1.46,.186,-.112,.122],[1.50,.180,-.098,.128],[1.54,.150,-.072,.126],[1.58,.098,-.040,.112],[1.61,.070,-.022,.098],[1.65,.060,-.018,.088],[1.77,.058,-.020,.084]])
for i,z in enumerate(ZT):
    lw=oval(*[np.interp(z,low[:,0],low[:,k]) for k in(1,2,3)],2.35); tp=oval(*[np.interp(z,top[:,0],top[:,k]) for k in(1,2,3)],2.3)
    k=int(round((z-1.04)/.01)); hl=fill(T[k:k+1])[0]*.945 if 1.23<z<1.53 else tp
    hl=np.minimum(hl,.198)
    u=np.clip((z-1.22)/.06,0,1); v=np.clip((z-1.42)/.08,0,1); RT[i]=lw*(1-u)+(hl*(1-v)+tp*v)*u
RT=gs(gs(RT,1.8,0,'edge'),1.6,1,'wrap')
# --- arm radii: mean of both sleeves, slimmer than the cloth, down to the wrist
H=np.load(S+"/hull_arm.npy"); H[(H<.03)|(H>.125)]=np.nan; H=fill(np.nanmean(H,0))
n_=np.arange(48)/24.; sh=np.interp(n_,[0,.5,1,1.5,2],[.865,.86,.865,.855,.83])[:,None]; RA=gs(gs(H*sh,2.4,0,'edge'),2.2,1,'wrap'); wr=np.clip((n_-1.35)/.38,0,1)[:,None]; wr=wr*wr*(3-2*wr); RA=RA*(1-wr)+np.interp(n_,[1.74,1.92],[.0372,.0285])[:,None]*wr
LU,LF,LH=np.array([.231,.025,1.507]),np.array([.413,.036,1.346]),np.array([.584,-.006,1.194])
def frame(a,b):
    d=(b-a)/np.linalg.norm(b-a); f_=np.array([0,-1.,0]); f_-=d*(f_@d); f_/=np.linalg.norm(f_); s_=np.cross(d,f_); s_=s_ if s_[2]>0 else -s_; return d,f_,s_,np.linalg.norm(b-a)
FU,FL=frame(LU,LF),frame(LF,LH)
def arms(x,y,z):        # distance to the arm, place along it (0..2) and angle (0 front, pi/2 up)
    res=[]
    for k,(o_,fr) in enumerate(((LU,FU),(LF,FL))):
        q=[x-o_[0],y-o_[1],z-o_[2]]; l=sum(q[i]*fr[0][i] for i in range(3)); u=sum(q[i]*fr[1][i] for i in range(3)); v=sum(q[i]*fr[2][i] for i in range(3)); t=l/fr[3]; rho=np.sqrt(u*u+v*v); th=np.arctan2(v,u)
        R=polar(RA,(np.clip(t,0,1)+k)*24,th); over=np.maximum(np.maximum(-l,l-fr[3]),0) if k==0 else np.maximum(-l,0)
        d=np.where(over>0,(np.sqrt((rho/R)**2+(over/.075)**2)-1)*R,rho-R); res.append((d,np.clip(t,0,1)+k,th))
    a_,b_=res; w=a_[0]<b_[0]; return smin(a_[0],b_[0],.02),np.where(w,a_[1],b_[1]),np.where(w,a_[2],b_[2])
def seg(px,pz,pts):
    d=np.full(px.shape,9.,np.float32)
    for (ax,az),(bx,bz) in zip(pts[:-1],pts[1:]):
        vx,vz=bx-ax,bz-az; t=np.clip(((px-ax)*vx+(pz-az)*vz)/(vx*vx+vz*vz),0,1); d=np.minimum(d,np.hypot(px-ax-t*vx,pz-az-t*vz))
    return d
def curve(pts,n=6):     # Catmull-Rom through the points
    P=np.array(pts,float); P=np.vstack([2*P[0]-P[1],P,2*P[-1]-P[-2]]); o_=[]
    for i in range(1,len(P)-2):
        for t in np.linspace(0,1,n,endpoint=False): a,b,c,d=P[i-1:i+3]; o_.append(.5*(2*b+(c-a)*t+(2*a-5*b+4*c-d)*t*t+(3*b-a-3*c+d)*t**3))
    return o_+[P[-2]]
# (side, points in x,z, depth, radius, ink)
G=[(-1,[(0,1.505),(0,1.41),(0,1.30),(0,1.205)],.0065,.0095,.35),
   (-1,curve([(.004,1.408),(.040,1.392),(.090,1.386),(.135,1.402),(.170,1.440)]),.0080,.0095,1.),
   (-1,curve([(.070,1.372),(.074,1.32),(.066,1.25),(.048,1.185)]),.0050,.0110,.15),
   (-1,[(.008,1.338),(.052,1.344)],.0040,.0085,.55),(-1,[(.008,1.290),(.054,1.293)],.0040,.0085,.55),(-1,[(.008,1.243),(.050,1.245)],.0036,.0085,.45),
   (-1,curve([(.128,1.215),(.105,1.187),(.080,1.150)]),.0045,.0090,.7),
   (-1,curve([(.146,1.378),(.128,1.366),(.112,1.360)]),.0032,.0070,.45),(-1,curve([(.139,1.346),(.122,1.333),(.106,1.328)]),.0032,.0070,.42),(-1,curve([(.132,1.314),(.116,1.301),(.102,1.296)]),.0028,.0070,.36),
   (-1,curve([(.118,1.565),(.158,1.530),(.182,1.480),(.186,1.440)]),.0045,.0120,.0),
   (1,[(0,1.60),(0,1.42),(0,1.20)],.0085,.0125,.40),
   (1,curve([(.060,1.545),(.052,1.480),(.066,1.415),(.110,1.398)]),.0050,.0130,.25),
   (1,curve([(.150,1.505),(.120,1.480),(.080,1.490)]),.0035,.0130,.0),
   (1,curve([(.036,1.225),(.075,1.262),(.120,1.330),(.150,1.400)]),.0050,.0130,.20)]
# (side, x, z, rx, rz, tilt, height)
BU=[(-1,.088,1.452,.080,.054,.18,.0135),(-1,.034,1.365,.026,.017,0,.0050),(-1,.034,1.316,.028,.019,0,.0060),(-1,.034,1.268,.028,.019,0,.0058),(-1,.030,1.212,.026,.024,0,.0040),
    (-1,.106,1.255,.030,.050,.25,.0040),(1,.036,1.270,.024,.085,0,.0055),(1,.105,1.475,.050,.055,.3,.0060),(1,.115,1.375,.045,.065,-.4,.0060),(1,.050,1.560,.050,.045,-.6,.0050)]
# on the arm: (centre along, angle, length, width in rad, height)
BA=[(.10,1.75,.30,.95,.0060),(.56,.15,.24,.75,.0115),(.50,3.05,.28,.70,.0085),(1.20,.95,.24,.75,.0075),(1.24,3.6,.26,.8,.0050)]
GA=[([(.18,.55),(.40,1.35),(.46,1.75),(.38,2.25),(.16,2.85)],.0050,.0095,.7),([(.44,1.45),(.72,1.40),(.92,1.25)],.0040,.0090,.55),([(.30,-1.2),(.60,-1.05),(.90,-.75)],.0040,.0095,.5),([(.96,-.55),(.985,0.),(.97,.55)],.0040,.0080,.7),([(1.05,.05),(1.25,.10),(1.45,.25)],.0035,.0090,.45)]
def anatomy(x,y,z,ink=False):
    a_=abs(x); yc_=np.interp(z,[1.04,1.25,1.45,1.6],[-.012,-.028,.004,.03]); s_=(y-yc_); inn=1/(1+np.exp((a_-.198)/.006)); d=0; I=0
    for sd,X0,Z0,rx,rz,tl,ht in BU:
        c,s=np.cos(tl),np.sin(tl); u=((a_-X0)*c+(z-Z0)*s)/rx; v=(-(a_-X0)*s+(z-Z0)*c)/rz; m=1/(1+np.exp(-sd*s_/.012)); d=d-ht*np.exp(-(u*u+v*v)**1.6)*m*inn
    for sd,pts,dp,rd,st in G:
        q=seg(a_,z,pts); m=1/(1+np.exp(-sd*s_/.012)); d=d+dp*np.exp(-(q/rd)**2)*m*inn
        if ink:
            en=np.minimum(np.hypot(a_-pts[0][0],z-pts[0][1]),np.hypot(a_-pts[-1][0],z-pts[-1][1])) if pts[0][0]!=0 or pts[-1][0]!=0 else .05
            wd=.0002+.0015*np.clip(en/.055,0,1); I=np.maximum(I,st*np.clip((wd-q)/.0009+.5,0,1)*m*inn)
    return d,I
def arm_anatomy(t,th,ink=False):
    d=0; I=0; w=lambda q:(q+np.pi)%(2*np.pi)-np.pi
    for c,q0,ln,wd,ht in BA: d=d-ht*np.exp(-(((t-c)/ln)**2+(w(th-q0)/wd)**2)**1.5)
    for pts,dp,rd,st in GA:
        P=curve(pts); q=np.full(np.shape(t),9.,np.float32)
        for (a,b),(c,e) in zip(P[:-1],P[1:]):
            vx,vy=(c-a)*.24,(e-b)*.055; px=(t-a)*.24; py=w(th-b)*.055; k=np.clip((px*vx+py*vy)/(vx*vx+vy*vy),0,1); q=np.minimum(q,np.hypot(px-k*vx,py-k*vy))
        d=d+dp*np.exp(-(q/rd)**2)
        if ink:
            en=np.minimum(np.hypot((t-P[0][0])*.24,w(th-P[0][1])*.055),np.hypot((t-P[-1][0])*.24,w(th-P[-1][1])*.055)); I=np.maximum(I,st*np.clip((.0001+.0013*np.clip(en/.05,0,1)-q)/.0009+.5,0,1))
    return d,I
rho=np.sqrt(X*X+(Y+.01)**2); f=rho-polar(RT,(Z-1.04)/.01,np.arctan2(X,-(Y+.01)))
f=smin(f,cap((.018,.054,1.655),(.200,.034,1.560),.036,.034),.045)       # trapezius to the shoulder
f0=f; f=f+anatomy(X,Y,Z)[0]
f=smin(f,cap((.020,-.030,1.574),(.170,.004,1.592),.0085,.0095),.022)     # collarbone
ad,at,ath=arms(A,Y,Z); ad=ad+np.where(X>0,.013*np.clip((at-.68)/.18,0,1),0); f0=smin(f0,ad,.035); f=smin(f,ad+arm_anatomy(at,ath)[0],.035); f=f.astype(np.float32); f0=f0.astype(np.float32); print("T field",f.min(),f.max())
np.save(S+"/sdf.npy",f)
import bmesh
from mathutils.kdtree import KDTree
from mathutils.bvhtree import BVHTree
co=np.array([o.matrix_world@v.co for v in me.vertices]); uvs=me.uv_layers[0].data; gn=[g.name for g in o.vertex_groups]
def blur(a,r):
    k=2*r+1
    for ax in range(3):
        pad=[(0,0)]*3; pad[ax]=(r+1,r); c=np.cumsum(np.pad(a,pad,'edge'),axis=ax,dtype=np.float64); L=a.shape[ax]
        a=(np.take(c,range(k,k+L),ax)-np.take(c,range(0,L),ax))/k
    return a
def sample(a,p,l0):
    t=(p-l0)/h; i=np.clip(np.floor(t).astype(int),0,np.array(a.shape)-2); r=t-i; out=0
    for d in np.ndindex(2,2,2): out=out+a[tuple((i+d).T)]*np.prod(np.where(np.array(d),r,1-r),axis=1)
    return out
def surface(fld,l0,name,iso=0.,sm=10,cut=None):
    g=vdb.FloatGrid(background=1.); g.copyFromArray(fld.astype(np.float32)); P,T,Q=g.convertToPolygons(isovalue=iso,adaptivity=0.)
    bm=bmesh.new(); vs=[bm.verts.new((np.array(p)*h+l0).tolist()) for p in P]
    for q in list(Q)+list(T):
        try: bm.faces.new([vs[int(i)] for i in q])
        except ValueError: pass
    for _ in range(sm): bmesh.ops.smooth_vert(bm,verts=bm.verts,factor=.4,use_axis_x=True,use_axis_y=True,use_axis_z=True)
    if cut:
        bmesh.ops.delete(bm,geom=[v for v in bm.verts if cut(v.co)],context='VERTS')
        for _ in range(25):
            b=[v for v in bm.verts if v.is_boundary]; new=[]
            for v in b:
                nb=[e.other_vert(v).co for e in v.link_edges if e.is_boundary]
                new.append(v.co.lerp(sum(nb,Vector())/len(nb),.5) if len(nb)==2 else v.co.copy())
            for v,c in zip(b,new): v.co=c
    # only the body itself: the field leaves crumbs under the arms
    seen=set(); parts_=[]
    for v0 in bm.verts:
        if v0 in seen: continue
        st=[v0]; seen.add(v0); pc=[]
        while st:
            v=st.pop(); pc.append(v)
            for e in v.link_edges:
                w_=e.other_vert(v)
                if w_ not in seen: seen.add(w_); st.append(w_)
        parts_.append(pc)
    parts_.sort(key=len); print("T",name,"pieces",[len(q) for q in parts_])
    bmesh.ops.delete(bm,geom=[v for q in parts_[:-1] for v in q],context='VERTS')
    bmesh.ops.recalc_face_normals(bm,faces=bm.faces)
    m=bpy.data.meshes.new(name); bm.to_mesh(m); bm.free(); ob=bpy.data.objects.new(name,m); bpy.context.collection.objects.link(ob)
    for p in m.polygons: p.use_smooth=True
    return ob
def verts(ob): return np.array([v.co[:] for v in ob.data.vertices])
def paint(ob,cols):
    a=ob.data.color_attributes.new("Col",'FLOAT_COLOR','POINT'); a.data.foreach_set('color',np.c_[cols,np.ones(len(cols))].astype(np.float32).ravel())
SKIN=np.array([.815,.695,.570]); SHADE=np.array([.700,.545,.450]); INK=np.array([.560,.390,.320]); HIGH=np.array([.862,.757,.645])
def shade(fld,l0,p,base=SKIN,dark=SHADE):
    c=np.clip(fld,-.03,.03); m1=sample(blur(c,3),p,l0); m2=sample(blur(c,7),p,l0)
    cav=np.clip(-(m1-np.median(m1))*260,0,1)*.65+np.clip(-(m2-np.median(m2))*110,0,1)*.45
    hi=np.clip((m1-np.median(m1))*160,0,1)*.10
    cav=np.clip(cav,0,.85)[:,None]; return (base*(1-cav)+dark*cav)*(1+hi[:,None])
# ---- torso
rcut=lambda c: (c.x>.35+.0*c.z and c.x*.75-c.z*.66>-.60) or c.x<-.583 or c.z<1.085 or c.z>1.70
torso=surface(f,lo,"Torso",cut=rcut); 
im=bpy.data.images.load(MODEL+"/Textures/Body_Diffuse.png"); a=np.empty(2048*2048*4,np.float32); im.pixels.foreach_get(a); TX=a.reshape(2048,2048,4)
tri=[pl for pl in me.polygons if isl[pl.index]==12]; tv=[tuple(pl.vertices) for pl in tri]; tu=[[uvs[l].uv[:] for l in pl.loop_indices] for pl in tri]
bv=BVHTree.FromPolygons([Vector(c) for c in co],tv)
from mathutils.geometry import barycentric_transform as bt
def cel(v,a,b): return np.clip((v-a)/(b-a),0,1)
def grad(fld,p,l0,e=.004):
    n=np.stack([sample(fld,p+e*np.eye(3)[k],l0)-sample(fld,p-e*np.eye(3)[k],l0) for k in range(3)],1); return n/np.maximum(np.linalg.norm(n,axis=1,keepdims=True),1e-6)
def soft(v,a,b): t=np.clip((v-a)/(b-a),0,1); return t*t*(3-2*t)
def skin_tone(fld,l0,p,ink):
    # drawn like the game's own skin: one clear shade shape under every form, a faint second one, soft highlights
    c=np.clip(fld,-.05,.05); a1=blur(c,1); n=grad(a1,p,l0); n2=grad(blur(c,2),p,l0)
    lit=lambda n:.52*abs(n[:,1])+.86*n[:,2]+.30*abs(n[:,0])
    l1,l2=lit(n),lit(n2); s1=1-soft(l1,.16,.24); s2=1-soft(l2,-.30,-.05); m=sample(blur(c,4),p,l0); cav=soft(-(m-np.median(m))*230,.25,.8)
    t=np.clip(.85*s1+.25*s2+.45*cav*(1-s1),0,1)[:,None]; hi=(soft(l2,.90,.98)*.75)[:,None]
    col=SKIN*(1-hi)+HIGH*hi; col=col*(1-t)+SHADE*t; ink=ink[:,None]*.62; return col*(1-ink)+INK*ink
def paint_torso(p):
    x,y,z=p.T; _,I1=anatomy(x,y,z,True); d_,t_,q_=arms(abs(x),y,z); _,I2=arm_anatomy(t_,q_,True); on=1/(1+np.exp((abs(x)-.205)/.004)); on=np.maximum(on,(d_>.012)*1.)
    col=skin_tone(f,lo,p,I1*on+I2*(1-on))
    for i in np.nonzero((z>1.46)&(abs(x)<.18)&(y<.07))[0]:
        q=Vector(p[i]); loc,_,k,d=bv.find_nearest(q)
        if loc is None or d>.036: continue
        w3=bt(loc,*[Vector(co[v]) for v in tv[k][:3]],*[Vector((*tu[k][j],0)) for j in range(3)])
        c=TX[int(np.clip(w3.y,0,1)*2047),int(np.clip(w3.x,0,1)*2047),:3]
        t=(1. if d<.032 else 0.) if c.mean()<.42 else float(np.clip((.024-d)/.012,0,1))
        col[i]=col[i]*(1-t)+c*t
    nv=np.exp(-((x/.0042)**2+((z-1.217)/.0085)**2)**1.5)*(y<0); col=col*(1-nv[:,None]*.9)+INK*nv[:,None]*.9
    return col
# ---- tank top
def tankcut(c):
    x=abs(c.x); 
    if c.z<1.13 or c.z>1.70: return True
    arm=np.interp(c.z,[1.36,1.42,1.47,1.53,1.62],[.30,.178,.146,.130,.128])
    if x>arm: return True
    neck=(1.475+(x/.080)**2.4*.10) if c.y<.03 else (1.545+(x/.085)**2.4*.06)
    return c.z>neck
ftk=np.minimum(blur(np.clip(f,-.06,.06),2)-.002*np.clip((Z-1.165)/.05,0,1),f-.004*np.clip((Z-1.165)/.05,0,1)); ftk=np.where(Z<1.2,f-.007*np.clip((Z-1.165)/.05,0,1),ftk); tank=surface(blur(ftk,1)-.0015,lo,"Tank",iso=.0008,sm=14,cut=tankcut); 

def paint_tank(p):
    x,y,z=p.T; c=np.clip(ftk,-.03,.03); m=sample(blur(c,6),p,lo); m=np.clip(-(m-np.median(m))*170,0,1); t=((.7*cel(m,.36,.44)+.3*cel(m,.14,.36))*cel(z,1.365,1.38))[:,None]; col=np.array([.86,.87,.91])*(1-t)+np.array([.66,.67,.78])*t
    ax=abs(x); fold=0
    for pts in ([(.150,1.40),(.10,1.385),(.05,1.395)],[(.135,1.25),(.095,1.235),(.055,1.24)],[(.130,1.215),(.09,1.20),(.05,1.207)],[(.138,1.30),(.115,1.27),(.10,1.262)]):
        q=seg(ax,z,curve(pts)); e=np.minimum(np.hypot(ax-pts[0][0],z-pts[0][1]),np.hypot(ax-pts[-1][0],z-pts[-1][1])); fold=np.maximum(fold,np.clip((.0008+.0018*np.clip(e/.04,0,1)-q)/.0009+.5,0,1))
    fold=(fold*.7)[:,None]; return col*(1-fold)+np.array([.50,.51,.64])*fold

# ---- legs
lo2=np.array([.0,-.16,.12]); n2=np.array([56,64,190]); X,Y,Z=np.meshgrid(*[lo2[i]+h*np.arange(n2[i]) for i in range(3)],indexing='ij'); A=X
H,K,N=np.array([.104,.0,1.02]),np.array([.144,-.014,.612]),np.array([.174,.025,.150])
g=cap(H,K,.086,.056); g=smin(g,ell(H+(K-H)*.45+[0,-.022,0],(.19,.050,.056),K-H),.04); g=smin(g,ell(H+(K-H)*.45+[0,.022,0],(.17,.044,.050),K-H),.04)
g=smin(g,cap(K,N,.048,.036),.03); g=smin(g,ell(K+(N-K)*.27+[0,.022,0],(.120,.050,.057),N-K),.03); g=smin(g,ell(K+[0,-.030,.006],(.034,.024,.030),K-H),.02)
legL=surface(g,lo2,"Legs",cut=lambda c:c.z<.165 or c.z>.90)
def paint_legs(p):
    p=p.copy(); p[:,0]=abs(p[:,0]); c=skin_tone(g,lo2,p,np.zeros(len(p))); return np.where((p[:,2]<.235)[:,None],np.array([.15,.15,.17]),c)

mir=legL.copy(); mir.data=legL.data.copy(); bpy.context.collection.objects.link(mir)
for v in mir.data.vertices: v.co.x*=-1
mir.data.flip_normals()
def sel(*obs):
    bpy.ops.object.select_all(action='DESELECT')
    for x in obs: x.select_set(True)
    bpy.context.view_layer.objects.active=obs[0]
sel(legL,mir); bpy.ops.object.join(); legs=legL
# ---- trousers cut at the waistband, and cut to shorts
def trousers(name,low):
    ob=o.copy(); ob.data=o.data.copy(); ob.name=name; bpy.context.collection.objects.link(ob); ob.modifiers.clear() if False else None
    bm=bmesh.new(); bm.from_mesh(ob.data); bm.faces.ensure_lookup_table(); bmesh.ops.delete(bm,geom=[bm.faces[i] for i in np.nonzero(comp!=1)[0]],context='FACES')
    inv=ob.matrix_world.inverted()
    def cutz(zz,up):
        bmesh.ops.bisect_plane(bm,geom=bm.verts[:]+bm.edges[:]+bm.faces[:],plane_co=inv@Vector((0,0,zz)),plane_no=(inv.to_3x3()@Vector((0,0,1 if up else -1))).normalized(),clear_outer=True)
    cutz(1.172,True)
    if low: cutz(low,False)
    bm.to_mesh(ob.data); bm.free(); return ob
low=trousers("TrousersLow",None); shorts=trousers("Shorts",.665)
# ---- weights from the original surface
def rig(ob,src,ban=()):
    idx=[i for i in src]; kd=KDTree(len(idx))
    for j,i in enumerate(idx): kd.insert(co[i],j)
    kd.balance(); W0=[{gn[g.group]:g.weight for g in me.vertices[i].groups if not gn[g.group].startswith(('+','装','飾','手'))} for i in idx]
    ok={}; 
    for v in ob.data.vertices:
        acc={}
        for c,j,d in kd.find_n(ob.matrix_world@v.co,14):
            for k_,w in W0[j].items(): acc[k_]=acc.get(k_,0)+w/(d+.006)**2
        top=sorted(acc.items(),key=lambda t:-t[1])[:4]; s_=sum(w for _,w in top)
        for k_,w in top: ok.setdefault(k_,[]).append((v.index,w/s_))
    for k_,l in ok.items():
        vg=ob.vertex_groups.new(name=k_)
        for i,w in l: vg.add([i],w,'REPLACE')
    # a few smoothing passes hide the steps between source vertices
    sel(ob); bpy.ops.object.mode_set(mode='WEIGHT_PAINT'); bpy.ops.object.vertex_group_smooth(group_select_mode='ALL',factor=.5,repeat=8); bpy.ops.object.vertex_group_limit_total(limit=4); bpy.ops.object.vertex_group_normalize_all(lock_active=False); bpy.ops.object.mode_set(mode='OBJECT')
    md=ob.modifiers.new("Armature",'ARMATURE'); md.object=arm_; ob.parent=arm_
    ob.matrix_parent_inverse=arm_.matrix_world.inverted()
arm_=[x for x in bpy.data.objects if x.type=='ARMATURE'][0]
vof=lambda fs:sorted({v for i in fs for v in me.polygons[i].vertices})
upsrc=vof(np.nonzero(np.isin(isl,[1,2,3,10,11,12,13,17,33,35,40]))[0]); lgsrc=vof(np.nonzero(comp==1)[0])
def finish(ob,tris,tex,src,brush):
    # texture from the dense surface, then a light mesh for phones
    hi=ob.copy(); hi.data=ob.data.copy(); bpy.context.collection.objects.link(hi)
    sel(ob); d=ob.modifiers.new("d",'DECIMATE'); d.ratio=min(1,tris/sum(len(q.vertices)-2 for q in ob.data.polygons)); d.use_symmetry=ob.name!="Torso"; bpy.ops.object.modifier_apply(modifier="d")
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.smart_project(angle_limit=1.15,island_margin=.012); bpy.ops.object.mode_set(mode='OBJECT')
    img=bpy.data.images.new(ob.name,tex,tex); mt=bpy.data.materials.new("Manato_"+ob.name); mt.use_nodes=True; nt=mt.node_tree; ti=nt.nodes.new('ShaderNodeTexImage'); ti.image=img; nt.nodes.active=ti; ob.data.materials.clear(); ob.data.materials.append(mt)
    # smooth normals of the dense surface: clean cel shading on few triangles
    sel(ob); md=ob.modifiers.new("n",'DATA_TRANSFER'); md.object=hi; md.use_loop_data=True; md.data_types_loops={'CUSTOM_NORMAL'}; md.loop_mapping='POLYINTERP_NEAREST'; bpy.ops.object.modifier_apply(modifier="n")
    if ob.name!="Legs":
        fN=blur(blur(.4*np.clip(f,-.08,.08)+.6*np.clip(f0,-.08,.08),2),2); VV=np.array([v.co[:] for v in ob.data.vertices]); ob.data.normals_split_custom_set_from_vertices(grad(fN,VV,lo,.008).tolist())
    # texel -> place on the surface -> colour
    L=ob.data; L.calc_loop_triangles(); uvl=L.uv_layers.active.data; pos=np.full((tex,tex,3),np.nan,np.float32)
    V=np.array([v.co[:] for v in L.vertices]); UV=np.array([u.uv[:] for u in uvl])*tex-.5
    for t in L.loop_triangles:
        q=UV[list(t.loops)]; v3=V[list(t.vertices)]; a0=np.maximum(np.floor(q.min(0)-1).astype(int),0); a1=np.minimum(np.ceil(q.max(0)+2).astype(int),tex)
        gx,gy=np.meshgrid(np.arange(a0[0],a1[0]),np.arange(a0[1],a1[1])); dt=(q[1,1]-q[2,1])*(q[0,0]-q[2,0])+(q[2,0]-q[1,0])*(q[0,1]-q[2,1])
        if abs(dt)<1e-9: continue
        l0_=((q[1,1]-q[2,1])*(gx-q[2,0])+(q[2,0]-q[1,0])*(gy-q[2,1]))/dt; l1_=((q[2,1]-q[0,1])*(gx-q[2,0])+(q[0,0]-q[2,0])*(gy-q[2,1]))/dt; l2_=1-l0_-l1_
        m=(l0_>-.02)&(l1_>-.02)&(l2_>-.02); pos[gy[m],gx[m]]=l0_[m][:,None]*v3[0]+l1_[m][:,None]*v3[1]+l2_[m][:,None]*v3[2]
    ok_=~np.isnan(pos[...,0]); pic=np.ones((tex,tex,4),np.float32); pic[...,:3][ok_]=brush(pos[ok_].astype(np.float64)); done=ok_.copy()
    for _ in range(10):
        for dy,dx in((0,1),(0,-1),(1,0),(-1,0)):
            sh_=np.roll(done,(dy,dx),(0,1)); m=sh_&~done; pic[m]=np.roll(pic,(dy,dx),(0,1))[m]; done|=m
    pic[~done]=np.array([*SKIN,1]); img.colorspace_settings.name='Non-Color'; img.pixels.foreach_set(np.clip(pic,0,1).astype(np.float32).ravel()); img.update()
    img.filepath_raw=f"{S}/{ob.name}_Diffuse.png"; img.file_format='PNG'; img.save(); bpy.data.objects.remove(hi)
    rig(ob,src); print("T",ob.name,"tris",sum(len(q.vertices)-2 for q in ob.data.polygons),"verts",len(ob.data.vertices))
import os; FAST=os.path.exists(S+'/fast'); finish(torso,10000,1024 if FAST else 2048,upsrc,paint_torso); finish(tank,3600,1024,upsrc,paint_tank); finish(legs,3200,512,lgsrc,paint_legs)
sel(arm_,torso,tank,legs,low,shorts)
for ob in(low,shorts): print("T",ob.name,len(ob.data.polygons),ob.parent and ob.parent.name)
bpy.ops.export_scene.fbx(filepath=S+"/ManatoLayers.fbx",use_selection=True,object_types={'ARMATURE','MESH'},add_leaf_bones=False,bake_anim=False,apply_scale_options='FBX_SCALE_ALL',bake_space_transform=True,axis_forward='-Z',axis_up='Y',mesh_smooth_type='FACE',use_armature_deform_only=False,primary_bone_axis='Y',secondary_bone_axis='X',use_mesh_modifiers=False)
# which triangles of the original belong to the jacket or the trousers: keyed by UV centre
mats=[m.name for m in me.materials]
jk=np.isin(comp,[0])&~np.isin(isl,[2,6,8,13,16,20,21,22,23,26,28,36,37,38]); decor=[]
for ci in range(20,comp.max()+1):
    ps=np.nonzero(comp==ci)[0]
    if mats[me.polygons[ps[0]].material_index]!='Manato_Body': continue
    c=co[vof(ps)]; m=c.mean(0)
    if ci in(26,28,38) or m[0]>.48 or m[0]<-.56: continue     # pendant, choker, hand gear stay
    jk[ps]=True; decor.append(ci)
cen=np.array([co[list(p.vertices)].mean(0) for p in me.polygons]); isB=np.array([mats[p.material_index]=='Manato_Body' for p in me.polygons])
stray=isB&~jk&(comp!=1)&(comp!=26)&(comp!=38)&(comp!=28)&(comp!=19)&(abs(cen[:,0])<.25)&(cen[:,2]>1.18)&(cen[:,2]<1.50); print("T stray",stray.sum(),set(zip(comp[stray].tolist(),isl[stray].tolist())),np.round(cen[stray].min(0),2) if stray.any() else "",np.round(cen[stray].max(0),2) if stray.any() else ""); jk=jk|stray
with open(S+"/layers.txt","w") as fo_:
    for pl in me.polygons:
        k=1 if jk[pl.index] else 2 if comp[pl.index]==1 else 0
        if k:
            u=np.mean([uvs[l].uv[:] for l in pl.loop_indices],0); m=np.mean(co[list(pl.vertices)],0); fo_.write(f"{k} {pl.material_index} {u[0]:.5f} {u[1]:.5f} {m[0]:.4f} {m[1]:.4f} {m[2]:.4f}\n")
print("T jacket tris",jk.sum(),"decor",decor)
hide=jk|(comp==1); bm=bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table(); bmesh.ops.delete(bm,geom=[bm.faces[i] for i in np.nonzero(hide)[0]],context='FACES'); bm.to_mesh(me); bm.free()
bpy.ops.wm.save_as_mainfile(filepath=S+"/body.blend")
for m in bpy.data.materials:
    n_={'Manato_Body':'Body','Manato_Dress':'Dress','Manato_Hair':'Hair','Manato_Face':'Face'}.get(m.name)
    if n_: m.use_nodes=True; im=m.node_tree.nodes.new('ShaderNodeTexImage'); im.image=bpy.data.images.load(MODEL+f"/Textures/{n_}_Diffuse.png"); m.node_tree.nodes.active=im
for ob in(torso,tank,legs): ob.data.materials[0].node_tree.nodes.active.image=bpy.data.images.load(f'{S}/{ob.name}_Diffuse.png')
sc=bpy.context.scene; sc.render.engine='BLENDER_WORKBENCH'; sc.display.shading.light='FLAT'; sc.display.shading.color_type='TEXTURE'; sc.world=bpy.data.worlds.new("w"); sc.world.color=(.25,.3,.45)
sc.render.resolution_x=520; sc.render.resolution_y=640; sc.view_settings.view_transform='Standard'
cam=bpy.data.objects.new("c",bpy.data.cameras.new("c")); bpy.context.collection.objects.link(cam); sc.camera=cam; cam.data.type='ORTHO'
def shot(i,a,z_,s_):
    r=math.radians(a); cam.data.ortho_scale=s_; cam.location=(5*math.sin(r),-5*math.cos(r),z_); cam.rotation_euler=(math.pi/2,0,r); sc.render.filepath=f"{S}/t{i}.png"; bpy.ops.render.render(write_still=True)
tank.hide_render=True; shorts.hide_render=True; legs.hide_render=True; shot(0,0,1.45,.95); shot(1,35,1.45,.95); shot(2,180,1.45,.95)
tank.hide_render=False; low.hide_render=True; shorts.hide_render=False; legs.hide_render=False; shot(3,0,.98,2.1)
