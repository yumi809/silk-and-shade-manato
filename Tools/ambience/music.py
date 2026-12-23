import numpy as np,soundfile as sf,scipy.signal as s
from pathlib import Path
from functools import lru_cache
d=Path('Temp/ambience-samples');d.mkdir(parents=True,exist_ok=True);sr=32000;beat=60/72;N=round(96*beat*sr);rng=np.random.default_rng(514)
mix=np.zeros((N,2));freq=lambda n:440*2**((n-69)/12)
def filt(x,h,kind='lowpass'):return s.sosfilt(s.butter(2,h,kind,fs=sr,output='sos'),x)
def put(x,b,p):
 i=round(b*beat*sr)%N;j=min(len(x),N-i);z=x[:,None]*np.sqrt([.5-p*.5,.5+p*.5]);mix[i:i+j]+=z[:j];mix[:len(x)-j]+=z[j:]
@lru_cache(None)
def sample(bass,n):
 choices=({34:'A#0',36:'C1',38:'D1',42:'F#1',44:'G#1',45:'A1',49:'C#2',52:'E2'} if bass else {36:'C2',43:'G2',48:'C3',55:'G3',60:'C4',67:'G4',72:'C5',79:'G5',84:'C6'})
 k=min(choices,key=lambda i:abs(i-n));name=('BKCtbss_Pizz_%s_v1_rr1.wav' if bass else 'UR1_%s_pp_RR1.wav')%choices[k]
 path=d/name
 if not path.exists():
  from urllib.request import urlopen
  from urllib.parse import quote
  folder='Strings/Solo Contrabass/Pizz/' if bass else 'Keys/Upright Nr1/'
  url='https://raw.githubusercontent.com/sgossner/VSCO-2-CE/440300901dfe9275fd84e0b7763af1f8443ae62e/'+quote(folder+name)
  with urlopen(url,timeout=90) as response:path.write_bytes(response.read())
 x,r=sf.read(path,always_2d=True);x=x.mean(1);x=x[np.argmax(abs(x)>.025*abs(x).max()):];ratio=r/sr*2**((n-k)/12);x=np.interp(np.arange(0,len(x)-1,ratio),np.arange(len(x)),x)
 x=filt(filt(x,33 if bass else 75,'highpass'),1450 if bass else 4200)
 return x/(1e-8+np.sqrt(np.mean(x[:sr//4]**2)))
def play(n,b,dur,g,bass=False):
 x=sample(bass,n)[:round((dur*beat+.39)*sr)];t=np.arange(len(x))/sr
 x=x*np.minimum(1,t/.004)*np.exp(-np.maximum(0,t-dur*beat)*13)*np.clip((len(x)/sr-t)/.04,0,1)
 put(x*g*rng.uniform(.93,1.06),b+rng.normal(0,.013),-.05 if bass else np.clip((n-62)*.015,-.34,.34))
def keys(n,b,dur,g):
 t=np.arange(round((dur+.8)*sr))/sr;w=2*np.pi*freq(n)*t
 x=(np.sin(w+.66*np.exp(-t*4)*np.sin(2*w))+.16*np.sin(2.002*w)+.08*np.sin(.998*w))*np.exp(-t*.82)*(1-np.exp(-t*45))*np.exp(-np.maximum(0,t-dur)*6)
 put(x*g,b,-.26)
# Root, second bass note and rootless voicing. Three eight-bar phrases.
ch=[(39,34,[50,55,58,65]),(36,43,[51,55,58,62]),(41,36,[51,56,60,67]),(34,41,[50,56,60,65]),
(39,43,[50,55,58,62]),(33,40,[49,55,60,64]),(38,45,[53,57,60,64]),(43,38,[53,56,59,62]),
(36,43,[51,55,58,62]),(41,36,[51,57,60,67]),(32,39,[48,55,58,63]),(37,44,[47,53,56,63]),
(43,39,[50,55,58,65]),(36,43,[52,58,61,67]),(41,36,[51,56,60,63]),(34,41,[50,56,60,65]),
(39,34,[50,55,58,65]),(36,43,[51,55,58,62]),(41,36,[51,56,60,67]),(34,41,[50,56,60,65]),
(43,38,[53,58,62,65]),(36,43,[52,58,61,67]),(41,36,[51,56,60,67]),(34,41,[50,56,60,65])]
mel=[
[(.62,67,.52),(1.23,70,1.32),(2.85,72,.52)],[(.08,74,1.6),(2.62,70,.45),(3.16,67,.66)],
[(.27,65,1.25),(2,68,.55),(2.65,72,.84)],[(.06,70,1.6)],[(1.03,67,.55),(1.63,65,.36),(2.13,62,1.32)],
[(.64,64,.52),(1.25,67,.45),(2.05,72,1.15)],[(.12,69,1.35),(2.66,65,.44),(3.12,64,.68)],[(.06,62,1.45),(3.6,59,.33)],
[(.1,60,1.86),(2.62,63,.62),(3.29,67,.48)],[(.15,69,1.4),(2.15,67,.64)],[(.64,72,.42),(1.22,75,1.36),(3,77,.62)],
[(.23,75,1.1),(2.63,68,.7)],[(.1,70,1.62),(2.66,67,.46),(3.17,65,.5)],[(.03,64,1.32),(2.05,67,.6),(2.68,73,.8)],
[(.06,72,1.44),(2.15,68,.55),(2.75,65,.72)],[(.22,62,1.2)],
[(.61,67,.52),(1.22,70,1.21),(2.86,72,.54)],[(.08,74,1.2),(1.68,75,.5),(2.55,70,1.05)],
[(.15,68,.74),(1.15,67,.43),(1.72,65,1.43)],[(.68,62,.5),(1.24,65,1.45)],
[(.14,70,1.12),(1.64,74,.48),(2.25,77,1.2)],[(.2,76,.82),(1.62,73,.49),(2.24,70,.92)],
[(.08,68,1.06),(1.6,67,.44),(2.19,65,1.24)],[(.12,62,1.46)]]
for i,(root,fifth,voicing) in enumerate(ch):
 b=i*4;play(root,b,1.68,.53,True);play(fifth,b+2.04,1.12,.35,True)
 if i%4 in [1,2]:play(ch[(i+1)%24][0]-1,b+3.61,.26,.19,True)
 for j,n in enumerate(voicing):
  keys(n,b+.03+j*.018,2.45,.29)
  if j<3:play(n,b+.06+j*.021,1.55,.145)
  if i%3!=1 and j>0:keys(n,b+2.61+j*.011,.69,.17)
 for k,(at,n,dur) in enumerate(mel[i]):play(n,b+at,dur,.53 if k==0 else .42)
 if i in [3,7,15,23]:
  for j,n in enumerate(voicing[1:]):play(n+12,b+2.19+.21*j,.48,.14)
 for j in range(4):
  t=np.arange(sr*7//10)/sr;noise=rng.normal(size=len(t))
  brush=filt(noise,[1300,6700],'bandpass')
  env=(1-np.exp(-t*28))*np.exp(-t*(9 if j%2 else 15))
  put(.058*brush*env,b+j+.018,.25)
  if j%2:
   put(.12*filt(noise,[2400,9200],'bandpass')*np.exp(-t*27),b+j+.63,.33)
   put(.082*filt(noise,[270,3200],'bandpass')*np.exp(-t*19),b+j+.03,-.18)
  else:put(.19*np.sin(2*np.pi*(52*t+.68*(1-np.exp(-t*55))))*np.exp(-t*16),b+j,0)
# Circular room tail carries across the loop boundary.
for k in range(2):
 t=np.arange(sr*2)/sr;ir=filt(rng.normal(size=len(t)),3800)*np.exp(-t*3.7)*(1-np.exp(-t*22));ir[:800]=0;ir/=np.linalg.norm(ir)
 wet=s.fftconvolve(mix[:,k],ir);mix[:,k]+=wet[:N]*.19;mix[:len(wet)-N,k]+=wet[N:]*.19
mix=np.tanh(mix*.62);mix*=.83/np.max(abs(mix))
sf.write(d/'Moonroom.wav',mix,sr)
import subprocess
subprocess.run(['ffmpeg','-y','-loglevel','error','-i',str(d/'Moonroom.wav'),'-c:a','libvorbis','-q:a','5','Assets/Resources/Stockings/Moonroom.ogg'],check=True)
