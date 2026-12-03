"""Bake the two gable signs' tube silhouettes into a single daylight glow card (Unity X-facing)."""
import gzip, json, struct, sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter, ImageChops
r=Path(sys.argv[1])
data=gzip.decompress((r/'ResortSurfaces.bytes').read_bytes());offset=0
width,height=2048,192
mask=Image.new('L',(width,height));draw=ImageDraw.Draw(mask)
for mat in json.loads((r/'ResortFinishes.json').read_text())['materials']:
    n,k=struct.unpack_from('<ii',data,offset);offset+=8
    if mat['name']=='Bent cyan neon glass':
        coords=[((8.42-v[2])/8.84*width,(6.985-v[1])/.77*height) for v in struct.iter_unpack('<8f',data[offset:offset+32*n])]
        for tri in struct.iter_unpack('<III',data[offset+32*n:offset+32*n+4*k]):
            draw.polygon([coords[i] for i in tri],fill=255)
    offset+=32*n+4*k
assert mask.getbbox()
soft=mask.filter(ImageFilter.GaussianBlur(4))
halo=ImageChops.add(soft.point(lambda v:int(v*.78)),mask.filter(ImageFilter.GaussianBlur(10)).point(lambda v:int(v*.67)))
core=mask.point(lambda v:int(v*.90))
result=Image.merge('RGB',(core.point(lambda v:int(v*.58)),ImageChops.add(core,halo),ImageChops.add(core,halo)))
result.save(r/'Studio'/'GableTubeGlow.png')
