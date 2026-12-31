"""One complete two-player game in real browsers, from the entry button to the saved records (Development build only).

  python full_game.py <label> [--same-browser] [--wait-first] [--amount] [--url http://127.0.0.1:8765/] [--probe http://127.0.0.1:8768/probe]

The build must be served by tools/webgl_test/serve_test_build.py --mode online --allow-cloud-save. Prints one JSON result.
--same-browser: both participants use one browser profile (same Unity anonymous identity).
--wait-first:   player A first waits alone and cancels, then searches again; then player B enters.
"""
import argparse, json, os, re, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *
exec(open(os.path.join(HERE, "session.py"), encoding="utf-8").read(), globals())

ap = argparse.ArgumentParser()
ap.add_argument("label")
ap.add_argument("--same-browser", action="store_true")
ap.add_argument("--wait-first", action="store_true")
ap.add_argument("--amount", action="store_true", help="the build shows the reward amount (EndGamePlayerDataManager.showRewardAmount)")
ap.add_argument("--url", default="http://127.0.0.1:8765/")
ap.add_argument("--probe", default="http://127.0.0.1:8768/probe")
o = ap.parse_args()

def lines(c, *texts): return [l[:260] for l in c.console() if any(t in l for t in texts)]
def problems(c): return sorted({l[:220] for l in c.console() if re.search(r"exception|\berror\b|missing", l, re.I) and "IDENTITY" not in l})

save_y = 475 if o.amount else 411
result = {"label": o.label, "sameBrowser": o.same_browser}
t0 = time.time()
with sync_playwright() as pw:
    ids = lambda k: f"{o.url}?surveyID=SYN_E2E&userID=SYN_{o.label}_{k}"
    a = Client(pw, "A", ids("A"), probe=o.probe)
    b = Client(pw, "B", ids("B"), probe=o.probe, same_browser_as=a if o.same_browser else None)
    cs = [a, b]
    if o.wait_first:
        open_lobby(a, "SynA"); a.shot(o.label + "_lobby")
        press_start(a); wait_console(a, "MATCH: Waiting", 40); a.page.wait_for_timeout(1500); a.shot(o.label + "_waiting")
        press_cancel(a); a.page.wait_for_timeout(2000); a.shot(o.label + "_cancelled")
        result["cancel"] = lines(a, "MATCH:")[-2:]
        press_start(a); a.page.wait_for_timeout(1000)
        open_lobby(b, "SynB"); press_start(b)
        result["matched"] = all(wait_console(c, "MATCH: Starting", 60) is not None for c in cs)
        for c in cs: c.page.wait_for_timeout(3500)
    else:
        result["matched"] = join_match(cs, ["SynA", "SynB"])
    for c in cs: c.shot(o.label + "_practice")
    result["match lines"] = {c.name: lines(c, "MATCH:")[-5:] for c in cs}
    result["practice"] = result["matched"] and practice(cs)
    if result["practice"]:
        for c in cs: c.shot(o.label + "_practice_done"); c.click(786, 139)
        result["six rounds"] = real_rounds(cs, o.label)
        if result["six rounds"]:
            result["finish"] = finish(cs, [0, 1], o.label, save_y)
            run = next((re.search(r"\d{8}-\d{6}-[0-9a-f]{6}", l).group(0) for l in a.console() if re.search(r"\d{8}-\d{6}-[0-9a-f]{6}", l)), None)
            result["run"] = run
            result["read back"] = {c.name: readback(c, run, o.label + "_" + c.name) for c in cs}
            for c in cs: c.click(480, save_y); c.page.wait_for_timeout(4000); c.shot(o.label + "_returned")
    result["problems"] = {c.name: problems(c) for c in cs}
    result["test mode"] = {c.name: lines(c, "TEST MODE:")[:3] for c in cs}
    for c in cs: c.shot(o.label + "_last")
    a.close(); b.close()
result["seconds"] = round(time.time() - t0)
print(json.dumps(result, indent=1, ensure_ascii=False))
