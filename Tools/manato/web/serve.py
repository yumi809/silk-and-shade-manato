"""Serve the local WebGL build to this computer and the home network only.

Usage: python tools/web/serve.py [port]
The build holds the HoYoverse model and the Random Play room, so requests from
public addresses are refused, and only the build folder's files are readable.
"""
import socket
import functools
import http.server
import ipaddress
import pathlib
import sys

ROOT = pathlib.Path(__file__).resolve().parents[3] / "Builds" / "webgl"
PORT = int(sys.argv[1]) if len(sys.argv) > 1 else 8080
TYPES = {".html": "text/html; charset=utf-8", ".js": "application/javascript", ".wasm": "application/wasm",
         ".data": "application/octet-stream", ".json": "application/json", ".css": "text/css", ".png": "image/png"}


class Handler(http.server.SimpleHTTPRequestHandler):
    protocol_version = "HTTP/1.1"
    server_version = "local"
    sys_version = ""

    def allowed(self):
        ip = ipaddress.ip_address(self.client_address[0])
        if ip.is_private or ip.is_loopback:
            return True
        self.send_error(403)
        return False

    def do_GET(self):
        if self.allowed():
            super().do_GET()

    def do_HEAD(self):
        if self.allowed():
            super().do_HEAD()

    # The page's own progress and error lines; printed, never stored or run.
    def do_POST(self):
        if not self.allowed():
            return
        size = int(self.headers.get("Content-Length") or 0)
        if self.path != "/report" or not 0 < size <= 4000:
            self.close_connection = True
            self.send_error(404)
            return
        line = self.rfile.read(size).decode("utf-8", "replace")
        agent = self.headers.get("User-Agent", "") if line.startswith("open") else ""
        print("REPORT", self.client_address[0], ascii(line), ascii(agent[:200]), flush=True)
        self.send_response(204)
        self.end_headers()

    def list_directory(self, path):
        self.send_error(404)

    def guess_type(self, path):
        path = str(path)
        return TYPES.get(pathlib.Path(path.removesuffix(".gz")).suffix, "application/octet-stream")

    def end_headers(self):
        path = self.path.split("?")[0]
        if path.endswith(".gz"):
            self.send_header("Content-Encoding", "gzip")
        # Build files are named by their hash (all but the loader): keep them.
        hashed = path.startswith("/Build/") and not path.endswith("loader.js")
        self.send_header("Cache-Control", "private, max-age=31536000, immutable" if hashed else "no-cache")
        self.send_header("X-Content-Type-Options", "nosniff")
        self.send_header("X-Frame-Options", "SAMEORIGIN")
        self.send_header("Referrer-Policy", "no-referrer")
        super().end_headers()


def home_address():
    # The address other devices at home see; nothing is sent.
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
        try:
            probe.connect(("192.168.0.1", 9))
            return probe.getsockname()[0]
        except OSError:
            return "localhost"


if __name__ == "__main__":
    if not (ROOT / "index.html").exists():
        sys.exit("Build the site in Unity first: Tools > Silk and Shade > Build WebGL (local only)")
    server = http.server.ThreadingHTTPServer(("0.0.0.0", PORT), functools.partial(Handler, directory=str(ROOT)))
    print(f"serving {ROOT} on port {PORT}", flush=True)
    print(f"\n  Phone (same Wi-Fi):  http://{home_address()}:{PORT}\n  This computer:       http://localhost:{PORT}\n", flush=True)
    server.serve_forever()
