# Long-lived test driver: executes python snippets dropped into cmd_<n>.py, writes out_<n>.txt. Holds the browsers.
import os, sys, time, traceback, io, contextlib, glob
from lib import *
pw = sync_playwright().start()
G = {"pw": pw, "Client": Client, "clients": {}}
G.update({k: v for k, v in globals().items() if not k.startswith("__")})
print("driver ready", flush=True)
done = set()
while True:
    for f in sorted(glob.glob("cmd_*.py")):
        n = f[4:-3]
        if n in done: continue
        time.sleep(0.2); code = open(f, encoding="utf-8").read(); done.add(n)
        buf = io.StringIO()
        with contextlib.redirect_stdout(buf):
            try: exec(code, G)
            except SystemExit: raise
            except Exception: traceback.print_exc(file=buf)
        open(f"out_{n}.txt", "w", encoding="utf-8").write(buf.getvalue())
    time.sleep(0.3)
