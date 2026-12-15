from pathlib import Path
import numpy as np, soundfile as sf, sys
source,out=map(Path,sys.argv[1:])
for kind,folder,fire,impact,events,fps in [
('BreakTimeAR','Duo/Break Time','Cocoa crack','Biscuit scatter',[(10,'Bar out'),(21,'Foil rustle'),(36,'Bar snap')],24),
('CherryMetalFlintlock','Duo/Cherry Metal','Cherry boom','Jelly splat',[(7,'Cherry conjure'),(31,'Gumdrop seat'),(33,'Sugar charge')],24),
('MelonRush','Juice rush','Seed pop','Fruit hit',[(1,'Flip')]+[(21+i*9,'Watermelon crunch '+str(i+1)) for i in range(5)]+[(64,'Regrowth'),(86,'Latch')],30)]:
    def read(name):
        x,r=sf.read(source/folder/'Audio'/(name+'.wav'),always_2d=True)
        return np.interp(np.arange(round(len(x)*48000/r))*r/48000,np.arange(len(x)),x.mean(axis=1))
    def save(cue,x,i=1):
        assert np.max(abs(x))>.001
        sf.write(out/f'{kind}_{cue}_{i:02d}.wav',x/max(1,np.max(abs(x))*1.02),48000)
    for i in range(1,5 if fps==30 else 4):
        save('fire',read(f'{fire} {i}'),i)
        save('impact',read(f'{impact} {i}'),i)
    save('flight',read('Flight' if fps==30 else 'Flyby'))
    y=np.zeros(144000 if fps==30 else 99840)
    for frame,name in events:
        offset=round(frame*48000/fps)
        x=read(name)[:len(y)-offset]
        y[offset:offset+len(x)]+=x
    y[-960:]*=np.linspace(1,0,960)
    save('reload',y)