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
from scipy.ndimage import uniform_filter,maximum_filter

# A local occupancy field gives recessed details and furniture contact shadows.
def bake(items):
 points=np.concatenate([w for w,f,c in items])
 start=points.min(0)-.8
 scale=5
 dims=np.ceil((points.max(0)-start+.8)*scale).astype(int)
 occ=np.zeros(dims,'f');lit=np.zeros_like(occ)
 for w,f,c in items:
  a,b=np.floor((np.stack([w.min(0),w.max(0)])-start)*scale).astype(int)
  if c[:3]==(255,246,175):
   lit[tuple((a+b)//2)]=1
  if np.prod(b-a+1)<9000:
   occ[tuple(slice(x,y+1) for x,y in zip(a,b))]=1
 field=uniform_filter(occ,4)*.8+uniform_filter(occ,11)*.55
 warm=uniform_filter(maximum_filter(lit,5),11)*5+uniform_filter(maximum_filter(lit,9),19)*2
 for i in range(0,len(items),180):
  section=items[i:i+180]
  v=np.concatenate([w for w,f,c in section]);ns=np.array([len(w) for w,f,c in section])
  offsets=np.cumsum(ns)-ns
  idx=np.concatenate([f+off for (_,f,_),off in zip(section,offsets)])
  a,b,c=v[idx[:,0]],v[idx[:,1]],v[idx[:,2]]
  n=np.cross(b-a,c-a)
  n/=np.maximum(np.linalg.norm(n,axis=1)[:,None],1e-10)
  # Angle weighted vertex normals keep the bevels round and the main faces flat.
  vn=np.zeros_like(v)
  for j,(p,q,r) in enumerate(((a,b,c),(b,c,a),(c,a,b))):
   u=q-p;t=r-p
   angle=np.arctan2(np.linalg.norm(np.cross(u,t),axis=1),(u*t).sum(1))
   np.add.at(vn,idx[:,j],n*angle[:,None])
  vn/=np.maximum(np.linalg.norm(vn,axis=1)[:,None],1e-7)
  loc=tuple(((v-start)*scale+vn*1.6).astype(int).T)
  ao=np.clip(1.04-field[loc],.34,1)
  light=np.clip(warm[loc],0,1)
  info=np.empty((len(v),8),'u1')
  info[:,:4]=np.repeat(np.array([col for _,_,col in section],'u1'),ns,axis=0)
  info[:,3]=np.rint(ao*255)
  info[:,4:7]=np.rint((vn[:,[0,2,1]]+1)*127)
  info[:,7]=np.rint(light*255)
  for (w,f,c),off,size in zip(section,offsets,ns):
   yield w,f,info[off:off+size]

def refined(v,f,t,key):
 if t!='MESH':return v,f
 if len(v)==314:
  if key<.28:return smallball
  return sphere
 if len(v)==80:return cylinder if key>.24 else thin
 return v,f

def pane(lo,hi):
 j=np.argmin(hi-lo)
 vs=(hi+lo)*.5+cube*((hi-lo)*.5)
 vs[:,j]=(hi[j]+lo[j])*.5
 v=np.unique(vs,axis=0)
 return v,np.array([[0,1,2],[1,3,2]],'i')

smallball=rings(10,[(math.sin(t),math.cos(t)) for t in np.linspace(-1.53,1.53,7)])
sphere=rings(16,[(math.sin(t),math.cos(t)) for t in np.linspace(-1.54,1.54,10)])
cylinder=rings(20,[(-.5,1),(.5,1)])
thin=rings(12,[(-.5,1),(.5,1)])

class Batch:
 def __init__(self,detail=False,glass=False):
  self.detail=detail;self.glass=glass
  self.data=[];self.reset();self.tris=0
 def reset(self):self.verts=[];self.indices=[];self.n=0
 def flush(self):
  if not self.n:return
  t=np.concatenate(self.indices).astype('<u2')
  self.data.append(I(-self.n if self.glass else self.n)+I(t.size)+b''.join(self.verts)+t.tobytes());self.reset()
 def add(self,w,f,c):
  if self.n+len(w)>24000:self.flush()
  assert len(w)<65536 and abs(w).max()<127
  v=np.empty((len(w),14 if self.detail else 10),'u1');v[:,:6]=np.rint(w[:,[0,2,1]]*256).astype('<i2',order='C').view('u1')
  v[:,6:]=c
  self.verts.append(v.tobytes());self.indices.append(f+self.n);self.n+=len(w);self.tris+=len(f)
 def end(self):self.flush();return I(len(self.data))+b''.join(self.data)
def exterior(col,n):
 if col.startswith('Level'):
  return n in ('Rear wall','Side bay','Side wall','Side header','Shopfront','Central light','Walkable floor','Lintel','Porcelain column','Transom','Frieze','Cornice','Mullion','Glazing bar','Ribbon awning','Scallop','Window box','Lip','Sunburst arch')
 return n not in ('Berries','Flute','Filament','Porcelain chime','Street paver','Diamond','Ribbon')

def facade(low,col,n,t,c,rgb,w,f,lo,hi,sz):
 if t=='FONT' and col!='Signature entrance':return
 if c[3]<.4:rgb=(99,174,192,255)
 if t=='MESH' and len(w)==8:
  if max(sz)<.34:return
  # Collapse shallow panels to one face. Keep the relief of deep cornices.
  if min(sz)<.065 and sorted(sz)[1]>.14:
   w,f=pane(lo,hi)
 elif t!='FONT':
  if max(sz)<.4 and n!='Marquee pearl':return
  if col!='Skyline' and n not in ('Pistachio topiary','Opal globe','Glazed planter','Scallop','Marquee pearl'):
   w,f=box(lo,hi)
  elif n=='Marquee pearl':
   r=sz.max()*.5
   w=(lo+hi)*.5+np.array([[-r,0,0],[0,0,r],[r,0,0],[0,0,-r]])
   f=np.array([[0,1,2],[0,2,3]])
  elif len(w)>350:
   w,f=box(lo,hi)
 low.add(w,f,rgb)

decor_only='--decor' in sys.argv
decor=bytearray()
patterns={'Promenade runner':1,'Enamel sky':2,'Rear wall':3,'Side wall':3,'Walkable floor':4,'Roof deck':4,'Pavement':5}
district_only='--district' in sys.argv
clearance=bytearray()
far=bytearray();plan=bytearray(I(126))
for i in range(1,127):
 name,L,objs,meshes=pickle.load(open(Path(sys.argv[2])/str(i),'rb'))
 marks={};lifts={};bounds=[];blocks=[];low=Batch();high=Batch(True);glass=Batch(True,True);colors={};items=[]
 for col,n,t,c,k,M in objs:
  n=n.split('.')[0]
  visible=exterior(col,n)
  if district_only and not visible:continue
  v,f=meshes[k]
  if t=='MESH':
   if len(v)==48:v,f=box(v.min(0),v.max(0))
   elif len(v)==314:v,f=ball
   elif len(v)==80:v,f=tube
  w=v@M[:,:3].T+M[:,3];lo=w.min(0);hi=w.max(0);sz=hi-lo
  bounds.extend((lo,hi))
  if c not in colors:colors[c]=tuple(round(min(1,max(0,x))**(1/2.2)*255) for x in c[:3])+(255,)
  rgb=colors[c]
  if visible and not decor_only:facade(low,col,n,t,c,rgb,w,f,lo,hi,sz)
  if district_only:continue
  if c[3]>.4:
   raw,tri=meshes[k]
   precise,tri=refined(raw,tri,t,max(sz))
   if t=='MESH' and len(raw)==48 and max(sz)<.18:precise,tri=v,f
   if n in ("Sugar glaze","Pulled satin","Ribbon return"):
    bottom=round(float((precise@M[:,:3].T+M[:,3])[:,2].min())*256)/256
    if n=="Sugar glaze" and col=="Skyline" and bottom<4.54+(L-1)*4.8:
     lifts[len(items)]=4.65+(L-1)*4.8
    elif n!="Sugar glaze" and "salon" in col and 2.7<bottom%4.8<3.44:
     lifts[len(items)]=3.44+int(bottom//4.8)*4.8
   if n in patterns:marks[len(items)]=patterns[n]
   items.append((precise@M[:,:3].T+M[:,3],tri,rgb))
  else:
   raw,tri=meshes[k]
   if len(raw)==48 and np.count_nonzero(np.abs(M[:,:3])>.001)==3:
    paneV,paneF=pane(lo,hi)
    normal=[127]*3;normal[[0,2,1].index(int(np.argmin(sz)))]=254
    glass.add(paneV,paneF,rgb+tuple(normal)+(0,))
   else:
    glass.add(w,f,rgb+(127,127,127,0))
  structural=n in ('Rear wall','Side bay','Side wall','Side header','Shopfront','Central light','Walkable floor','Suite divider','Suite wall','Suite return','Lintel','Porcelain column','Balustrade','Transom','Frieze','Side sill','Suite jamb')
  if structural and hi[2]>.01 or ('Level' in col and not 'structure' in col and sz[2]>.47 and min(sz[:2])>.45 and max(sz[:2])<5 and lo[2]%4.8<.35 and abs(lo[0]+hi[0])>3.5):
   if n=='Balustrade':lo=lo.copy();lo[2]-=1
   blocks.append(struct.pack('<6f',*((lo+hi)*.5)[[0,2,1]],*(hi-lo)[[0,2,1]]))
 if district_only:
  far+=low.end()
  print(i,low.tris,flush=True)
  continue
 b=np.array(bounds);mn=b.min(0);mx=b.max(0)
 nm=name.encode();plan+=I(len(nm))+nm+struct.pack('<i4f',L,*mn[:2],*mx[:2])+I(len(blocks))+b''.join(blocks)
 far+=low.end()
 decor+=I(len(marks))
 batch=start=0
 for j,(w,_,_) in enumerate(items):
  if start+len(w)>24000:batch+=1;start=0
  if j in marks:decor+=struct.pack('<iiii',batch,start,len(w),marks[j])
  start+=len(w)
 if decor_only:
  print(i,len(marks),flush=True)
  continue
 clearance+=I(len(lifts))
 for j,part in enumerate(bake(items)):
  high.add(*part)
  if j in lifts:
   n=len(part[0])
   clearance+=struct.pack("<iiif",len(high.data),high.n-n,n,lifts[j])
 high.flush();glass.flush();high.data.extend(glass.data)
 (R/f'{i:03}.bytes').write_bytes(gzip.compress(high.end(),3,mtime=0))
 print(i,L,len(blocks),low.tris,high.tris,*np.round([*mn,*mx],1),flush=True)
if not decor_only:(R/'District.bytes').write_bytes(gzip.compress(far,3,mtime=0))
if district_only:sys.exit(0)
assert (G/'Parcels.bytes').read_bytes()==plan, 'Layout changed'
(R/'Decor.bytes').write_bytes(decor)
if not decor_only:(R/'Clearance.bytes').write_bytes(clearance)
