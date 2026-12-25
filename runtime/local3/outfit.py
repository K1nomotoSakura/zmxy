"""Serve the player's own default body if a fashion sheet is absent."""
import re
import struct
import zlib

def fallback(folder, name):
    m = re.fullmatch(r'(ROLE[123]|ROLE4_ARROW|ROLE4_SHOVEL)_(6|7|8|10|12)\.swf', name)
    if not m or (folder / name).is_file():
        return None
    source = folder / (m[1] + '_0.swf')
    if not source.is_file():
        return None
    data = source.read_bytes()
    if data[:3] != b'CWS':
        return None
    body = zlib.decompress(data[8:])
    old, new = source.stem.encode('ascii'), name[:-4].encode('ascii')
    # Rebind the AVM2 class name and SymbolClass export. Do not touch bitmap data.
    pos = (5 + 4*(body[0] >> 3) + 7)//8 + 4
    out = bytearray(body[:pos])
    changed = set()
    while pos < len(body):
        start = pos
        tag, = struct.unpack_from('<H',body,pos)
        pos += 2
        size = tag & 63
        kind = tag >> 6
        if size == 63:
            size, = struct.unpack_from('<I',body,pos)
            pos += 4
        block = body[pos:pos+size]
        pos += size
        if kind in (82,76) and old in block:
            a,b = old + b'\0',new + b'\0'
            if kind == 82:
                a,b = bytes([len(old)])+old,bytes([len(new)])+new
            if block.count(a)!=1:
                return None
            block = block.replace(a,b)
            out.extend(struct.pack('<HI',(kind<<6)|63,len(block)))
            out.extend(block)
            changed.add(kind)
        else:
            out.extend(body[start:pos])
    if changed != {82,76}:
        return None
    return data[:4]+struct.pack('<I',len(out)+8)+zlib.compress(out)
