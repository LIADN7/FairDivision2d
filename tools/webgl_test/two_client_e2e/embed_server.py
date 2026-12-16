# Local stand-in for an itch.io style host: embeds the game in a cross-origin iframe WITHOUT forwarding the query.
import http.server, socketserver, sys
POLICY = sys.argv[2] if len(sys.argv) > 2 else "no-referrer-when-downgrade"
class H(http.server.BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def do_GET(self):
        self.send_response(200); self.send_header("Content-Type", "text/html"); self.send_header("Referrer-Policy", POLICY); self.end_headers()
        self.wfile.write(b"<html><body style='margin:0;background:#222'><iframe id=g src='http://127.0.0.1:8765/' style='border:0;width:960px;height:600px'></iframe></body></html>")
socketserver.TCPServer.allow_reuse_address = True
socketserver.TCPServer(("127.0.0.1", int(sys.argv[1])), H).serve_forever()
