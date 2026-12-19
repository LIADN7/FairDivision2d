# Scenario B: mixed identity two-player full game: P1 = identified survey participant, P2 = independent visitor (regular play)
import os, sys, json, re, time
os.environ["E2E_OUT"] = r"C:\Users\liadn\OneDrive\StudyProjects\UnityProjects\FairDivision2d\Temp\gate2\out"
os.environ["CHROME"] = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
sys.path.insert(0, r"C:\Users\liadn\OneDrive\StudyProjects\UnityProjects\FairDivision2d\tools\webgl_test\two_client_e2e")
from lib import *
exec(open(os.path.join(HERE, "session.py")).read(), globals())
OUT = os.environ["E2E_OUT"]
TS = time.strftime("%Y%m%d%H%M%S")
BASE = "http://127.0.0.1:8765/"
PROBE = "http://127.0.0.1:8768/probe"
SURVEY, USER = "GATE_S_" + TS, "GATE_U1_" + TS

def real_rounds(cs, label, rounds=range(6)):
    for r in rounds:
        for c in cs: wait_state(c, "submit", 120)
        for c, ln in zip(cs, LINES[r]): cut(c, ln)
        done = set(); t0 = time.time()
        while len(done) < 2 and time.time() - t0 < 300:
            for i, c in enumerate(cs):
                if i in done: continue
                s = state(c)
                if s["next"]: done.add(i); continue
                if s["prompt"]:
                    for y in (338, 380, 297, 257):
                        c.click(550, y)
                        st = state(c)
                        if st["next"] or not st["prompt"]: break
            cs[0].page.wait_for_timeout(700)
        for c in cs: c.shot(f"{label}_r{r+1}_result")
        log(label, "round", r + 1, "complete" if len(done) == 2 else "INCOMPLETE")
        if len(done) < 2: return False
        if r < 5:
            for c in (cs if r % 2 == 0 else cs[::-1]): c.click(786, 139)
            # wait until both clients are in the next round's cut stage (result screen gone)
            t1 = time.time()
            while time.time() - t1 < 90 and not all((not state(c)["next"]) and state(c)["submit"] for c in cs):
                cs[0].page.wait_for_timeout(1500)
            cs[0].page.wait_for_timeout(2500)
            log(label, "advanced to round", r + 2, [ (not state(c)["next"]) and state(c)["submit"] for c in cs])
    return True

def gl(c): return [l[l.find("IDENTITY"):][:200].strip() for l in c.console() if "IDENTITY" in l]
Client._abs = lambda self, x, y: (x, y)  # harness constants are viewport (screenshot) coordinates of a 960x600 viewport
pw = sync_playwright().start()
p1 = Client(pw, "P1_survey", BASE + f"?surveyID={SURVEY}&userID={USER}", h=600, probe=PROBE)
p2 = Client(pw, "P2_visitor", BASE, h=600, probe=PROBE)
for c in (p1, p2): c.open()
p1.page.wait_for_timeout(35000); p2.page.wait_for_timeout(2000)
log("B","canvas rects",p1.canvas_rect()); p1.shot("lobby_no_dialog"); p2.shot("lobby_dialog")
log("B", "P1 gate", gl(p1)); log("B", "P2 gate", gl(p2))
p2.click(344, 379); p2.page.wait_for_timeout(1500); p2.shot("retry_failed")     # retry: still nothing
p2.click(616, 379); p2.page.wait_for_timeout(1500); p2.shot("after_continue")  # continue as regular play
for c, nick in ((p1, "GATE_P1"), (p2, "GATE_P2")):
    c.js(f"__unityInstance.SendMessage('NameField','set_text','{nick}')"); c.page.wait_for_timeout(1500)
p1.click(690, 285); p1.page.wait_for_timeout(9000)
p2.click(690, 285); p2.page.wait_for_timeout(9000)
cs = [p1, p2]
def practice_dbg(cs):
    for c in cs: c.click(774, 385)
    for c in cs: c.shot("p_a")
    for c in cs: c.page.wait_for_timeout(1000); c.click(785, 397)
    for c in cs: c.shot("p_b")
    for c, ln in zip(cs, (LINES[0][0], LINES[0][1])): c.page.wait_for_timeout(1000); c.drag(*ln)
    for c in cs: c.shot("p_c")
    for c in cs: c.click(553, 428); c.page.wait_for_timeout(2500)
    for c in cs: c.shot("p_d")
    for c in cs: c.click(763, 412); c.page.wait_for_timeout(1200)
    for c in cs: c.shot("p_e")
    t0 = time.time(); done = set()
    while len(done) < 2 and time.time() - t0 < 240:
        for i, c in enumerate(cs):
            if i in done: continue
            s = state(c)
            if s["next"]: done.add(i); continue
            if s["prompt"]:
                for y in (257, 297, 338, 380):
                    c.click(550, y)
                    st = state(c)
                    if st["next"] or not st["prompt"]: break
        cs[0].page.wait_for_timeout(700)
    for c in cs: c.shot("p_f")
    return len(done) == 2
ok = practice_dbg(cs); log("B", "practice", ok)
for c in cs: c.shot("after_practice")
# the practice round's own Next (the harness's old flow counted the practice result as "round 1")
for c in cs: c.click(786, 139)
t1 = time.time()
while time.time() - t1 < 120 and not all((not state(c)["next"]) and state(c)["submit"] for c in cs):
    cs[0].page.wait_for_timeout(1500)
cs[0].page.wait_for_timeout(3000)
log("B", "real round 1 reached", [ (not state(c)["next"]) and state(c)["submit"] for c in cs])
for c in cs: c.shot("real_round1_start")
ok1 = real_rounds(cs, "B", rounds=range(0, 2)); log("B", "rounds 1-2", ok1)
# the visitor's page now (late) carries both IDs: the regular-play status must stay fixed
set_ids(p2, "?surveyID=LATE_S&userID=LATE_U")
ok2 = real_rounds(cs, "B", rounds=range(2, 6)) if ok1 else False; log("B", "rounds 3-6", ok2)
out = finish(cs, order=[0, 1], label="B")
for c in cs: c.shot("end_saved")
runid = None
for l in p1.console():
    m = re.search(r"RUN: run (\S+) \(shared", l)
    if m: runid = m.group(1)
log("B", "runid", runid)
for c in cs:
    log("B", c.name, "IDENTITY", gl(c)[-12:])
    log("B", c.name, "redirect lines", [l[:200] for l in c.console() if "edirect" in l][-4:])
json.dump({"runid": runid, "survey": SURVEY, "user": USER, "p1": gl(p1), "p2": gl(p2)}, open(os.path.join(OUT, "gate_b.json"), "w"), indent=1)
open(os.path.join(OUT, "gate_b_state.txt"), "w").write("finished; browsers kept open for return-button click and readback")
# keep browsers for the next step (return button + readback) run via follow-up script
import pickle
globals()["pw"] = pw
exec(open(os.path.join(OUT, "gate_b_next.py")).read()) if os.path.exists(os.path.join(OUT, "gate_b_next.py")) else None
