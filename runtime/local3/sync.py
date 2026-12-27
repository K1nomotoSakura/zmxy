"""Loopback bridge. The parent owns the authenticated connection and our lifetime."""
import sys, threading, secrets, base64, json
from pathlib import Path
from urllib.parse import urlsplit
from datetime import datetime
from http.server import ThreadingHTTPServer, BaseHTTPRequestHandler
sys.path.insert(0, str(Path(__file__).resolve().parent))
import outfit
import guest_world
root = Path(__file__).resolve().parents[2]
games = root / "games/3"
try:
    source = (games/'run/gamefile.swf').read_bytes()
    guest = '--replica' in sys.argv
    movie = guest_world.prepare(source, guest)
    del source
except (ValueError, OSError):
    print("UNSUPPORTED", flush=True)
    sys.exit(2)
token = secrets.token_hex(16)
lock = threading.Lock()
pending = []
ended = False

class Bridge(BaseHTTPRequestHandler):
    def log_message(self,*args): pass
    def reply(self,data,kind='text/plain'):
        self.send_response(200)
        self.send_header('Content-Length',str(len(data)))
        self.send_header('Cache-Control','no-store')
        self.send_header('Content-Type',kind)
        self.end_headers()
        self.wfile.write(data)
    def do_POST(self):
        if self.path != '/'+token: return self.send_error(403)
        size = int(self.headers.get('Content-Length','0'))
        if not 0<size<=131072: return self.send_error(413)
        data=self.rfile.read(size)
        with lock:
            if not ended: print(base64.b64encode(data).decode(),flush=True)
            answer=b'['+b','.join(pending)+b']' if not ended else b'null'
            pending.clear()
        self.reply(answer)
    def do_GET(self):
        name=urlsplit(self.path).path[1:]
        if name in ('time','diag'):
            return self.reply(datetime.now().strftime('{"time":"%Y-%m-%d %H:%M:%S"}').encode())
        if not name.endswith('.swf') or any(c in name for c in '/\\:'): return self.send_error(404)
        path={'launcher.swf':root/'runtime/Sync.swf','original.swf':games/'compat/launcher.swf'}.get(name,games/'run'/name)
        if not path.is_file():
            data=outfit.fallback(games/'run',name)
            if data is None:return self.send_error(404)
            return self.reply(data,'application/x-shockwave-flash')
        if name=='gamefile.swf':
            data=movie
        else:
            data=path.read_bytes()
        if name in ('original.swf','gamefile.swf'):
            import zlib
            body=zlib.decompress(data[8:]) if data[:3]==b'CWS' else data[8:]
            body=body.replace(b'127.0.0.1:8765',('127.0.0.1:%d'%self.server.server_port).encode())
            data=b'FWS'+data[3:8]+body
        self.reply(data,'application/x-shockwave-flash')

ThreadingHTTPServer.allow_reuse_address = False
for port in range(8860,8890):
    try:
        server=ThreadingHTTPServer(('127.0.0.1',port),Bridge)
        break
    except OSError:
        continue
else:
    raise OSError('No free loopback port')
with server as http:
    print(str(http.server_port)+' '+token,flush=True)
    threading.Thread(target=http.serve_forever,daemon=True).start()
    # Keep the TCP channel active even while Flash is loading a level.
    done=threading.Event()
    def heartbeat():
        msg=base64.b64encode(b'{"ready":false,"items":[]}').decode()
        while not done.wait(4):
            with lock:
                if ended:return
                print(msg,flush=True)
    threading.Thread(target=heartbeat,daemon=True).start()
    for line in sys.stdin:
        with lock:
            if line.strip()=='END':
                ended=True
            elif not ended:
                data=base64.b64decode(line)
                msg=json.loads(data)
                if msg.get('items'):
                    if len(pending)>=720:ended=True
                    else:pending.append(data)
                elif msg.get('ready') and not pending:
                    pending.append(data)
    done.set()
    http.shutdown()

