exec(open(os.path.join(HERE, "auto.py")).read(), globals())
import re, json, time
def log(*a):
    with open(os.path.join(os.environ.get("E2E_OUT", os.path.join(HERE, "out")), "session.log"), "a", encoding="utf-8") as f: f.write(" ".join(str(x) for x in a) + "\n")
def wait_console(c, text, timeout=60):
    """Waits until the game has logged a line that contains text; returns the seconds waited, or None."""
    t0 = time.time()
    while time.time() - t0 < timeout:
        if any(text in l for l in c.console()): return round(time.time() - t0, 1)
        c.page.wait_for_timeout(500)
    return None
def open_lobby(c, nick):
    c.open(); c.page.wait_for_function("window.__unityInstance != null", timeout=90000); c.page.wait_for_timeout(5000)
    c.js(f"__unityInstance.SendMessage('NameField','set_text','{nick}')"); c.page.wait_for_timeout(1000)
def press_start(c): c.click(690, 334)      # lobby: the only entry button
def press_cancel(c): c.click(480, 363)     # waiting card: the only button while searching
def press_again(c): c.click(590, 363)      # after a time limit: search again (right), exit (left)
def press_exit(c): c.click(370, 363)
def join_match(cs, nicks):
    """Both players press the entry button; the game pairs them by itself. Returns True when both started the match."""
    for c, n in zip(cs, nicks): open_lobby(c, n)
    for c in cs: press_start(c)
    waits = [wait_console(c, "MATCH: Starting") for c in cs]
    log("match started after", waits)
    for c in cs: c.page.wait_for_timeout(3500)
    return all(w is not None for w in waits)
def practice(cs):
    for c in cs: c.click(774, 385)
    for c in cs: c.page.wait_for_timeout(1000); c.click(785, 397)
    for c, ln in zip(cs, (LINES[0][0], LINES[0][1])): c.page.wait_for_timeout(1000); c.drag(*ln)
    for c in cs: c.click(553, 428); c.page.wait_for_timeout(2500)
    for c in cs: c.click(763, 412); c.page.wait_for_timeout(1200)
    # practice choice loop (PC takes the other regions)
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
    return len(done) == 2
def wait_state(c, key, timeout=120):
    t0 = time.time()
    while time.time() - t0 < timeout:
        if state(c)[key]: return True
        c.page.wait_for_timeout(1500)
    return False
def real_rounds(cs, label, rounds=range(6)):
    for r in rounds:
        for c in cs: wait_state(c, "submit", 90)
        for c, ln in zip(cs, LINES[r]): cut(c, ln if r % 2 == 0 else ln)
        ok = True; done = set(); t0 = time.time()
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
        for i, c in enumerate(cs): c.shot(f"{label}_r{r+1}_result")
        log(label, "round", r + 1, "complete" if len(done) == 2 else "INCOMPLETE")
        if len(done) < 2: return False
        if r < 5:
            for c in (cs if r % 2 == 0 else cs[::-1]): c.click(786, 139)
    return True
def finish(cs, order, label, save_y=475):
    # save_y: the Save button, and later the return button in the same place; 411 when the reward amount is hidden (the default)
    # Next on round 6 then EndGameFlow, Finish in the given order
    for c in (cs if True else cs): c.click(786, 139)
    for c in cs: c.page.wait_for_timeout(12000)
    for c in cs: c.shot(f"{label}_end0")
    out = {}
    for i in order:
        c = cs[i]
        c.click(480, save_y); c.page.wait_for_timeout(16000)
        c.shot(f"{label}_end_saved")
        out[i] = [l[:300] for l in c.console() if "completion gate" in l or "survey redirect" in l or "Survey redirect not sent" in l][-3:]
        log(label, "client", i, out[i])
    return out
def readback(c, runid, name):
    buf = []; h = lambda m: buf.append(m.text); c.page.on("console", h)
    c.js(f"__unityInstance.SendMessage('DatabaseManager','TestReadBackRecords','{runid}')"); c.page.wait_for_timeout(15000)
    c.page.remove_listener("console", h); parts = {}
    for l in buf:
        m = re.search(r"READBACK-PART (\w+) (\d+)/(\d+) (.*)", l, re.S)
        if m: parts.setdefault(m.group(1), {})[int(m.group(2))] = (int(m.group(3)), m.group(4).replace("\n", ""))
    for pid, d in parts.items():
        n = list(d.values())[0][0]
        if len(d) == n:
            doc = "".join(d[i][1] for i in range(1, n + 1))
            open(os.path.join(os.environ.get("E2E_OUT", os.path.join(HERE, "out")), f"readback_{name}.json"), "w", encoding="utf-8").write(doc)
            return True
    return False


def ident(c, n=40):
    """The game's value-free IDENTITY diagnostic lines (checkpoint, source, outcome) seen by this client."""
    return [l[11:23] + l[l.find("IDENTITY"):][:230] for l in c.console() if "IDENTITY:" in l][-n:]


def set_ids(c, query):
    """Test-only: change the query of the document the game reads (its own page URL: the top-level page, or the game iframe),
    e.g. set_ids(c, "?surveyID=S&userID=U") or set_ids(c, "") - simulates a page whose IDs appear or vanish after startup."""
    f = c.frame()
    f.evaluate("q => history.replaceState(null, '', location.pathname + q)", query)
