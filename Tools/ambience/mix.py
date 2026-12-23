from pathlib import Path
import numpy as np,scipy.signal as s,soundfile as sf
d=Path(__file__).resolve().parent/'takes';out=Path('Assets/Resources/Stockings');r=44100;rng=np.random.default_rng(928)
def filt(x,lo,hi):return s.sosfilt(s.butter(3,[lo,hi],btype='bandpass',fs=r,output='sos'),x)
def take(n,a,b,rate=1,lo=200,hi=5700):
 x,sr=sf.read(d/(n+'.wav'));x=x[int(sr*a):int(sr*b)];x=np.interp(np.arange(0,len(x)-1,rate*sr/r),np.arange(len(x)),x);x=filt(x,lo,hi)
 x=x/max(1e-9,np.percentile(abs(x),99.85));x=np.tanh(x*1.22)
 return x
def fit(x,n):return np.interp(np.linspace(0,len(x)-1,n),np.arange(len(x)),x)
def pad(n):return np.zeros(round(n*r))
def put(y,x,t,g=1,fade=.006):
 i=round(t*r);m=min(len(x),len(y)-i);v=x[:m].copy();k=min(round(fade*r),m//2);v[:k]*=np.linspace(0,1,k);v[-k:]*=np.linspace(1,0,k);y[i:i+m]+=v*g
def save(n,x,peak):
 x=np.tanh(x*1.3);x*=peak/max(abs(x));sf.write(out/(n+'.wav'),x,r);print(n,round(len(x)/r,2),round(np.std(x),3))
silk=[take('silk',a,b,.52,420,6200) for a,b in [(0,.37),(1.78,2.18),(3.63,4)]]
skirt=[take('skirt',a,b,.81,160,4400) for a,b in [(.16,.53),(1.81,2.24),(3.09,3.53)]]
for j,(a,b) in enumerate([(0,.15),(.92,1.26),(1.76,1.98)]):
 name='' if not j else str(j+1)
 x=take('pinch',a,b,.58,310,5600);k=np.argmax(s.fftconvolve(x*x,np.ones(440),'same'))
 y=pad(.185);put(y,x[max(0,k-1200):],.002,.74,.003);put(y,fit(silk[j],6700),0,.31);save('Pinch'+name,y,.46)
 x=take('return',*[ (.59,.91),(1.68,1.99),(3.08,3.42)][j],1.08,165,4100)
 k=np.argmax(s.fftconvolve(x*x,np.ones(480),'same'));y=pad(.31)
 put(y,x[max(0,k-1400):],.002,.58);put(y,fit(silk[(j+1)%3],8000),.018,.44);save('Release'+name,y,.48)
 x=take('tear',*[(.18,.64),(1.69,2.13),(2.94,3.58)][j],.68,280,6800)
 y=pad(.37)
 for k,(at,gain,width) in enumerate([(0,.53,.073),(.068,1,.103),(.155,.67,.095)]):
  v=x[k*len(x)//3:(k+1)*len(x)//3];p=np.argmax(s.fftconvolve(v*v,np.ones(330),'same'));v=v[max(0,p-800):];v=v[:round(width*r)]
  put(y,v,at,gain,.004)
 put(y,fit(x,round(.26*r)),0,.29);put(y,fit(skirt[j],7400),.164,.14)
 save('Snap'+name,y,.78)
for n,takes in [('Rub',silk),('SkirtRub',skirt)]:
 y=pad(2.4);weight=np.zeros_like(y)
 for j in range(19):
  x=takes[j%3];k=np.argmax(s.fftconvolve(x*x,np.ones(2100),'same'));m=round(r*rng.uniform(.22,.39));start=np.clip(k-rng.integers(2000,9000),0,max(0,len(x)-m));x=x[start:start+m]
  if j%2:x=x[::-1]
  win=np.hanning(len(x));idx=(np.arange(len(x))+round(j*len(y)/19))%len(y);y[idx]+=x*win;weight[idx]+=win**2
 y/=np.sqrt(np.maximum(weight,.02));env=np.sqrt(np.maximum(s.fftconvolve(np.tile(y*y,3),np.ones(5400)/5400,'same')[len(y):2*len(y)],.0001))
 y*=.14/(env+.065);save(n,y,.42)
