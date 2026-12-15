import sys,pickle,gzip,struct,math
from pathlib import Path
import numpy as np
A=Path(sys.argv[1]);R=A/'Presentation/Visuals/Resources/Mainland';G=A/'GameSession/Session/Resources/Mainland'
for d in (R,G):d.mkdir(exist_ok=True,parents=True)
def rings(n,profile):
 v=[(r*math.cos(i*math.tau/n),r*math.sin(i*math.tau/n),z) for z,r in profile for i in range(n)]
 f=[]
 for j in range(len(profile)-1):
  for i in range(n):
   a=j*n+i;b=j*n+(i+1)%n
   f.extend([(a,b,a+n),(a+n,b,b+n)])
 for i in range(1,n-1):
  h=len(v)-n;f.extend([(0,i+1,i),(h,i+h,i+h+1)])
 return np.array(v,'f'),np.array(f,'i')
ball=rings(8,[(math.sin(t),math.cos(t)) for t in (-1.45,-.8,0,.8,1.45)])
tube=rings(8,[(-.5,1),(.5,1)])
cube,faces=rings(4,[(-1,1),(1,1)])
cube[:,:2]=np.sign(np.round(cube[:,:2]@np.array([[1,1],[-1,1]]),2))
def box(lo,hi):return (hi+lo)*.5+cube*((hi-lo)*.5),faces
def I(i):return struct.pack('<i',i)
class Batch:
 def __init__(self):
  self.data=[];self.reset();self.tris=0
 def reset(self):self.verts=[];self.indices=[];self.n=0
 def flush(self):
  if not self.n:return
  t=np.concatenate(self.indices).astype('<u2')
  self.data.append(I(self.n)+I(t.size)+b''.join(self.verts)+t.tobytes());self.reset()
 def add(self,w,f,c):
  if self.n+len(w)>24000:self.flush()
  assert len(w)<65536 and abs(w).max()<127
  v=np.empty((len(w),10),'u1');v[:,:6]=np.rint(w[:,[0,2,1]]*256).astype('<i2',order='C').view('u1')
  v[:,6:]=c
  self.verts.append(v.tobytes());self.indices.append(f+self.n);self.n+=len(w);self.tris+=len(f)
 def end(self):self.flush();return I(len(self.data))+b''.join(self.data)
far=bytearray();plan=bytearray(I(126))
for i in range(1,127):
 name,L,objs,meshes=pickle.load(open(Path(__file__).parent/'pieces'/str(i),'rb'))
 bounds=[];blocks=[];low=Batch();high=Batch();colors={}
 for col,n,t,c,k,M in objs:
  n=n.split('.')[0]
  v,f=meshes[k]
  if t=='MESH':
   if len(v)==48:v,f=box(v.min(0),v.max(0))
   elif len(v)==314:v,f=ball
   elif len(v)==80:v,f=tube
  w=v@M[:,:3].T+M[:,3];lo=w.min(0);hi=w.max(0);sz=hi-lo
  bounds.extend((lo,hi))
  if c not in colors:colors[c]=tuple(int(min(1,max(0,x))**(1/2.2)*255+.5) for x in c[:3])+(255,)
  rgb=colors[c]
  if c[3]>.4:high.add(w,f,rgb)
  structural=n in ('Rear wall','Side bay','Side wall','Side header','Shopfront','Central light','Walkable floor','Suite divider','Suite wall','Suite return','Lintel','Porcelain column','Balustrade','Transom','Frieze','Side sill','Suite jamb')
  if structural and hi[2]>.01 or ('Level' in col and not 'structure' in col and sz[2]>.47 and min(sz[:2])>.45 and max(sz[:2])<5 and lo[2]%4.8<.35 and abs(lo[0]+hi[0])>3.5):
   if n=='Balustrade':lo=lo.copy();lo[2]-=1
   blocks.append(struct.pack('<6f',*((lo+hi)*.5)[[0,2,1]],*(hi-lo)[[0,2,1]]))
  if (structural and 'Suite' not in n) or n in ('Corner pier','Cornice','Mullion','Stair tread') or (col in ('Skyline','Signature entrance','Promenade','Facade details') and max(sz)>1.4 and sorted(sz)[1]>.3) or (not col.startswith('Level') and max(sz)>2.8) or (t=='MESH' and sz.prod()>2):
   if c[3]<.4:rgb=(99,174,192,255)
   if t=='FONT':continue
   if len(w)>8 or n=='Stair tread':
    if n=='Stair tread':continue
    if min(sz)<.10 or max(sz)<1:continue
    w,f=box(lo,hi)
   low.add(w,f,rgb)
 b=np.array(bounds);mn=b.min(0);mx=b.max(0)
 nm=name.encode();plan+=I(len(nm))+nm+struct.pack('<i4f',L,*mn[:2],*mx[:2])+I(len(blocks))+b''.join(blocks)
 far+=low.end()
 (R/f'{i:03}.bytes').write_bytes(gzip.compress(high.end(),3,mtime=0))
 print(i,L,len(blocks),low.tris,high.tris,*np.round([*mn,*mx],1),flush=True)
(R/'District.bytes').write_bytes(gzip.compress(far,3,mtime=0))
(G/'Parcels.bytes').write_bytes(plan)
