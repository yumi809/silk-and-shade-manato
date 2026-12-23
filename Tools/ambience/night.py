"""Render the loop using the two VoiceStudio takes. Run from the project root."""
from pathlib import Path
import sys
import numpy as np
import soundfile as sf
from scipy import signal

src=Path(sys.argv[1])
out=Path(sys.argv[2])
sr=32000
n=96*sr
mix=np.zeros((n,2))
def place(x,at,level,pan=0,attack=.012,release=.26):
    t=np.arange(len(x))/sr
    x=x*np.sin(np.clip(t/attack,0,1)*np.pi/2)**2*np.sin(np.clip((t[-1]-t)/release,0,1)*np.pi/2)**2
    i=round(at*sr)%n
    y=x[:,None]*np.sqrt([1-pan,1+pan])*level
    m=min(len(x),n-i)
    mix[i:i+m]+=y[:m]
    mix[:len(x)-m]+=y[m:]

def read(name):
    x,r=sf.read(src/('moon-'+name+'.wav'),always_2d=True)
    assert r==48000
    return signal.sosfilt(signal.butter(3,[95,6200],fs=r,btype='bandpass',output='sos'),x.mean(1))
p=read('piano')
z=read('zither')
def phrase(at,start,dur,amp,rate=.75):
    x=p[round(start*48000):round((start+dur)*48000)]
    x=signal.resample(x,round(len(x)*sr/(48000*rate)))
    place(x,at,amp/x.std(),-.18,.009,.49)
# A minor. Leave space after each call for the plucked answers.
for at,start,dur,amp in [(0,0,5.99,.083),(12,3,2.99,.065),(32,0,2.99,.068),
                         (40,12,5.99,.076),(64,3,2.99,.074),(72,0,5.99,.076),(88,3,2.99,.053)]:
    phrase(at,start,dur,amp)
# Soft sustained harmonics under the two recorded instruments.
chords={'a':[45,52,60,64],'f':[41,48,57,64],'c':[48,55,60,64],
        'g':[43,50,57,62],'d':[38,45,53,60],'e':[40,47,55,62]}
for bar,key in enumerate('afcgfdga'+'fcagfdge'+'afcgfdga'):
    for j,m in enumerate(chords[key]):
        t=np.arange(6*sr)/sr
        ph=2*np.pi*440*2**((m-69)/12)*t
        x=(np.sin(ph)+.35*np.sin(ph*2.001)+.13*np.sin(3*ph)+.23*np.sin(ph*.9987))*np.exp(-t*.18)
        place(x,4*bar-.45+j*.075,[.086,.043,.036,.025][j],[0,-.32,.35,.12][j],1.35,2.2)
# Isolate the ringing string and its overtones from the generated accompaniment.
def string(start,duration,hz):
    x=z[round(48000*start):round(48000*(start+duration))]
    y=np.zeros_like(x)
    for h in range(1,9):
        f=h*hz
        width=12+f*.013
        y+=signal.sosfilt(signal.butter(2,[f-width,f+width],fs=48000,btype='bandpass',output='sos'),x)
    return y/y.std(),hz
strings=[string(4.53,.91,881),string(1.06,1.84,466),string(9.055,.84,701),string(15.02,.87,588)]
def note(at,m,amp,j):
    x,hz=strings[j]
    rate=440*2**((m-69)/12)/hz
    y=signal.resample(x,round(len(x)*sr/(48000*rate)))
    y*=np.exp(-np.arange(len(y))/sr*1.45)
    for delay,g,pan in [(0,1,.24),(.48,.19,-.34),(1,.09,.38)]:
        place(y,at+delay,amp*g,pan,.019,.28)
answers=[
 [(8,67),(9.5,64),(10,62),(11,60)],
 [(16,69),(17.5,72),(18,76),(20,74),(21,72),(22.5,69),(24,67),(25.5,62),(27,64),(28,69),(30,64)],
 [(36,64),(37,67),(38.5,72)],
 [(48,72),(49,69),(50.5,64),(52,65),(53.5,69),(55,72),(56,74),(57.5,69),(58,67),(60,64),(62.5,59)],
 [(68,69),(69.5,67),(70,64)],
 [(80,64),(81.5,69),(83,72),(84,69),(86,65),(92,64),(93.5,60),(95,57)]]
for group,seq in enumerate(answers):
    for i,(at,m) in enumerate(seq):
        note(at+[0,.032,-.017,.048][i%4],m,[.102,.071,.086,.067][i%4],(i+group)%4)
for at,m in [(6,69),(14,67),(34,64),(46,67),(66,64),(78,69),(90,62)]:
    note(at+.04,m,.042,2)
# Wrap room reflections across the musical boundary.
rng=np.random.default_rng(391)
t=np.arange(4*sr)/sr
for ch in range(2):
    ir=rng.normal(size=len(t))*np.exp(-t*1.9)*np.minimum(1,t/.08)
    ir=signal.sosfilt(signal.butter(2,[145,4100],fs=sr,btype='bandpass',output='sos'),ir)
    wet=signal.oaconvolve(mix.mean(1),ir)
    wet[:len(ir)-1]+=wet[n:]
    mix[:,ch]+=wet[:n]*(.27*mix.std()/wet[:n].std())
mix=signal.sosfilt(signal.butter(2,48,fs=sr,btype='highpass',output='sos'),np.vstack((mix[-sr:],mix)),axis=0)[sr:]
energy=np.mean(mix.reshape(-1,sr//10,2)**2,axis=(1,2))
from scipy.ndimage import gaussian_filter1d
env=np.sqrt(gaussian_filter1d(energy,14,mode='wrap'))
gain=(np.median(env)/np.maximum(env,.01*np.median(env)))**.58
mix*=np.interp(np.arange(n),np.arange(len(gain))*sr/10+sr/20,gain,period=n)[:,None]
mix=.91*np.tanh(mix*(.23/mix.std()))
sf.write(out,mix,sr,subtype='PCM_24')
print(out,mix.std(),abs(mix).max(),mix[-1]-mix[0])
