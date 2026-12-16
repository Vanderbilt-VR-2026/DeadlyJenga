from pathlib import Path
import pickle,sys,cv2,numpy as np
# One 128px tile per storey. Coordinates span +/- 16 metres in building space.
dest=Path(sys.argv[1])/'Presentation/Visuals/Resources/Mainland/Courts.bytes'
sheet=np.zeros((2048,2048,2),'u1')
offsets=bytearray()
first=0
for number in range(1,127):
 name,levels,objects,meshes=pickle.load(open(Path(sys.argv[2])/str(number),'rb'))
 offsets.append(first)
 layers=np.zeros((levels,3,256,256),'f')
 for col,n,t,c,k,m in objects:
  if c[3]<.4:continue
  w=meshes[k][0]@m[:,:3].T+m[:,3]
  lo=w.min(0);hi=w.max(0)
  level=int(np.clip((lo[2]+.10)//4.8,0,levels-1))
  bottom=lo[2]-4.8*level;top=hi[2]-4.8*level
  if top<.11 or bottom>4.65:continue
  a,b,l=layers[level]
  x,y=np.rint(lo[:2]*8+128).astype(int)
  u,v=np.rint(hi[:2]*8+128).astype(int)
  if max(u-x,v-y)>160 and min(u-x,v-y)>16:continue
  if bottom<.42:
   cv2.rectangle(a,(int(x),int(y)),(int(u),int(v)),1,-1)
  if bottom<1.6:
   cv2.rectangle(b,(int(x-2),int(y+1)),(int(u-2),int(v+1)),1,-1)
  if c[2]>.39 and c[2]<.48 and c[0]>.999 and c[1]>.9 and bottom>1:
   cv2.circle(l,((x+u)//2,(y+v)//2),5,1,-1)
 for a,b,l in layers:
  shadow=.65*cv2.GaussianBlur(a,(0,0),1.4)+.55*cv2.GaussianBlur(b,(0,0),4.2)
  glow=cv2.GaussianBlur(l,(0,0),10)*4
  x=first%16*128;y=first//16*128
  tile=cv2.resize(np.stack([shadow,glow],axis=-1),(128,128),interpolation=cv2.INTER_AREA)
  sheet[y:y+128,x:x+128]=np.rint(tile.clip(0,1)*255)
  first+=1
assert first==178
dest.write_bytes(bytes(offsets)+sheet.tobytes())
print(first,sheet.max(axis=(0,1)),sheet.mean(axis=(0,1)))
