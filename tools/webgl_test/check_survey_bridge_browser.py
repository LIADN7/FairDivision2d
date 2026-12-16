"""Real-browser check of the survey-identifier bridge (Assets/Plugins/MasterURL.jslib GetCurrentUrl).

Runs the library function unchanged in Chromium in four embedding situations that matter for an itch.io style host
(game in a cross-origin iframe): top-level URL, embed whose page sends the referrer in full (itch.io's
"no-referrer-when-downgrade"), the browser default that trims a cross-site referrer to its origin, and no referrer.
Needs: pip install playwright, and a Chromium (CHROME env var = executable path; default: Playwright's own).
  python tools/webgl_test/check_survey_bridge_browser.py Assets/Plugins/MasterURL.jslib "surveyID=S_A&userID=U_A"
Also: the game opened as a top-level pop-out / new tab from the host page (document.referrer carries the host URL), and a
game URL that only later carries the IDs (history.replaceState, then a second read: what the game's later checkpoints see).
Expected: the "full referrer" situations and the direct query return both identifiers (fdSource tells where from), the
trimmed / suppressed ones return no identifiers (the game then keeps placeholders and shows the missing-identifiers end
screen: hosting must deliver the IDs, see PROJECT_CONTEXT section 17).
Local 127.0.0.1 servers only; nothing leaves the machine.
"""
import os
import sys, json, threading, http.server, socketserver, re
from playwright.sync_api import sync_playwright

JSLIB = open(sys.argv[1], encoding="utf-8").read()
# Run the library function exactly as shipped, with Emscripten stubs.
SHIM = ("var LibraryManager={library:null};function mergeInto(a,b){LibraryManager.library=b;}"
        "var _heap={};function lengthBytesUTF8(s){return s.length}function _malloc(n){return 0}"
        "function stringToUTF8(s,b,l){window.__result=s}\n" + JSLIB +
        "\nwindow.__fn=function(){LibraryManager.library.GetCurrentUrl();return window.__result};window.__fn();")

class H(http.server.BaseHTTPRequestHandler):
    policy = None
    def log_message(self,*a): pass
    def do_GET(self):
        path = self.path.split("?")[0]
        if path == "/game.js":
            self.send_response(200); self.send_header("Content-Type","text/javascript"); self.end_headers(); self.wfile.write(SHIM.encode()); return
        self.send_response(200); self.send_header("Content-Type","text/html")
        if path == "/popout":
            if self.server.policy: self.send_header("Referrer-Policy", self.server.policy)
            self.end_headers()
            self.wfile.write(b"<a id=l target=_blank href='http://127.0.0.1:%d/game'>open</a>" % self.server.game_port)
        elif path == "/page":
            if self.server.policy: self.send_header("Referrer-Policy", self.server.policy)
            self.end_headers()
            self.wfile.write(b"<iframe id=f src='http://127.0.0.1:%d/game'></iframe>" % self.server.game_port)
        else:
            self.end_headers(); self.wfile.write(b"<script src='/game.js'></script>")

def serve(port, policy=None, game_port=0):
    s = socketserver.TCPServer(("127.0.0.1", port), H); s.policy = policy; s.game_port = game_port
    threading.Thread(target=s.serve_forever, daemon=True).start(); return s

serve(9101)                                        # game origin (like html-classic.itch.zone)
serve(9102, "no-referrer-when-downgrade", 9101)    # embedding page, itch policy
serve(9103, None, 9101)                            # embedding page, browser default policy
serve(9104, "no-referrer", 9101)                   # embedding page, referrer suppressed
QS = sys.argv[2] if len(sys.argv) > 2 else "surveyID=S_A&userID=U_A"
cases = [
  ("top-level game URL with query", "http://127.0.0.1:9101/game?"+QS),
  ("iframe, itch policy no-referrer-when-downgrade", "http://127.0.0.1:9102/page?"+QS),
  ("iframe, browser default (strict-origin-when-cross-origin)", "http://127.0.0.1:9103/page?"+QS),
  ("iframe, no-referrer", "http://127.0.0.1:9104/page?"+QS),
]
popouts = [
  ("pop-out from page, itch policy", "http://127.0.0.1:9102/popout?"+QS),
  ("pop-out from page, browser default", "http://127.0.0.1:9103/popout?"+QS),
]
with sync_playwright() as p:
    b = p.chromium.launch(executable_path=os.environ.get('CHROME') or None)
    for name, url in popouts:
        ctx = b.new_context(); pg = ctx.new_page(); pg.goto(url)
        with ctx.expect_page() as info:
            pg.click("#l")
        np_ = info.value; np_.wait_for_load_state(); np_.wait_for_timeout(400)
        print(f"{name:60s} -> {np_.evaluate('window.__result')}")
    # a game URL that only later carries the IDs: first read (startup) and second read (a later checkpoint)
    pg = b.new_context().new_page(); pg.goto("http://127.0.0.1:9101/game"); pg.wait_for_timeout(300)
    first = pg.evaluate("window.__fn()")
    pg.evaluate("history.replaceState(null,'','/game?"+QS+"')")
    print(f"{'later availability: first read / second read':60s} -> {first} / {pg.evaluate('window.__fn()')}")
    for name, url in cases:
        pg = b.new_context().new_page()
        pg.goto(url); pg.wait_for_timeout(600)
        res = None
        for f in pg.frames:
            try:
                r = f.evaluate("window.__result")
                if r is not None: res = r
            except Exception: pass
        print(f"{name:60s} -> {res}")
    b.close()
