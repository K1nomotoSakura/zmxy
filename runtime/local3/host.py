"""Run with python -I -B host.py. The launcher's stdin pipe owns the server lifetime."""
from pathlib import Path
import sys
import threading

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import offline_server as upstream
import outfit
import boss_drop

PORT = 8783
HOST = f"127.0.0.1:{PORT}"


class LocalHandler(upstream.Handler):
    def parse_request(self):
        if not super().parse_request():
            return False
        origin = self.headers.get("Origin")
        if (self.headers.get("Host") != HOST or
                (origin is not None and origin != "http://" + HOST) or
                (self.command == "POST" and not origin)):
            self.send_error(403)
            return False
        return True

    def log_message(self, *args):
        pass


def serve():
    root = HERE.parent.parent
    deploy = root / "games" / "3" / "deploy"
    upstream.WEB = deploy / "www" / "www.4399.com"
    upstream.GAME = deploy / upstream.GAME.relative_to(upstream.HERE)
    if not (upstream.WEB / "offline.html").is_file():
        raise FileNotFoundError("Missing local package")
    with upstream.make_server(PORT, deploy / "local-saves") as server:
        server.RequestHandlerClass = LocalHandler
        server.daemon_threads = False
        thread = threading.Thread(target=server.serve_forever, args=(0.1,), daemon=True)
        thread.start()
        try:
            print("READY", flush=True)
            sys.stdin.readline()
        finally:
            server.shutdown()
            thread.join()


def serve_movies(folder):
    from datetime import datetime
    from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
    from urllib.parse import urlsplit, unquote
    import shutil
    import hashlib

    # Match only the supplied version. Keep the original SWF and game data unchanged.
    entry = folder / "launcher.swf"
    adapter = folder.parent / "compat" / "launcher.swf"
    use_adapter = (adapter.is_file() and entry.is_file() and
                   hashlib.sha256(entry.read_bytes()).hexdigest() ==
                   "605788430765dca72d8c825982f5a74533e77c348fd2cb15284c07521d729503")

    class MovieHandler(BaseHTTPRequestHandler):
        def do_GET(self):
            if self.headers.get("Host") != "127.0.0.1:8765":
                return self.send_error(403)
            path = unquote(urlsplit(self.path).path)
            if path in ("/time", "/diag"):
                body = datetime.now().strftime('{"time":"%Y-%m-%d %H:%M:%S"}').encode() if path == "/time" else b""
                self.send_response(200)
                self.send_header("Content-Type", "application/json")
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                if self.command == "GET":
                    self.wfile.write(body)
                return
            if not path.lower().endswith(".swf") or any(c in path[1:] for c in "/\\:\0"):
                return self.send_error(404)
            target = (folder / path[1:]).resolve()
            if target.parent != folder:
                return self.send_error(404)
            if use_adapter and not target.is_file():
                data = outfit.fallback(folder, path[1:])
                if data is not None:
                    self.send_response(200)
                    self.send_header("Content-Type", "application/x-shockwave-flash")
                    self.send_header("Content-Length", str(len(data)))
                    self.send_header("Cache-Control", "no-store")
                    self.end_headers()
                    if self.command == "GET":
                        self.wfile.write(data)
                    return
            if not target.is_file():
                return self.send_error(404)
            if use_adapter and target.name.lower() == "gamefile.swf":
                data = boss_drop.apply(target.read_bytes())
                self.send_response(200)
                self.send_header("Content-Type", "application/x-shockwave-flash")
                self.send_header("Content-Length", str(len(data)))
                self.send_header("Cache-Control", "no-store")
                self.end_headers()
                if self.command == "GET":
                    self.wfile.write(data)
                return
            if use_adapter and target == entry:
                target = adapter
            with target.open("rb") as stream:
                self.send_response(200)
                self.send_header("Content-Type", "application/x-shockwave-flash")
                self.send_header("Content-Length", str(target.stat().st_size))
                self.end_headers()
                if self.command == "GET":
                    shutil.copyfileobj(stream, self.wfile)

        do_HEAD = do_GET

        def log_message(self, *args):
            pass

    with ThreadingHTTPServer(("127.0.0.1", 8765), MovieHandler) as server:
        thread = threading.Thread(target=server.serve_forever, args=(0.1,), daemon=True)
        thread.start()
        try:
            print("READY", flush=True)
            sys.stdin.readline()
        finally:
            server.shutdown()
            thread.join()


if __name__ == "__main__":
    if len(sys.argv) == 2:
        serve_movies(Path(sys.argv[1]).resolve())
    else:
        serve()
