import io
from PIL import Image
def px(c, x, y, img=None):
    im = img or Image.open(io.BytesIO(c.page.screenshot())).convert("RGB")
    return im.getpixel((x, y))
def near(p, q, t=40): return all(abs(a - b) <= t for a, b in zip(p, q))
def state(c):
    im = Image.open(io.BytesIO(c.page.screenshot())).convert("RGB")
    nxt = near(px(c, 0, 0, im) if False else im.getpixel((730, 139)), (60, 215, 200), 45)      # teal Next button
    prompt = near(im.getpixel((497, 415)), (255, 200, 90), 45)                                   # yellow instruction chip
    wait = near(im.getpixel((75, 200)), (20, 40, 60), 25) or near(im.getpixel((110, 190)), (20, 40, 60), 25)  # waiting overlay plate
    submit = near(im.getpixel((500, 428)), (60, 215, 200), 45)                                   # teal submit button
    return {"next": nxt, "prompt": prompt, "wait": wait, "submit": submit}
LINES = [((150, 40, 300, 360), (300, 40, 130, 360)), ((60, 120, 380, 250), (200, 20, 230, 370)), ((250, 30, 120, 330), (30, 200, 400, 150)),
         ((100, 20, 350, 360), (330, 30, 90, 340)), ((20, 90, 400, 300), (210, 20, 200, 370)), ((80, 40, 320, 350), (160, 30, 380, 340))]
def cut(c, line):
    c.drag(*line); c.click(553, 428); c.page.wait_for_timeout(1500)
def choose_loop(names, maxit=40):
    done = set()
    for it in range(maxit):
        for k in names:
            if k in done: continue
            s = state(clients[k])
            if s["next"]: done.add(k); continue
            if s["prompt"]:
                for y in (338, 380, 297, 257):
                    clients[k].click(550, y)
                    if state(clients[k])["next"] or not state(clients[k])["prompt"]: break
        if len(done) == len(names): return True
        clients["A"].page.wait_for_timeout(800)
    return False
def play_round(r, order=("A", "B")):
    a, b = LINES[r]
    cut(clients["A"], a); cut(clients["B"], b)
    ok = choose_loop("AB")
    for k in "AB": clients[k].shot(f"r{r+1}_result")
    return ok
def press_next(order=("A", "B")):
    for k in order: clients[k].click(786, 139)
def idstate():
    for k in "AB":
        print(k, [l[:110] for l in clients[k].console() if "surveyID=" in l][-1:])
