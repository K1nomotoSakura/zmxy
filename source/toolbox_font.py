import struct,zlib,sys,hashlib
from pathlib import Path
raw=Path(sys.argv[1]).read_bytes()
if hashlib.sha256(raw).hexdigest()!='b9ccaaa3f0ea9e262deacaca000bcfd4ed81f23714b7ef26f999731d001a8e35':
    raise ValueError('Expected v1.6.1 launcher')
b=zlib.decompress(raw[8:])
p=(5+4*(b[0]>>3)+7)//8+4
while p<len(b):
 tag=int.from_bytes(b[p:p+2],'little')
 size=tag&63;p+=2
 if size==63:
  size=int.from_bytes(b[p:p+4],'little');p+=4
 if tag>>6==82:break
 p+=size
end=p+size
abc=b.index(0,p+4)+1
i=abc+4
def u():
 global i
 v=s=0
 while True:
  x=b[i];i+=1;v|=(x&127)<<s;s+=7
  if x<128:return v
def enc(x):
 return bytes([x]) if x<128 else bytes([128|(x&127)])+enc(x>>7)
for _ in range(2):
 for j in range(u()-1):u()
n=u();i+=8*max(0,n-1)
strings=i;string_count=u();str0=i
ss=['']
for j in range(string_count-1):
 n=u();ss.append(b[i:i+n].decode());i+=n
ns=i;ns_count=u();ns0=i
spaces=['']
for j in range(ns_count-1):
 i+=1;spaces.append(ss[u()])
sets=i
for j in range(u()-1):
 for k in range(u()):u()
names=i;name_count=u();name0=i
nn=['']
for j in range(name_count-1):
 pos=i;kind=u();
 if kind in (7,13):v=spaces[u()]+'::'+ss[u()]
 elif kind in (9,14):v='*::'+ss[u()];u()
 elif kind in (27,28):v='*';u()
 else:raise Exception(kind)
 if j==381:nsset=b[i-1]
 nn.append(v)
tail=i
code=b[tail:end]

# Keep post-assignment setTextFormat calls. Initialize defaults before setting text.
assert nn[382]=='*::setTextFormat'
prop=b'\x09'+enc(string_count)+bytes([nsset])
for seq in ['2ce001d1d2d34afd0204','2ce001240d2d074afd0203','2c9a02240d2d074afd0203']:
    prefix=bytes.fromhex(seq)
    key=prefix+bytes.fromhex('4ffe0201')
    assert code.count(key)==1
    code=code.replace(key,prefix+b'\x61'+enc(name_count)+b'\x02')
# Compact page counter so it fits the 120px text field.
assert ss[454:457]==['第 ', ' 页   共 ', ' 项'] and ss[451]==' / '
ss[454:457]=['', '页 · ', '项']
ss[451]='/'
chars=b''.join(enc(len(t))+t for t in (v.encode() for v in ss[1:]))
field=b'defaultTextFormat' 
data=b[p:strings]+enc(string_count+1)+chars+enc(len(field))+field
data+=b[ns:names]+enc(name_count+1)+b[name0:tail]+prop+code
body=b[:p-4]+struct.pack('<I',len(data))+data+b[end:]
Path(sys.argv[2]).write_bytes(raw[:4]+struct.pack('<I',len(body)+8)+zlib.compress(body,9))
