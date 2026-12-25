# Rebuild only Toolbox.renderList and Toolbox.selectItem in the supplied compatibility SWF.
# No changes to fill, equipment identity, inventory or saved data.
import hashlib,sys,zlib,struct
from pathlib import Path
raw=Path(sys.argv[1]).read_bytes()
if hashlib.sha256(raw).hexdigest()!='a64650d3183b4f36d114f8f0e81671a0214df2c9900843faff8ef28d611df0a2':
    raise ValueError('Expected v1.6 compatible launcher.swf')
b=zlib.decompress(raw[8:])
p=(5+4*(b[0]>>3)+7)//8+4
while p<len(b):
    tag=int.from_bytes(b[p:p+2],'little')
    size=tag&63;p+=2
    if size==63:
        size=int.from_bytes(b[p:p+4],'little');p+=4
    if tag>>6==82:break
    p+=size
assert tag&63==63
end=p+size
i=b.index(0,p+4)+5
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
strings=i
ss=['']
for j in range(u()-1):
    n=u();ss.append(b[i:i+n].decode());i+=n
data=b[i:end]
ss[380]='造梦西游3 工具箱 —— 自选道具 / 自定义属性'
ss[460]='\n类型：'
ss[461]='   职业：'
ss[464]='\n品质：'
types={'zbwq':'武器','zbfj':'防具','zbsp':'饰品','zbfb':'法宝','zbwp':'物品','zbtx':'头衔','zbsz':'时装','wpqhs':'强化石'}
# These titles have identical names and grades but belong to different events.
years={'_zmxy'+grade+'xnkl'+year:'（'+year+'年）' for grade in ('pt','yx','jl','ss') for year in ('2014','2017','2018')}
hx=bytes.fromhex
add=b'\xa0'
def literal(s):
    if s not in ss:ss.append(s)
    return b'\x2c'+enc(ss.index(s,1))
def off(n):return n.to_bytes(3,'little',signed=True)
def lookup(key,table,default):
    # AVM2: test the display-only value against each known identifier.
    result=literal(default)
    for k,v in reversed(list(table.items())):
        hit=literal(v)+b'\x10'+off(len(result))
        result=key+literal(k)+b'\x14'+off(len(hit))+hit+result
    return result
def label(it):
    return it+hx('66c203')+lookup(it+hx('66d703'),years,'')+add
def category(it):return lookup(it+hx('669803'),types,'其他')
def grade(it):return lookup(it+hx('66eb03668004'),{' '.join(t):t for t in ('普通','精良','史诗','优秀','邪灵','传说','魂器')},'其他')
def rewrite(header,first,last,expr,loop):
    global data
    start=data.index(hx(header))
    body=start+len(hx(header))
    length=614 if loop else 82
    code=data[body:body+length]
    assert code.endswith(b'\x47') and data[body+length]==0
    a=code.index(hx(first));z=code.index(hx(last),a)
    diff=len(expr)-(z-a)
    code=code[:a]+expr+code[z:]
    if loop:
        # The two loop branches straddle the new expression.
        code=code.replace(hx('10930100'),b'\x10'+off(403+diff)).replace(hx('1561feff'),b'\x15'+off(-415-diff))
    data=data[:start]+bytes([data[start],8])+data[start+2:start+5]+enc(len(code))+code+data[body+length:]
it=hx('65016c05')
row=label(it)+literal('    【')+add+category(it)+add+literal(' · ')+add+grade(it)+add+literal('】')+add
rewrite('3006020a0ce604','65016c072cc203','61f902',row,True)
it=hx('d1')
job=hx('d266ec032c0113090000d266ec0382100400002ccf0382')
detail=label(it)+literal('   【')+add+grade(it)+add+literal('】')+add+hx('2ccc03a0')+category(it)+add+hx('2ccd03a0')+job+add
rewrite('310403090a52','d166c2032ccc03','61f902',detail,False)
payload=b[p:strings]+enc(len(ss))+b''.join(enc(len(t))+t for t in (s.encode() for s in ss[1:]))+data
body=b[:p-4]+struct.pack('<I',len(payload))+payload+b[end:]
Path(sys.argv[2]).write_bytes(raw[:4]+struct.pack('<I',len(body)+8)+zlib.compress(body,9))

