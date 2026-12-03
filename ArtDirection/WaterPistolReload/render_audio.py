"""Render the toy pistol cues from the project sheriff recording and original Foley synthesis."""
from pathlib import Path
import numpy as np
from scipy.io import wavfile
from scipy.signal import butter, sosfilt, resample_poly
from math import gcd

BANK = Path(__file__).resolve().parents[2] / "Assets/_DeadlyJenga/Presentation/Audio/CandyAudio/Resources/CandyAudio/WeaponSuite"
RATE = 48000

def band(x, low, high):
    return sosfilt(butter(2, [low, high], btype="bandpass", fs=RATE, output="sos"), x)

def add(track, seconds, sound):
    offset = round(seconds * RATE)
    n = min(len(track) - offset, len(sound))
    if n > 0:
        track[offset:offset+n] += sound[:n]

def bubbles(track, rng, times, bounds):
    for onset in times:
        t = np.arange(2600) / RATE
        f = rng.uniform(*bounds)
        phase = 2*np.pi*f*(t + 8*t*t)
        add(track, onset, rng.uniform(.12,.35)*np.sin(phase)*np.exp(-t*rng.uniform(68,140))*(1-np.exp(-t*1900)))

def render(take):
    rng = np.random.default_rng(597 + take)
    rate, raw = wavfile.read(BANK / f"sheriff_fire_{take:02d}.wav")
    x = raw.astype(float)/32768
    if x.ndim == 2: x = x.mean(axis=1)
    x = resample_poly(x, RATE//gcd(rate,RATE), rate//gcd(rate,RATE))
    onset = np.flatnonzero(np.abs(x)>np.max(np.abs(x))*.025)[0]
    x = x[max(0,onset-20):]
    shot = np.zeros(RATE)
    add(shot,0,x*.72)
    t = np.arange(RATE)/RATE
    shot += .85*np.exp(-27*t)*np.sin(2*np.pi*(64*t+4*(1-np.exp(-44*t)))) + .46*band(rng.normal(size=RATE),1100,9600)*np.exp(-135*t)
    early=shot[:6000].copy()
    for dt, gain in [(.049,.15),(.091,.085),(.145,.045)]:
        add(shot,dt,band(early,190,3100)*gain)
    yield "fire",np.tanh(1.5*shot),.86
    for name,duration in [("slosh",.43),("open",.18),("pour-loop",1.10),("seat",.19)]:
        t=np.arange(round(RATE*duration))/RATE
        noise=rng.normal(size=t.size)
        y=np.zeros_like(t)
        if name=="slosh":
            env=np.exp(-((t-.085)/.052)**2)+.64*np.exp(-((t-.242)/.085)**2)
            y=.36*band(noise,330,2600)*env
            bubbles(y,rng,rng.uniform(.045,.31,18),(330,1200))
        elif name=="pour-loop":
            y=.29*band(noise,700,5300)*(.8+.12*np.sin(t*27)+.08*np.sin(t*43))
            bubbles(y,rng,rng.uniform(0,duration,95),(580,2300))
            n=960
            y[:n]=y[-n:]*np.linspace(1,0,n)+y[:n]*np.linspace(0,1,n)
            y=y[:-n]
        else:
            freq=790 if name=="open" else 430
            y=.55*np.sin(2*np.pi*freq*(t+.012*(1-np.exp(-90*t))))*np.exp(-t*77)
            y+=band(noise,900,6500)*np.exp(-t*150)
            add(y,.052 if name=="open" else .019, .4*band(noise,550,4100)*np.exp(-t*130))
        yield name,y,{"slosh":.46,"open":.53,"pour-loop":.42,"seat":.63}[name]

if __name__ == "__main__":
    for take in range(1,5):
        for name,y,peak in render(take):
            if name in ("slosh", "fire"):
                continue  # These cues are now mastered from recordings.
            if name!="pour-loop":
                y[:24]*=np.linspace(0,1,24)
                y[-160:]*=np.linspace(1,0,160)
            out=np.round(y*(peak*32767/max(abs(y)))).astype("<i2")
            wavfile.write(BANK/f"water-pistol_{name}_{take:02d}.wav",RATE,out)

    from recorded_audio import master
    master()
