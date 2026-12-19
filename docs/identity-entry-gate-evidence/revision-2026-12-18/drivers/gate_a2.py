# Scenario A (revised dialog): single-client checks + resolution matrix. Dev WebGL build, test mode, local server only.
import os, sys, json, math
OUT = r"C:\Users\liadn\OneDrive\StudyProjects\UnityProjects\FairDivision2d\Temp\gate2\out"
os.environ["E2E_OUT"] = OUT; os.makedirs(OUT, exist_ok=True)
os.environ["CHROME"] = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
sys.path.insert(0, r"C:\Users\liadn\OneDrive\StudyProjects\UnityProjects\FairDivision2d\tools\webgl_test\two_client_e2e")
from lib import *
exec(open(os.path.join(HERE, "session.py")).read(), globals())
BASE = "http://127.0.0.1:8765/"
def gate_lines(c): return [l[l.find("IDENTITY"):][:170] for l in c.console() if "IDENTITY" in l]
def rect(c): return c.js("(function(){var r=document.querySelector('canvas').getBoundingClientRect();return {x:r.x,y:r.y,w:r.width,h:r.height};})()")
def btn(c, which):
    r = rect(c); s = math.sqrt((r["w"]/1600.0)*(r["h"]/900.0))
    cx, cy = r["x"]+r["w"]/2, r["y"]+r["h"]/2
    return (cx + (215 if which == "continue" else -215)*s, cy + 158*s)
def press(c, which):
    x, y = btn(c, which); c.page.mouse.click(x, y)
res = {}
pw = sync_playwright().start()
size_arg = [int(v) for v in sys.argv[1].split("x")] if len(sys.argv) > 1 else [960, 600]
W, H = size_arg
tag = f"{W}x{H}"
if len(sys.argv) > 2 and sys.argv[2] == "matrix":
    # only dialog visuals at this size
    c = Client(pw, f"M{tag}", BASE, w=1400, h=900); c.open(); c.page.wait_for_timeout(30000)
    c.js(f"(function(){{var cv=document.querySelector('canvas');cv.style.width='{W}px';cv.style.height='{H}px';}})()")
    c.page.wait_for_timeout(5000)
    res["rect"] = rect(c); res["buffer"] = c.js("(function(){var cv=document.querySelector('canvas');return [cv.width,cv.height];})()")
    r0 = res["rect"]; clip = {"x": max(r0["x"],0), "y": max(r0["y"],0), "width": r0["w"], "height": r0["h"]}
    def shotc(name): c.page.screenshot(path=os.path.join(OUT, "shots", f"M{tag}_{name}.png"), clip=clip)
    shotc("dialog")
    press(c, "retry"); c.page.wait_for_timeout(1200); shotc("retry_failed")
    res["lines"] = gate_lines(c); c.close()
    json.dump(res, open(os.path.join(OUT, f"matrix_{tag}.json"), "w"), indent=1); print(json.dumps(res)[:600]); sys.exit(0)
c1 = Client(pw, "A1_both", BASE + "?surveyID=GATE_s1&userID=GATE_u1", w=W, h=H)
c1.open(); c1.page.wait_for_timeout(35000); c1.shot("lobby")
res["A1_both"] = gate_lines(c1); c1.close()
c2 = Client(pw, "A2_neither", BASE, w=W, h=H)
c2.open(); c2.page.wait_for_timeout(35000); c2.shot("dialog")
press(c2, "retry"); c2.page.wait_for_timeout(1500); c2.shot("retry_failed")
set_ids(c2, "?surveyID=GATE_s2&userID=GATE_u2")
press(c2, "retry"); c2.page.wait_for_timeout(1500); c2.shot("after_retry_recovered")
res["A2_neither"] = gate_lines(c2); c2.close()
c3 = Client(pw, "A3_one", BASE + "?userID=GATE_only_user", w=W, h=H)
c3.open(); c3.page.wait_for_timeout(35000); c3.shot("dialog")
press(c3, "continue"); c3.page.wait_for_timeout(1500); c3.shot("after_continue")
res["A3_one"] = gate_lines(c3); c3.close()
json.dump(res, open(os.path.join(OUT, "gate_a2.json"), "w"), indent=1)
print(json.dumps(res, indent=1))
