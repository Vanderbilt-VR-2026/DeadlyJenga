"""Tileable finishing maps for wafer, stone, woven fabric and lacquer."""
from pathlib import Path
from scipy.ndimage import gaussian_filter
import numpy as np,sys
rng=np.random.default_rng(2154)
y,x=np.mgrid[:512,:512]/512.
def noise(s):
 n=gaussian_filter(rng.normal(size=x.shape),s,mode='wrap')
 return n/n.std()
warp=noise(14)*.025+noise(3)*.003
grain=np.sin((x+warp)*np.pi*48)*.2+noise((13,1))*.55+noise((3,.4))*.25
vein=np.abs(np.sin((x+y+warp*3+.05*noise(32))*np.pi*3))
stone=.18*noise(8)+noise(1)*.1-.82*np.exp(-vein*12)
fabric=np.sin(x*2*np.pi*80)*np.sin(y*2*np.pi*80)*.9+.19*noise(.5)
pores=.5*noise(.7)+.18*noise(3)+.16*noise(13)
buf=(127+np.stack([grain,stone,fabric,pores],-1)*66).clip(0,255).astype('u1')
(Path(sys.argv[1])/'Presentation/Visuals/Resources/Mainland/Surfaces.bytes').write_bytes(buf.tobytes())
