#!/usr/bin/env python3
"""Runs N real game clients (see LoadTestAutopilot.cs) and checks what they really stored in Cloud Save.

  python run_game_clients.py <FairDivisionLoadClient.exe> <output folder> <N> [--spread S] [--pace S] [--limit S]
                             [--quit INDEX:SCENE] [--no-check]

Every client plays the complete game (matchmaking, practice, six rounds, end screen, saving) and then reads its own
records back from the UGS "development" environment. The checks use only those stored records, never the clients' own claims.
The client must be a Development build in a folder "uxtest_..."; at most 60 clients; the output folder must be outside
the repository (it contains test player IDs).
"""
import argparse
import collections
import importlib.util
import json
import pathlib
import re
import subprocess
import sys
import time

REPOSITORY = pathlib.Path(__file__).resolve().parents[3]
ROUND = re.compile(r"^CutAChoose_(\d)_([A-Za-z]+)_([A-Za-z0-9-]+)_P([12])$")
FINAL = re.compile(r"^PlayerData_([A-Za-z0-9-]+)_P([12])$")


def spread(values):
    values = sorted(values)
    if not values:
        return "none"
    at = lambda q: values[min(len(values) - 1, int(q * len(values)))]
    return "min %.1f / median %.1f / p95 %.1f / max %.1f" % (values[0], at(0.5), at(0.95), values[-1])


def verify_test_mode(exe):
    """The compiled game code must contain every test-mode literal and no release-only literal (the same lists as for WebGL)."""
    spec = importlib.util.spec_from_file_location("serve_test_build", REPOSITORY / "tools" / "webgl_test" / "serve_test_build.py")
    rules = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(rules)
    code = (exe.parent / (exe.stem + "_Data") / "Managed" / "Assembly-CSharp.dll").read_bytes()
    # A string literal in a .NET assembly: UTF-16 text followed by one flag byte; the length byte(s) come before it.
    def has(text):
        raw = text.encode("utf-16-le")
        size = len(raw) + 1
        return (bytes([size]) if size < 128 else bytes([0x80 | size >> 8, size & 255])) + raw in code
    bad = ["missing: " + t for t in rules.REQUIRED_LITERALS if not has(t)] + ["release code: " + t for t in rules.FORBIDDEN_LITERALS if has(t)]
    if bad:
        sys.exit("refused: not a test-mode build: %s" % bad)
    print("test-mode build verified (%d required, %d forbidden literals)" % (len(rules.REQUIRED_LITERALS), len(rules.FORBIDDEN_LITERALS)))


def play(options, out):
    tag = time.strftime("%H%M%S")
    quits = dict(q.split(":") for q in options.quit)
    clients = []
    for i in range(options.clients):
        command = [str(options.exe), "-batchmode", "-nographics", "-autopilot", str(i), "-out", str(out), "-tag", tag,
                   "-delay", "%.2f" % (options.spread * i / options.clients), "-pace", str(options.pace),
                   "-limit", str(options.limit), "-logFile", str(out / ("player_%d.log" % i))]
        if str(i) in quits:
            command += ["-quitIn", quits[str(i)]]
        clients.append(subprocess.Popen(command))
        time.sleep(0.15)
    started = time.time()
    while any(c.poll() is None for c in clients) and time.time() - started < options.limit + options.spread + 60:
        time.sleep(1)
    stuck = [i for i, c in enumerate(clients) if c.poll() is None]
    for i in stuck:
        clients[i].kill()  # only processes started above
    print("clients ended after %.0f s; stopped by the runner: %s" % (time.time() - started, stuck or "none"))


