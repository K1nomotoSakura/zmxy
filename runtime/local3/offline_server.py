"""Loopback-only, offline server. No upstream network access or automatic downloads."""
import argparse
import json
import mimetypes
import os
import threading
from datetime import datetime
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import unquote, urlsplit, parse_qs
from save_format import validate_backup

HERE = Path(__file__).resolve().parent
WEB = HERE / 'www' / 'www.4399.com'
GAME = HERE / 'www/sda.4399.com/4399swf/upload_swf/ftp7/hanbao/20120107/6'
LOCK = threading.Lock()


class Handler(BaseHTTPRequestHandler):
    def log_message(self, fmt, *args):
        with LOCK:
            with (HERE / 'offline-requests.log').open('a', encoding='utf-8') as f:
                f.write(datetime.now().isoformat(timespec='seconds') + ' ' + fmt % args + '\n')

    def send(self, status, body=b'', mime='application/json; charset=utf-8'):
        self.send_response(status)
        self.send_header('Content-Type', mime)
        self.send_header('Content-Length', str(len(body)))
        self.send_header('Cache-Control', 'no-store')
        self.send_header('X-Content-Type-Options', 'nosniff')
        self.send_header('Content-Security-Policy', "connect-src 'self'; object-src 'none'")
        self.end_headers()
        if self.command != 'HEAD':
            self.wfile.write(body)

    def send_json(self, data, status=200):
        self.send(status, json.dumps(data, ensure_ascii=False).encode())

    def do_GET(self):
        url = urlsplit(self.path)
        path = unquote(url.path)
        if path == '/api/health':
            return self.send_json({'app': 'zmxy3-offline', 'root': str(HERE), 'pid': os.getpid()})
        if path == '/api/storage':
            with LOCK:
                current = self.server.saves / 'current.json'
                data = current.read_bytes() if current.exists() else b'{"version":1,"storage":{}}'
            return self.send(200, data)
        if path.startswith('/remote/save.api.4399.com/') and parse_qs(url.query).get('ac') == ['get_time']:
            return self.send_json({'time': datetime.now().strftime('%Y-%m-%d %H:%M:%S')})
        if path.startswith('/remote/tjapi.rzxt.4399doc.com/zmweb_zmxy3_'):
            return self.send(204)  # Discard original client's statistics locally.
        if path.startswith('/remote/'):
            return self.send_json({'error': 'Online service unavailable in offline mode'}, 503)
        root, relative = (GAME, path[6:]) if path.startswith('/game/') else (WEB, path.lstrip('/') or 'offline.html')
        target = (root / relative).resolve()
        if not target.is_relative_to(root.resolve()) or not target.is_file():
            return self.send_json({'error': 'Missing local asset', 'path': path}, 404)
        mime = mimetypes.guess_type(target.name)[0] or 'application/octet-stream'
        if target.suffix == '.wasm': mime = 'application/wasm'
        if target.suffix == '.html': mime = 'text/html; charset=utf-8'
        return self.send(200, target.read_bytes(), mime)

    do_HEAD = do_GET

    def do_POST(self):
        if urlsplit(self.path).path == '/remote/huodong2.4399.com/2025/zmwsldgq/api/ajax_api.php':
            return self.send(204)  # Original level report; no online event is implemented.
        if self.path not in ('/api/storage', '/api/restore'):
            return self.send_json({'error': 'Unknown endpoint'}, 404)
        origin = self.headers.get('Origin')
        if origin and origin != 'http://' + self.headers.get('Host', ''):
            return self.send_json({'error': 'Origin rejected'}, 403)
        try:
            length = int(self.headers.get('Content-Length', 0))
            if not 0 < length <= 16 * 1024 * 1024:
                raise ValueError('Invalid save size')
            data = json.loads(self.rfile.read(length))
            if data.get('version') != 1 or not isinstance(data.get('storage'), dict):
                raise ValueError('Invalid save format')
            if not all(isinstance(k, str) and isinstance(v, str) for k, v in data['storage'].items()):
                raise ValueError('Invalid storage values')
            if self.path == '/api/restore':
                validate_backup(data)
            encoded = json.dumps(data, ensure_ascii=False, indent=2).encode()
        except (ValueError, TypeError, AttributeError) as error:
            return self.send_json({'error': str(error)}, 400)
        try:
            with LOCK:
                folder = self.server.saves
                folder.mkdir(parents=True, exist_ok=True)
                current = folder / 'current.json'
                if current.exists():
                    # Keep each previous successful snapshot; do not overwrite user history.
                    (folder / ('backup-' + datetime.now().strftime('%Y%m%d-%H%M%S-%f') + '.json')).write_bytes(current.read_bytes())
                temporary = folder / 'current.json.tmp'
                with temporary.open('wb') as f:
                    f.write(encoded); f.flush(); os.fsync(f.fileno())
                os.replace(temporary, current)
            self.send_json({'ok': True})
        except OSError as error:
            self.send_json({'error': str(error)}, 500)


def make_server(port=8783, saves=None):
    server = ThreadingHTTPServer(('127.0.0.1', port), Handler)
    server.saves = Path(saves) if saves else HERE / 'local-saves'
    return server


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('--port', type=int, default=8783)
    parser.add_argument('--saves', type=Path)
    args = parser.parse_args()
    server = make_server(args.port, args.saves)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()
