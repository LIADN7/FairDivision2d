st = json.load(open(os.path.join(OUT, "gate_b.json")))
runid = st["runid"]
p1.shot("before_return_click"); p2.shot("visitor_end_before_click")
from PIL import Image
import io
def find_teal_button(c):
    im = Image.open(io.BytesIO(c.page.screenshot())).convert("RGB")
    pts = [(x, y) for y in range(380, 560, 2) for x in range(300, 700, 2) if near(im.getpixel((x, y)), (60, 215, 200), 30)]
    return (sum(p[0] for p in pts)//len(pts), sum(p[1] for p in pts)//len(pts), len(pts)) if pts else None
b1 = find_teal_button(p1); b2 = find_teal_button(p2); log("B", "teal button P1/P2", b1, b2)
if b1: p1.click(b1[0], b1[1]); p1.page.wait_for_timeout(5000)
p2.shot("visitor_end_final")
if b2 and b2[2] > 200: log("B", "WARNING: visitor has a teal button; not clicked")
p1.shot("after_return_click"); p2.shot("visitor_after_click")
log("B", "probe log", open(os.path.join(OUT, "probe.log")).read() if os.path.exists(os.path.join(OUT, "probe.log")) else "no probe hits")
log("B", "P1 end lines", [l[:220] for l in p1.console() if "edirect" in l or "TEST MODE: opening" in l][-5:])
log("B", "P2 end lines", [l[:220] for l in p2.console() if "edirect" in l or "TEST MODE: opening" in l or "regular" in l][-5:])
log("B", "readback P1", readback(p1, runid, "P1")); log("B", "readback P2", readback(p2, runid, "P2"))
log("B", "DONE")
