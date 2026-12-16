import sys,pickle,struct
from pathlib import Path

# Four mint crowns per facade, in the same local coordinates as pack.py.
anchors=bytearray()
for i in range(1,127):
    with (Path(sys.argv[2])/str(i)).open('rb') as source:
        _,_,objects,_=pickle.load(source)
    shrubs=[m for _,name,_,_,_,m in objects if name.split('.')[0]=='Pistachio topiary']
    assert len(shrubs)==4
    for m in shrubs:
        anchors+=struct.pack('<fff',*m[[0,2,1],3])
(Path(sys.argv[1])/'Presentation/Visuals/Resources/Mainland/Planting.bytes').write_bytes(anchors)
