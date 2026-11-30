"""Original, deterministic night textures for Shrine City. Requires NumPy and Pillow."""
import math
from pathlib import Path
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
DEST = ROOT / 'Assets/_DeadlyJenga/Presentation/Resources/ShrineCity'
rng = np.random.default_rng(187)

def noise(w, h, x_cells, y_cells):
    grid = rng.random((y_cells, x_cells), dtype=np.float32)
    x = np.arange(w, dtype=np.float32)*x_cells/w
    y = np.arange(h, dtype=np.float32)*y_cells/h
    i, j = x.astype(int), y.astype(int)
    u, v = x-i, y-j
    u, v = u*u*(3-2*u), v*v*(3-2*v)
    a = grid[j[:, None], i]*(1-u) + grid[j[:, None], (i+1)%x_cells]*u
    b = grid[(j[:, None]+1)%y_cells, i]*(1-u) + grid[(j[:, None]+1)%y_cells, (i+1)%x_cells]*u
    return (a*(1-v[:, None])+b*v[:, None]).astype(np.float32)

def save(name, rgb):
    Image.fromarray(np.uint8(np.clip(rgb, 0, 1)*255+.5)).save(DEST/(name+'.png'))

n = 2048
x = np.arange(n, dtype=np.float32)[None, :]/n
y = np.arange(n, dtype=np.float32)[:, None]/n
grain = noise(n,n,256,296)
dust = noise(n,n,82,77)
age = noise(n,n,17,19)
ridge = (1+np.cos(2*np.pi*x*8))/2
course = np.mod(y*8,1)
lap = np.exp(-((course-.055)/.025)**2)
height = np.clip(.27+.43*ridge**3-.23*lap+.08*dust,0,1)
tile = .65+.18*ridge-.29*lap+.16*(age-.5)+.095*(grain-.5)
save('Ceramic',np.stack([tile,height,.50+.31*dust],axis=-1))
fibres = noise(n,n,163,8)
long_grain = noise(n,n,41,5)
plank = np.mod(x*6,1)
joints = np.exp(-((plank-.012)/.012)**2)
wood = .63+.24*fibres+.15*long_grain-.38*joints+.045*grain
save('Timber',np.stack([wood,.28+.48*fibres-.15*joints,.32+.55*age],axis=-1))
pore = noise(n,n,151,163)
stone = .61+.18*dust+.19*pore+.11*age
split = np.exp(-((np.mod(y*5+(.25*(np.floor(x*5)%2)),1)-.025)/.024)**2)
save('Mineral',np.stack([stone-.15*split,.31+.37*pore-.15*split,.46+.50*grain],axis=-1))

# Periodic panorama laid out for the existing cylindrical lake reflection projection.
w,h=4096,2048
u=np.arange(w,dtype=np.float32)[None,:]/w
v=1-np.arange(h,dtype=np.float32)[:,None]/(h-1)
z=(v-.214)*49
glow=np.exp(-np.maximum(z,0)*.083)
sky=np.zeros((h,w,3),dtype=np.float32)
cloud=noise(w,h,13,38)*.52+noise(w,h,31,102)*.33+noise(w,h,93,190)*.15
cloud=np.maximum(0,cloud-.49)*np.exp(-((z-10)/14)**2)
for c,(dark, horizon, haze) in enumerate(zip((.026,.043,.095),(.177,.263,.352),(.10,.146,.22))):
    sky[:,:,c]=dark+horizon*glow+cloud*haze
d=np.abs((u-.498+.5)%1-.5)
fuji=np.maximum(0,15.7*(1-(d/.125)**.64)) + 2.4
silhouette=np.where(d<.011, np.minimum(fuji,15.6+.51*np.cos((u-.498)*269)),fuji)
silhouette+=.35*np.sin(u*413)+.21*np.sin(u*767)
mountain=z<silhouette
snow=mountain & (z>8.5+.9*np.sin(u*540)+.85*np.sin(u*941)) & (d<.077)
rock=.05*noise(w,h,129,84)+.084*glow
for c,(base,snow_tone) in enumerate(zip((.087,.142,.218),(.38,.49,.62))):
    sky[:,:,c]=np.where(mountain,base+rock,sky[:,:,c])
    sky[:,:,c]=np.where(snow,snow_tone-.14*cloud-.055*noise(w,h,192,90),sky[:,:,c])
for layer,(height,freq,shade) in enumerate(((4.8,11,(.13,.212,.286)),(3.45,17,(.097,.164,.22)),(1.9,25,(.063,.111,.140)))):
    ridge=height+.79*np.sin(2*np.pi*(u*freq+.13*layer))+.56*np.sin(2*np.pi*(u*(freq+19)+.24))+.28*np.sin(2*np.pi*u*101)
    if layer==2:ridge+=.19*np.maximum(0,np.sin(2*np.pi*u*732))**3+.13*np.sin(2*np.pi*u*467)
    mix=np.clip((ridge-z)*1.7,0,1)
    sky=sky*(1-mix[:,:,None])+np.array(shade,dtype=np.float32)*mix[:,:,None]
mist=np.exp(-((z-.35)/1.27)**2)*(.14+.19*noise(w,h,11,17))
sky=sky*(1-mist[:,:,None])+np.array((.268,.374,.435))*mist[:,:,None]
save('Fuji Night',sky)