def check(out, expected_quits):
    reports = {int(p.stem.split("_")[1]): json.loads(p.read_text(encoding="utf-8")) for p in out.glob("client_*.json")}
    stored = {int(p.stem.split("_")[1]): json.loads(p.read_text(encoding="utf-8")) for p in out.glob("records_*.json")}
    wrong, runs = [], collections.defaultdict(dict)
    rounds = finals = 0
    chat_rounds, conditions = collections.Counter(), collections.Counter()
    for i, document in stored.items():
        mine = reports[i]
        seen = {}
        final = None
        for key, value in document["items"].items():
            r, f = ROUND.match(key), FINAL.match(key)
            if r:
                rounds += 1
                seen[int(r.group(1))] = value
                if value.get("RunId") != mine["runId"] or r.group(3) != mine["runId"] or value.get("userID") != mine["userID"]:
                    wrong.append("client %d: %s belongs to another run or participant" % (i, key))
            elif f:
                finals += 1
                final = value
        if sorted(seen) != [0, 1, 2, 3, 4, 5]:
            wrong.append("client %d: stored rounds %s" % (i, sorted(seen)))
        if not final or not final.get("Completed") or final.get("UserID") != mine["userID"]:
            wrong.append("client %d: final record missing, not completed, or of another participant" % i)
        elif abs(final["PaymentRoundResult"] - seen[final["WinRandIndex"]]["SumOfMyPart"]) > 0.001:
            wrong.append("client %d: payment result differs from the round record" % i)
        if mine["role"] in runs[mine["runId"]]:
            wrong.append("run %s: two clients with role %s" % (mine["runId"], mine["role"]))
        runs[mine["runId"]][mine["role"]] = (seen, final)
    for run, players in runs.items():
        if sorted(players) != [1, 2]:
            wrong.append("run %s: roles %s" % (run, sorted(players)))
            continue
        (a, final_a), (b, final_b) = players[1], players[2]
        for n in set(a) & set(b):
            conditions[(n + 1, a[n]["ScenarioType"])] += 1
            taken = sorted(a[n]["PlayerChoosenColors"] + b[n]["PlayerChoosenColors"])
            lines = [len(x[n]["ChatHistory"]) for x in (a, b)]
            if max(lines) > 0:
                chat_rounds[a[n]["ScenarioType"]] += 1
                if "Chat" not in a[n]["ScenarioType"] or lines[0] != lines[1]:
                    wrong.append("run %s round %d (%s): chat lines %s" % (run, n, a[n]["ScenarioType"], lines))
            if taken != [0, 1, 2, 3] or a[n]["ScenarioType"] != b[n]["ScenarioType"] or a[n]["RoomName"] != b[n]["RoomName"]:
                wrong.append("run %s round %d: the two players' records do not fit together (%s)" % (run, n, taken))
        if final_a and final_b and final_a["WinRandIndex"] != final_b["WinRandIndex"]:
            wrong.append("run %s: different payment rounds" % run)
    players = [p["playerId"] for p in stored.values()]
    if len(set(players)) != len(players):
        wrong.append("two clients shared one Cloud Save player")

    def event(r, name):
        return next((e["t"] for e in r["events"] if e["event"] == name), None)

    def event_utc(r, name):
        return next((e["utc"] for e in r["events"] if e["event"] == name), None)

    complete = [r for r in reports.values() if r["outcome"] == "completed"]
    print("outcomes:", dict(collections.Counter(r["outcome"] for r in reports.values())))
    print("matches with both players' stored records: %d" % sum(1 for p in runs.values() if sorted(p) == [1, 2]))
    print("stored round records %d (expected %d), final records %d (expected %d)" % (rounds, 6 * len(complete), finals, len(complete)))
    print("conditions (round, type):", ", ".join("%d %s x%d" % (k[0], k[1], c) for k, c in sorted(conditions.items())))
    print("rounds with stored chat, by condition:", dict(chat_rounds))
    matched = [next(e["t"] for e in r["events"] if e["event"] == "scene" and e["detail"] == "CutSceneAITutorial") - event(r, "enter")
               for r in reports.values() if any(e["event"] == "scene" and e.get("detail") == "CutSceneAITutorial" for e in r["events"])]
    print("entry to match s:", spread(matched))
    print("whole game s:", spread([event(r, "saved") - event(r, "enter") for r in complete if event(r, "saved")]))
    print("final save s:", spread([event(r, "saved") - event(r, "final save pressed") for r in complete if event(r, "saved")]))
    errors = collections.Counter(re.sub(r"@[\d.]+", "@", p)[:200] for r in reports.values() for p in r["problems"])
    for text, count in errors.most_common(12):
        print("  %dx %s" % (count, text))
    # A player who leaves ends the match for the partner too: that partner must not have completed the game.
    left = {reports[i]["runId"] for i in expected_quits if i in reports}
    wrong += ["client %d completed although the other player left" % i for i, r in reports.items() if r["runId"] in left and r["outcome"] == "completed"]
    unfinished = [i for i, r in reports.items() if r["outcome"] != "completed" and r["runId"] not in left]
    connected = [(event_utc(r, "enter"), event_utc(r, "end screen")) for r in reports.values()]
    if connected and all(a and b for a, b in connected):
        print("all clients connected at the same time from %s to %s UTC" % (max(a for a, _ in connected)[11:19], min(b for _, b in connected)[11:19]))
    for text in wrong:
        print("  WRONG:", text)
    ok = not wrong and not unfinished and rounds == 6 * len(complete) and finals == len(complete)
    print("RESULT:", "PASSED" if ok else "FAILED (unfinished clients: %s)" % unfinished)
    return ok


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("exe", type=pathlib.Path)
    p.add_argument("out", type=pathlib.Path)
    p.add_argument("clients", type=int)
    p.add_argument("--spread", type=float, default=0.0, help="seconds over which the clients enter")
    p.add_argument("--pace", type=float, default=1.0, help="average seconds between two actions of a client")
    p.add_argument("--limit", type=float, default=600.0)
    p.add_argument("--quit", action="append", default=[], help="INDEX:SCENE - that client leaves in that scene")
    p.add_argument("--no-check", action="store_true")
    options = p.parse_args()
    exe, out = options.exe.resolve(), options.out.resolve()
    if not any(part.startswith("uxtest_") for part in exe.parts) or not exe.is_file():
        sys.exit("refused: not a test build (uxtest_...)")
    if out == REPOSITORY or REPOSITORY in out.parents:
        sys.exit("refused: the output folder must be outside the repository")
    if not 1 <= options.clients <= 60:
        sys.exit("refused: 1 to 60 clients")
    verify_test_mode(exe)
    out.mkdir(parents=True)
    options.exe = exe
    play(options, out)
    return 0 if options.no_check or check(out, {int(q.split(":")[0]) for q in options.quit}) else 1


if __name__ == "__main__":
    sys.exit(main())
