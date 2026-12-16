# Local redirect probe for the Development build (test mode only): records the requests that the end screen's return
# button makes through Application.OpenURL when the test page sets window.__fdRedirectProbe (see Config.RedirectProbeActive).
# Never the survey panel: the probe only listens on 127.0.0.1. Usage: python probe_server.py 8768 probe.log
import http.server, socketserver, sys, time
PORT = int(sys.argv[1]); LOG = sys.argv[2]
class H(http.server.BaseHTTPRequestHandler):
    def log_message(self, *a): pass
    def do_GET(self):
        with open(LOG, "a", encoding="utf-8") as f:
            f.write("%s GET %s | referer=%s | sec-fetch-site=%s | sec-fetch-dest=%s\n" % (time.strftime("%H:%M:%S"), self.path, self.headers.get("Referer"), self.headers.get("Sec-Fetch-Site"), self.headers.get("Sec-Fetch-Dest")))
        self.send_response(200); self.send_header("Content-Type", "text/html"); self.end_headers(); self.wfile.write(b"<html><body>redirect probe received</body></html>")
socketserver.TCPServer.allow_reuse_address = True
socketserver.TCPServer(("127.0.0.1", PORT), H).serve_forever()
