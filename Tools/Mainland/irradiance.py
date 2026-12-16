"""Bake contact darkening and diffuse lamp bounce in storey-local volumes."""
from pathlib import Path
import sys,pickle,gzip
import numpy as np
from scipy.ndimage import gaussian_filter,maximum_filter

target=Path(sys.argv[1])/'Presentation/Visuals/Resources/Mainland/Bounce.bytes'
# RG8. A floor occupies 26 x 26 x 5.4 metres padded on every axis.
atlas=np.zeros((54,640,640,2),np.uint8)
index=0
for number in range(1,127):
 name,count,objects,meshes=pickle.load(open(Path(sys.argv[2])/str(number),'rb'))
 fields=np.zeros((count,2,18,80,80),'f')
 for group,label,kind,color,key,matrix in objects:
  if color[3]<.4 or kind=='FONT':continue
  v=meshes[key][0]@matrix[:,:3].T+matrix[:,3]
  low=v.min(0);high=v.max(0)
  level=int(np.clip((low[2]+.15)//4.8,0,count-1))
  base=np.array([-13,-13,level*4.8-.3])
  if low[2]-base[2]>5.1:continue
  a,b=((np.stack([low,high])-base)*[80/26,80/26,18/5.4]).astype(int)
  if np.any(b<0) or np.any(a>=[80,80,18]):continue
  a=np.maximum(a,0);b=np.minimum(b,[79,79,17])
  solid,source=fields[level]
  if color[0]>.99 and color[1]>.88 and .39<color[2]<.48:
   source[tuple(((a+b)//2)[::-1])]=1
  if np.prod(b-a+1)>7200 or kind=='CURVE':continue
  region=tuple(slice(i,j+1) for i,j in zip(a[::-1],b[::-1]))
  solid[region]=np.maximum(solid[region],.32 if np.linalg.norm(high-low)<.34 else 1.)
 for solid,source in fields:
  solid[0]=1;solid[-1]=1
  occupancy=.72*gaussian_filter(solid,1.25)+.56*gaussian_filter(solid,3.25)
  lamps=maximum_filter(source,3)
  radiance=gaussian_filter(lamps,1.6)*2.45+gaussian_filter(lamps,4)*2.7
  x=index%8*80;y=(index//8)%8*80;z=index//64*18
  atlas[z:z+18,y:y+80,x:x+80]=np.rint(np.clip(np.stack([occupancy,radiance],-1),0,1)*255)
  index+=1
 print(number,index,flush=True)
assert index==178
target.write_bytes(gzip.compress(atlas.tobytes(),compresslevel=3,mtime=0))
