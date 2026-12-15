from pathlib import Path
import struct,numpy as np,sys,gzip,io
a=Path(sys.argv[1]);p=a/'Presentation/Visuals/Resources/Mainland'
plan=open(a/'GameSession/Session/Resources/Mainland/Parcels.bytes','rb')
def read(s,fmt):return struct.unpack('<'+fmt,s.read(struct.calcsize('<'+fmt)))
def num(s):return read(s,'i')[0]
far=gzip.open(p/'District.bytes')
def decode(s):
 total=0
 for _ in range(num(s)):
  n,m=read(s,'ii')
  n=abs(n)
  assert 0<n<65536 and m%3==0
  size=n*(10 if s is far else 14)
  assert len(s.read(size))==size
  idx=np.frombuffer(s.read(m*2),'<u2')
  assert len(idx)==m and idx.max()<n
  total+=m//3
 return total
assert num(plan)==126
tot=[0,0];blocked=[]
for i in range(1,127):
 name=plan.read(num(plan)).decode()
 L,x,z,u,v=read(plan,'i4f')
 for _ in range(num(plan)):
  a1,b,c,w,h,d=read(plan,'6f')
  assert min(w,h,d)>0
  if abs(a1)<w/2+.29 and c+d/2>z-2.29 and c-d/2<-3.71 and abs(b-.42)<h/2+.29:blocked.append(name)
 tot[0]+=decode(far)
 with gzip.open(p/f'{i:03}.bytes') as detail:
  tot[1]+=decode(detail);assert not detail.read()
assert not plan.read() and not far.read()
print(tot,'Blocked',blocked[:5],len(blocked))
