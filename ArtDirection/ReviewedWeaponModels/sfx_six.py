"""Original deterministic synth. Pass an output folder. Requires numpy."""
import wave,sys
import numpy as np
from pathlib import Path
out=Path(sys.argv[1]);out.mkdir(exist_ok=True,parents=True)
sr=48000
rng=np.random.default_rng(375642)
for k,name in enumerate(["MacaronMaul","GlazeChain","GeodePop","FudgeTwins","BearKnuckles","HoneyHavoc"]):
 for cue in ('swing','hit-player','hit-block'):
  for take in range(1,4):
   swing=cue=='swing'
   block=cue=='hit-block'
   duration=[.52,.57,.63,.29,.33,.55][k]
   t=np.arange(round(duration*sr))/sr
   rate=rng.uniform(.94,1.06)
   def chirp(f,g,seconds,at=0,vol=1):
    u=np.maximum(t-at,0);v=u/seconds
    return vol*np.sin(6.283185*rate*(g*u+(f-g)*seconds*.25*(1-np.exp(-v*4))))*np.exp(-4*v)*np.minimum(u*1300,1)
   def noise(width):
    return np.convolve(rng.normal(size=len(t)),np.ones(width)/np.sqrt(width),'same')
   h=[.17,.15,.185,.079,.093,.14][k]
   body=(.16*noise(63)+.076*noise(9))*np.exp(-((t-h)/(.53*h))**2)
   hit=.009 if not swing else h
   if not swing:
    body*=.14
    f=[96,145,170,189,80,109][k]*(1.48 if block else 1)
    body+=chirp(3*f,f*.55,.24,hit,.83)+chirp(710 if block else 415,110,.073,hit,.37)
    body+=noise(3 if block else 16)*np.exp(-42*abs(t-hit))*.31
   gain=.28 if swing else .64
   if k==0:
    for _ in range(24):
     body+=chirp(rng.uniform(1500,5100),920,.014,hit+rng.uniform(0,.12),gain*.28)
    body+=chirp(390,165,.24,hit,gain*.58)
   elif k in (1,2):
    for j in range(6):
     base=([1320,1755,2130] if k==1 else [790,1185,1580])[j%3]
     at=hit+j*(.027 if k==1 else .013)
     body+=chirp(base*1.012,base,.088 if k==1 else .394,at,gain*.31)
     body+=chirp(base*2.74,base*2.74,.06,at,gain*.13)
   elif k==3:
    body+=noise(3)*np.exp(-((t-hit-.04)/.022)**2)*gain*.32
    for j in range(4):body+=chirp(1850+j*260,610,.042,hit+j*.015,gain*.22)
   elif k==4:
    body+=chirp(640,86,.147,hit,gain*.96)+chirp(183,465,.135,hit+.06,gain*.41)
   else:
    body+=chirp(202,176,.33,hit,gain*.28)+chirp(401,353,.26,hit,gain*.14)
    for j in range(4):body+=chirp(285+j*50,854,.098,hit+.047*j,gain*.35)
   body*=np.clip(t*600,0,1)*np.clip((duration-t)*48,0,1)
   body=np.tanh(body*.97)
   body*=min(1.8,(.55 if swing else .78)/max(abs(body)))
   with wave.open(str(out/f'{name}_{cue}_{take:02}.wav'),'wb') as w:
    w.setparams((1,2,sr,0,'NONE','NONE'));w.writeframes((body*32766).astype('<i2').tobytes())
