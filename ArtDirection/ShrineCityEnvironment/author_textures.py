"""Original, deterministic night textures for Shrine City. Requires NumPy and Pillow."""
import json
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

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

# Periodic angular panorama. The shader maps zero elevation to v=.27.
w, h = 4096, 2048
u = np.arange(w, dtype=np.float32)[None, :] / w
phase = u * (2*np.pi)
v = 1 - np.arange(h, dtype=np.float32)[:, None] / (h - 1)
elevation = (v - .27) / 1.23
height = elevation * 100
cloud_noise = noise(w,h,18,22)*.54 + noise(w,h,52,75)*.31 + noise(w,h,127,181)*.15
cloud = np.clip((cloud_noise-.39)*2.05,0,1)*np.exp(-((height-17)/21)**2)
high_cloud = np.maximum(0,noise(w,h,20,31)-.30)*np.exp(-((height-30)/19)**2)
horizon = np.exp(-np.maximum(height,0)*.071)
sky = np.empty((h,w,3),dtype=np.float32)
for c,(zenith, dusk, backlight) in enumerate(zip((.065,.108,.211),(.27,.35,.45),(.19,.26,.33))):
    sky[:,:,c] = zenith + dusk*horizon + cloud*backlight*.53 - high_cloud*backlight*.36

# The broad volcanic base, saddle shoulders and snow gullies have separately authored profiles.
azimuth = (u-.5+.5)%1-.5
distance = np.abs(azimuth)
profile = np.interp(distance,[0,.006,.017,.032,.055,.077,.126,.19],
                   [15,14.7,13.4,11.5,8.4,6.1,3.1,.4]).astype(np.float32)
profile += .24*np.sin(phase*81) + .13*np.sin(phase*151)
rear = 4.2 + 1.18*np.cos(phase*7) + .66*np.sin(phase*20) + .24*np.sin(phase*110)
gully = azimuth + .0019*(15-height)*np.sign(azimuth)
snow_line = 9.2 + .85*np.cos(azimuth*255) + .52*np.sin(gully*740) + .37*np.sin(gully*1311)
face = np.clip(.56-azimuth*7+.16*np.sin(azimuth*774)+.09*np.sin(azimuth*1623),0,1)
rock = noise(w,h,204,130)
highland = np.clip((profile-height)*2.8,0,1)
ice = np.clip((height-snow_line+(rock-.5)*1.45)*.54,0,1)*np.clip((.068-distance)*95,0,1)
for c,(far, foothill, summit) in enumerate(zip((.16,.216,.307),(.18,.244,.339),(.59,.70,.83))):
    behind = np.clip((rear-height)*1.7,0,1)
    sky[:,:,c] = sky[:,:,c]*(1-behind) + (far+.025*rock)*behind
    mountain = foothill + face*.057 + (rock-.5)*.034
    mountain = mountain*(1-ice) + (summit-.16*face+.051*rock)*ice
    sky[:,:,c] = sky[:,:,c]*(1-highland) + mountain*highland

for level, frequency, shade in ((2.3,70,(.15,.21,.30)), (1.25,122,(.10,.15,.23)), (.48,183,(.056,.096,.134))):
    ridge = level+.36*np.sin(phase*int(round(frequency/6.283185)))+.22*np.sin(phase*66)+.12*np.sin(phase*189)
    if level < 1:
        ridge += .28*np.maximum(0,np.sin(phase*418))**3 + .13*np.maximum(0,np.sin(phase*620))
    opacity = np.clip((ridge-height)*3.2,0,1)
    sky = sky*(1-opacity[:,:,None])+np.asarray(shade,dtype=np.float32)*opacity[:,:,None]
mist = np.exp(-((height-.52)/1.4)**2)*(.16+.26*noise(w,h,13,21))
sky = sky*(1-mist[:,:,None])+np.asarray((.39,.477,.55),dtype=np.float32)*mist[:,:,None]
save('Fuji Night',sky)

# Project existing static mud and rock footprints. No geometry is exported or modified.
# R describes the feathered shallows and G the immediate wet edge.
size = 1024
extent = 280
land = Image.new('L',(size,size))
draw = ImageDraw.Draw(land)
layout = ROOT / 'Assets/_DeadlyJenga/World/Maps/Resources/ShrineCityBodies.json'
for ground in json.loads(layout.read_text(encoding='utf-8'))['ground']:
    name = ground['name'].lower()
    if not any(word in name for word in ('mud','islet','bamboo clearing','retaining stone')):
        continue
    points = np.asarray(ground['v']).reshape(-1,3)
    uv = np.column_stack((.5+points[:,0]/extent,.5-points[:,2]/extent))*size
    for triangle in np.asarray(ground['t']).reshape(-1,3):
        draw.polygon([tuple(uv[index]) for index in triangle],fill=255)
near = land.filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(1.2))
shallows = land.filter(ImageFilter.MaxFilter(19)).filter(ImageFilter.GaussianBlur(6))
Image.merge('RGB',(shallows,near,land)).save(DEST/'Marsh Banks.png')
