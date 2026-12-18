"""Original non-tonal cues. Run after genny-reloaded render sounds/hold-preview/batch.json.
Requires numpy and scipy. Only the twelve resulting mono WAVs belong in the Sounds folder.
"""
from pathlib import Path
import numpy as np
from scipy.io import wavfile
from scipy.ndimage import gaussian_filter1d
from scipy.signal import butter,sosfilt
D=Path(__file__).resolve().parent
OUT=D.parent/'cues'
R=44100
N=2*R

def rms(y):return np.sqrt(np.mean(y*y))
def unit(y):return y/max(rms(y),1.e-12)
def load(name):
    sr,x=wavfile.read(D/'render'/(name+'.wav'))
    assert sr==R and x.ndim==1
    return unit(x.astype('float64'))
def band(y,lo,hi):
    # Filter a circular extension. The seam is another small step in the same friction.
    filt=butter(3,[lo,hi],fs=R,btype='bandpass',output='sos')
    return unit(sosfilt(filt,np.tile(y,2))[-len(y):])
def texture(noise,width):
    # Local changes in hand pressure. Avoid a fixed rhythm or a pitched oscillator.
    return np.tanh(unit(gaussian_filter1d(noise,width*R,mode='wrap',truncate=3)))
def pressure(rng,sec):
    knots=max(6,round(2/sec))
    return np.interp(np.arange(N)*knots/N,np.arange(knots),rng.uniform(-1,1,knots),period=knots)
def publish(name,y,level,loop=True):
    y=y-y.mean()
    # Limit peaks before quantization, with no nonlinear bright edge.
    y=np.tanh(.39*unit(y))
    y=band(y,135,4070)
    if not loop:y[-round(.012*R):]*=np.linspace(1,0,round(.012*R))
    y*=min(level,.865/np.max(np.abs(y)))
    if loop:
        # Put a natural zero crossing on the wrapping boundary.
        j=np.flatnonzero((y[:490]<0)&(y[1:491]>=0))
        y=np.roll(y,-int(j[np.argmin(abs(y[j])+abs(y[j+1]))]))
    pcm=np.rint(y*32767).astype('<i2')
    wavfile.write(OUT/(name+'.wav'),R,pcm)
    if loop:
        win=round(.020*R)
        lo=np.sqrt(np.mean(y.reshape(-1,win)**2,axis=1)).min()/rms(y)
        assert lo>.21 and abs(y[0]-y[-1])<.12,(name,lo)
    print(name,len(y)/R,'s  RMS',round(20*np.log10(rms(y)),1),'dBFS  peak',round(np.max(abs(y)),3))

def render(idx,side):
    rng=np.random.default_rng(70617+idx)
    # Different surface roughness for each lane, including at zero stereo width.
    low=(340,705,1150)[idx];high=(1460,2410,3410)[idx]
    grain=load('grain_'+side)
    noise=lambda:rng.standard_normal(N)
    q=noise()
    uneven=texture(q,.0016)
    grit=texture(noise(),.00040)
    pressure1=pressure(rng,.048)
    pressure2=pressure(rng,.171)
    grain=grain[850:850+N]
    grain=np.tanh(grain*.64)
    # A hand drawing a brush across the grain. As the hand moves, broad
    # (damped) resonances travel together. Thousands of tiny bristle contacts
    # ride on the body of the scrape, with no gaps or isolated count ticks.
    seg=np.arange(N)/R
    drive=np.zeros(N)
    rub=noise()
    # One broad pressure stroke every half-second. FMOD retimes the
    # texture to one stroke per game beat while keeping it continuous.
    phase=(2*seg) % 1
    motion=np.interp(phase,[0.,.20,.55,.88,1.],[0.,.40,.61,.90,1.])
    path=motion+.014*pressure(rng,.065)+.024*pressure(rng,.162)
    bend=.5+.5*np.cos(2*np.pi*(path-.34))
    speed=.33+.52*bend+.17*pressure(rng,.041)
    for count in (175,395,620):
        hits=rng.random(N)<(count*speed/R)
        drive+=rng.normal(0,1,size=N)*hits
    source=.59*unit(drive)+.29*np.tanh(grain*.83)+.115*rub
    bristle=.30*unit(drive)+.42*noise()
    def sweep(y,from_hz,to_hz,n,q):
        # A bank of broad friction bands, crossfaded by hand speed.
        v=np.zeros(N)
        for k,f in enumerate(np.geomspace(from_hz,to_hz,n)):
            w=np.clip(1-np.abs(bend*(n-1)-k),0,1)
            v+=band(y,f*(1-q),f*(1+q))*np.sqrt(w)
        return v
    direction=(.74,1.,1.24)[idx]
    track=sweep(source,700*direction,1350*direction,6,.22)
    hairs=sweep(bristle,1360*direction,2260*direction,6,.20)
    teeth=track+.55*hairs*(1+.55*grit)+.27*band(grain,low,high)
    scratch=teeth*(.56+.58*bend+.12*pressure1+.04*pressure2)*(1+.23*uneven)
    scratch+=.31*band(noise(),low*.78,high*.78)
    publish('scratch_'+side,scratch,.159)
    # A much quieter, smooth held texture from the press onwards. It should not
    # resemble a second preview or produce a series of detached beats.
    soft=band(noise(),low*.60,high*.72)*(.72+.39*bend+.14*pressure(rng,.19))
    soft+=.34*band(source,low*.55,high*.75)*(1+.41*uneven)
    publish('touch_'+side,soft,.134)
    # A dry fingertip lift. A rubbery knock and a very short shuffle of grit.
    m=round(.112*R);t=np.arange(m)/R
    sand=load('sand_'+side)[:m]
    k=lambda a,b:band(rng.standard_normal(m),a,b)
    tap=.85*k(low*.64,high*.79)+.42*band(sand,low,high*1.2)
    tap*=np.exp(-t/.013)*(1-np.exp(-t/.0007))
    slip=k(high*.76,high*1.24)*np.exp(-((t-.019)/.012)**2)
    tip=k(350,840)*np.exp(-((t-.031)/.011)**2)
    lift=(tap+.29*slip+.33*tip)+.14*k(low,high)*np.exp(-((t-.047)/.019)**2)
    publish('lift_'+side,lift,.184,False)
    # A second material for a long count underneath another preview on
    # the same lane. Rougher, less bright. The short stroke remains distinct.
    bed=(.6*band(grain,low*.68,high*.68)+.58*band(noise(),low*.62,high*.7))
    rough=bed*(1+.69*texture(noise(),.0028))*(.6+.49*bend)
    rough+=.57*sweep(unit(drive)+.18*noise(),420*direction,875*direction,5,.25)
    publish('rake_'+side,rough,.148)
if __name__=='__main__':
    for i,side in enumerate(('left','mid','right')):render(i,side)
