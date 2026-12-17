# Scenario A: dialog behaviour without joining a room (three single-client checks)
import os, sys, json
os.environ["E2E_OUT"] = r"C:\Users\liadn\OneDrive\StudyProjects\UnityProjects\FairDivision2d\Temp\gate\out"
os.environ["CHROME"] = r"C:\Program Files\Google\Chrome\Application\chrome.exe"
sys.path.insert(0, r"C:\Users\liadn\OneDrive\StudyProjects\UnityProjects\FairDivision2d\tools\webgl_test\two_client_e2e")
from lib import *
exec(open(os.path.join(HERE, "session.py")).read(), globals())
BASE = "http://127.0.0.1:8765/"
def gate_lines(c): return [l[l.find("IDENTITY"):][:170] for l in c.console() if "IDENTITY" in l]
res = {}
pw = sync_playwright().start()
# 1. both IDs present -> no dialog
c1 = Client(pw, "A1_both", BASE + "?surveyID=GATE_s1&userID=GATE_u1")
c1.open(); c1.page.wait_for_timeout(35000); c1.shot("lobby")
res["A1_both"] = gate_lines(c1); c1.close()
# 2. neither -> dialog; retry fails; then IDs appear -> retry recovers
c2 = Client(pw, "A2_neither", BASE)
c2.open(); c2.page.wait_for_timeout(35000); c2.shot("dialog")
c2.click(480, 434)  # retry
c2.page.wait_for_timeout(1500); c2.shot("retry_failed")
set_ids(c2, "?surveyID=GATE_s2&userID=GATE_u2")
c2.click(480, 434); c2.page.wait_for_timeout(1500); c2.shot("after_retry_recovered")
res["A2_neither"] = gate_lines(c2); c2.close()
# 3. only one ID -> dialog; continue regular; later full IDs ignored
c3 = Client(pw, "A3_one", BASE + "?userID=GATE_only_user")
c3.open(); c3.page.wait_for_timeout(35000); c3.shot("dialog")
c3.click(480, 376)  # continue regular
c3.page.wait_for_timeout(1500); c3.shot("after_continue")
res["A3_one"] = gate_lines(c3); c3.close()
json.dump(res, open(os.path.join(os.environ["E2E_OUT"], "gate_a.json"), "w"), indent=1)
print(json.dumps(res, indent=1))
