import os, json, time
from playwright.sync_api import sync_playwright
HERE = os.path.dirname(os.path.abspath(__file__))
CHROME = os.environ.get("CHROME") or None  # path of a Chromium; default: Playwright's own
SHOTS = os.path.join(os.environ.get("E2E_OUT", os.path.join(HERE, "out")), "shots"); os.makedirs(SHOTS, exist_ok=True)
ARGS = ["--use-angle=swiftshader", "--enable-unsafe-swiftshader", "--ignore-gpu-blocklist", "--disable-background-timer-throttling",
        "--disable-renderer-backgrounding", "--disable-backgrounding-occluded-windows", "--autoplay-policy=no-user-gesture-required"]

CANVAS_TOP = -21

class Client:
    """One independent browser (own process, own profile/context = own storage = own Unity anonymous identity)."""
    def __init__(self, pw, name, url, w=960, h=600, probe=None, block_popups=False, same_browser_as=None):
        self.name, self.url, self.w, self.h = name, url, w, h
        # Playwright disables Chromium's pop-up blocker by default; block_popups=True keeps it ON (as in a participant's browser)
        if same_browser_as:  # a second window of the same browser profile: shared storage = the same Unity anonymous identity
            self.browser, self.ctx = same_browser_as.browser, same_browser_as.ctx
        else:
            self.browser = pw.chromium.launch(executable_path=CHROME, args=ARGS, ignore_default_args=(['--disable-popup-blocking'] if block_popups else None))
            self.ctx = self.browser.new_context(viewport={"width": w, "height": h})
        if probe and not same_browser_as:  # test-only: makes the Development build call Application.OpenURL towards this local probe (never the survey panel)
            self.ctx.add_init_script("window.__fdRedirectProbe=" + repr(probe) + ";")
            # logs the user-activation state at the moment the game calls window.open, and whether the browser returned a window
            self.ctx.add_init_script("(function(){var o=window.open;window.open=function(){var a=navigator.userActivation;try{console.log('FDTEST window.open active='+(a&&a.isActive)+' hasBeenActive='+(a&&a.hasBeenActive));}catch(e){}var w=o.apply(this,arguments);try{console.log('FDTEST window.open result='+(w?'window':'null (blocked)'));}catch(e){}return w;};})();")
        self.popups = []; self.page = None
        self.ctx.on("page", lambda pg: self.popups.append(pg) if pg != self.page else None)
        self.page = self.ctx.new_page()
        self.page.on("pageerror", lambda e: print(f"[{name}] PAGEERROR {str(e)[:200]}"))
    def open(self): self.page.goto(self.url)
    def frame(self):
        # the game lives in the page itself or, when embedded, in the child frame that has the canvas
        for f in self.page.frames:
            try:
                if f.evaluate("!!document.querySelector('canvas')"): return f
            except Exception: pass
        return self.page.main_frame
    def js(self, code):
        return self.frame().evaluate(code)
    def canvas_box(self):
        return self.page.evaluate("(()=>{const f=[...document.querySelectorAll('iframe')][0]; return f? (r=f.getBoundingClientRect(),{x:r.x,y:r.y}) : {x:0,y:0}})()")
    def console(self):
        return self.js("(window.__uxtest&&window.__uxtest.console)||[]")
    def shot(self, label):
        p = os.path.join(SHOTS, f"{self.name}_{label}.png"); self.page.screenshot(path=p); return p
    def canvas_rect(self):
        return self.js("(()=>{const c=document.querySelector('canvas');const r=c.getBoundingClientRect();return {x:r.x,y:r.y,w:r.width,h:r.height}})()")
    def _abs(self, x, y):
        # All coordinates in these scripts are pixels of the 960x600 page as seen in the screenshots. On that page the
        # canvas (600) and the template's footer are centred together, so the canvas starts CANVAS_TOP above the window.
        r = self.canvas_rect(); o = self.canvas_box()
        return o["x"] + r["x"] + x * r["w"] / 960.0, o["y"] + r["y"] + (y - CANVAS_TOP) * r["h"] / 600.0
    def click(self, x, y, hold=0.5):
        ax, ay = self._abs(x, y)
        m = self.page.mouse
        m.move(ax - 3, ay - 3); self.page.wait_for_timeout(300); m.move(ax, ay); self.page.wait_for_timeout(400)
        m.down(); self.page.wait_for_timeout(int(hold * 1000)); m.up(); self.page.wait_for_timeout(600)
    def drag(self, x1, y1, x2, y2, steps=8):
        a1 = self._abs(x1, y1); a2 = self._abs(x2, y2); m = self.page.mouse
        m.move(a1[0] - 2, a1[1] - 2); self.page.wait_for_timeout(300); m.move(*a1); self.page.wait_for_timeout(400)
        m.down(); self.page.wait_for_timeout(500)
        for i in range(1, steps + 1):
            m.move(a1[0] + (a2[0] - a1[0]) * i / steps, a1[1] + (a2[1] - a1[1]) * i / steps); self.page.wait_for_timeout(250)
        m.up(); self.page.wait_for_timeout(600)
    def close(self):
        try: self.browser.close()
        except Exception: pass
