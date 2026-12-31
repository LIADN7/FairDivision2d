#!/usr/bin/env python3
"""Join Fair Division 2D Cloud Save records (schema 2) into per-experiment tables.

Offline helper: it reads JSON files that were already exported from Unity Cloud Save and writes CSV files. It never
connects to Unity services and contains no credentials. Standard library only (Python 3.8+).

Accepted input files (one player per file, any mix):
  1. Test-mode read-back document written by DatabaseManager.TestReadBackAsync:
       {"playerId": "...", "allKeys": [...], "items": {"<key>": <value>, ...}}
  2. A Cloud Save REST "get items" response for one player, saved as <playerId>.json:
       {"results": [{"key": "...", "value": <value>, ...}, ...], "links": {...}}
     (Admin API, service account with cloud_save.data.read: GET https://services.api.unity.com/cloud-save/v1/data/
      projects/<projectId>/environments/<environmentId>/players/<playerId>/items ; pages of 20 keys, pass the last key
      as ?after=<key> and merge the "results" of all pages first. See docs/RESEARCH_DATA.md.)
  3. A plain map {"<key>": <value>, ...} saved as <playerId>.json.

Key formats (all schema 2 payloads have the same fields; only the key style differs):
  CutAChoose_<round>_<ScenarioType>_<runId>_P<role>   round record, readable style (current builds)
  PlayerData_<runId>_P<role>                          final reward record, readable style (current builds)
  CC_<runId>_P<role>_R<round> / CC_<runId>_P<role>_final   run-scoped style of the first schema 2 test builds
  CutAChoose_<round>_<type> / PlayerData              schema 1 (legacy, no run ID): listed in legacy_keys.csv only
Round 0-5, role 1 = Player 1 (master), 2 = Player 2. Any other key is listed in unknown_keys.csv (never dropped silently).

Usage:
  python cc_export.py OUT_DIR FILE [FILE ...] [--include-pii]

Outputs in OUT_DIR: experiments.csv (one row per run), players.csv (one row per run and role), rounds.csv (one row per
round record), legacy_keys.csv, unknown_keys.csv. Personal fields of the final record (Name, Email, PhoneNumber, ID) are
left out unless --include-pii is given. Values stored as JSON strings (legacy style) are decoded automatically.

players.csv, last columns: Completed and StoredRoundResult are the final record's own Completed and PaymentRoundResult
fields. Records saved before these fields existed leave both columns empty; that is not an issue. PaymentRoundResult
stays what it always was: the result found in the round record of the payment round.
"""
import csv
import json
import os
import re
import sys

ROUND_KEY = re.compile(r"^CutAChoose_(?P<round>\d+)_(?P<type>[A-Za-z]+)_(?P<run>[A-Za-z0-9-]+)_P(?P<role>\d+)$")
FINAL_KEY = re.compile(r"^PlayerData_(?P<run>[A-Za-z0-9-]+)_P(?P<role>\d+)$")
CC_ROUND_KEY = re.compile(r"^CC_(?P<run>[A-Za-z0-9-]+)_P(?P<role>\d+)_R(?P<round>\d+)$")
CC_FINAL_KEY = re.compile(r"^CC_(?P<run>[A-Za-z0-9-]+)_P(?P<role>\d+)_final$")
LEGACY_KEY = re.compile(r"^(CutAChoose_\d+_[A-Za-z]+|PlayerData)$")
REGIONS = ["RedX", "GreenO", "RedO", "GreenX"]  # region indices 0-3 (Red, Green, Yellow, Blue on screen)
PII_FIELDS = ["Name", "Email", "PhoneNumber", "ID"]
EXPECTED_ROUNDS = 6


def decode(value):
    """Schema 2 stores JSON objects; legacy records are JSON strings. Return a dict when possible."""
    if isinstance(value, str):
        try:
            return json.loads(value)
        except ValueError:
            return value
    return value


def classify(key):
    """Returns (kind, info): kind is 'round', 'final', 'legacy' or 'unknown'. Legacy is checked first."""
    if LEGACY_KEY.match(key):
        return "legacy", {}
    for kind, pattern, fmt in (("round", ROUND_KEY, "readable"), ("final", FINAL_KEY, "readable"),
                               ("round", CC_ROUND_KEY, "CC"), ("final", CC_FINAL_KEY, "CC")):
        m = pattern.match(key)
        if m:
            info = {"run": m["run"], "role": int(m["role"]), "format": fmt}
            if kind == "round":
                info["round"] = int(m["round"])
                info["type"] = m.groupdict().get("type")  # None for CC keys (they carry no condition)
            return kind, info
    return "unknown", {}


def load_player_file(path):
    with open(path, encoding="utf-8") as f:
        doc = json.load(f)
    player_id = os.path.splitext(os.path.basename(path))[0]
    if isinstance(doc, dict) and "items" in doc and isinstance(doc["items"], dict):
        return doc.get("playerId") or player_id, {k: decode(v) for k, v in doc["items"].items()}, \
            [k["key"] for k in doc.get("allKeys", [])] or list(doc["items"].keys())
    if isinstance(doc, dict) and "results" in doc:
        items = {r["key"]: decode(r.get("value")) for r in doc["results"]}
        return player_id, items, list(items.keys())
    if isinstance(doc, dict):
        return player_id, {k: decode(v) for k, v in doc.items()}, list(doc.keys())
    raise ValueError(path + ": unsupported JSON layout")


def winnings_formula(x):
    return 30 + max(0.0, (x - 45) * 1.5)


def main(argv):
    include_pii = "--include-pii" in argv
    args = [a for a in argv if a != "--include-pii"]
    if len(args) < 2:
        print(__doc__)
        return 2
    out_dir, files = args[0], args[1:]
    os.makedirs(out_dir, exist_ok=True)

    rounds = {}    # (run, role, round) -> [entry, ...]   entry = {owner, key, rec, format, type}
    finals = {}    # (run, role) -> [entry, ...]
    legacy = []    # (owner, key)
    unknown = []   # (owner, key, reason)
    for path in files:
        owner, items, all_keys = load_player_file(path)
        for key, value in items.items():
            kind, info = classify(key)
            if kind in ("round", "final") and not isinstance(value, dict):
                unknown.append((owner, key, "value is not a JSON object"))
                continue
            entry = dict(info, owner=owner, key=key, rec=value)
            if kind == "round":
                rounds.setdefault((info["run"], info["role"], info["round"]), []).append(entry)
            elif kind == "final":
                finals.setdefault((info["run"], info["role"]), []).append(entry)
            elif kind == "unknown":
                unknown.append((owner, key, "unrecognized key format"))
        for k in all_keys:
            kind, _ = classify(k)
            if kind == "legacy":
                legacy.append((owner, k))
            elif kind == "unknown" and k not in items:
                unknown.append((owner, k, "unrecognized key format (value not read)"))

    runs = sorted({k[0] for k in rounds} | {k[0] for k in finals})
    round_cols = ["RunId", "PlayerRole", "ScenarioNum", "ScenarioType", "OwnerPlayerId", "UnityPlayerId", "RunIdShared",
                  "RoomName", "userID", "surveyID", "PlayerStartTime", "PlayerTimeCut", "CutRed", "CutGreen"] \
        + ["Own_" + r for r in REGIONS] + ["Other_" + r for r in REGIONS] + ["Cells_" + r for r in REGIONS] \
        + ["Chosen1", "Chosen2", "SumOfMyPart", "SumCheck", "CountPlayerSeeOther", "ChatMessages", "isAgreed",
           "PlayerName", "otherPlayerName", "Key", "KeyFormat", "KeyScenarioCheck", "Duplicate"]
    player_cols = ["RunId", "PlayerRole", "OwnerPlayerId", "RoundsPresent", "RoundsMissing", "FinalPresent",
                   "WinRandIndex", "PaymentRoundResult", "Winnings", "WinningsCheck", "UserID", "SurveyID",
                   "RoundKeysListed", "FinalKey"] + (PII_FIELDS if include_pii else []) \
        + ["Completed", "StoredRoundResult"]
    exp_cols = ["RunId", "RunIdShared", "RoomName", "Roles", "DistinctPlayerIds", "Complete", "SameWinRandIndex",
                "CrossChecks", "Issues", "KeyFormats"]

    with open(os.path.join(out_dir, "rounds.csv"), "w", newline="", encoding="utf-8") as fr, \
            open(os.path.join(out_dir, "players.csv"), "w", newline="", encoding="utf-8") as fp, \
            open(os.path.join(out_dir, "experiments.csv"), "w", newline="", encoding="utf-8") as fe:
        wr, wp, we = csv.writer(fr), csv.writer(fp), csv.writer(fe)
        wr.writerow(round_cols)
        wp.writerow(player_cols)
        we.writerow(exp_cols)
        for run in runs:
            issues, cross = [], []
            roles = sorted({k[1] for k in rounds if k[0] == run} | {k[1] for k in finals if k[0] == run})
            owners, formats = set(), set()
            win_index = {}
            for role in roles:
                role_owners = set()
                indices = sorted(r for (ru, ro, r) in rounds if ru == run and ro == role)
                present = [r for r in indices if 0 <= r < EXPECTED_ROUNDS]
                missing = [r for r in range(EXPECTED_ROUNDS) if r not in present]
                if len(present) != len(indices):
                    issues.append("P%d round indices outside 0-%d: %s" % (role, EXPECTED_ROUNDS - 1,
                                                                         [r for r in indices if r not in present]))
                for r in indices:
                    entries = rounds[(run, role, r)]
                    if len(entries) > 1:
                        issues.append("P%d R%d duplicate records: %s" % (role, r, [e["key"] for e in entries]))
                    for n, e in enumerate(entries):
                        owner, rec = e["owner"], e["rec"]
                        role_owners.add(rec.get("UnityPlayerId") or owner)
                        formats.add(e["format"])
                        own, other, cells = rec.get("PlayerColorValues", {}), rec.get("OtherPlayerColorValues", {}), \
                            rec.get("AmountOfColor", {})
                        chosen = rec.get("PlayerChoosenColors", [-1, -1])
                        total = sum(own.get(REGIONS[i], 0) for i in chosen if 0 <= i < 4)
                        sum_ok = abs(total - rec.get("SumOfMyPart", 0)) < 1e-3
                        if not sum_ok:
                            issues.append("P%d R%d SumOfMyPart != own values of chosen regions" % (role, r))
                        if rec.get("ScenarioNum") != r:
                            issues.append("P%d R%d ScenarioNum %s" % (role, r, rec.get("ScenarioNum")))
                        if rec.get("RunId") != run or rec.get("PlayerRole") != role:
                            issues.append("P%d R%d key/record identity mismatch" % (role, r))
                        if e["type"] is None:
                            type_check = "n/a"
                        elif e["type"] == rec.get("ScenarioType"):
                            type_check = "ok"
                        else:
                            type_check = "MISMATCH"
                            issues.append("P%d R%d key condition %s != record ScenarioType %s"
                                          % (role, r, e["type"], rec.get("ScenarioType")))
                        cut = rec.get("PlayerCutValues", {})
                        wr.writerow([run, role, r, rec.get("ScenarioType"), owner, rec.get("UnityPlayerId"),
                                     rec.get("RunIdShared"), rec.get("RoomName"), rec.get("userID"), rec.get("surveyID"),
                                     rec.get("PlayerStartTime"), rec.get("PlayerTimeCut"), cut.get("Red"), cut.get("Green")]
                                    + [own.get(x) for x in REGIONS] + [other.get(x) for x in REGIONS]
                                    + [cells.get(x) for x in REGIONS]
                                    + [chosen[0] if len(chosen) > 0 else None, chosen[1] if len(chosen) > 1 else None,
                                       rec.get("SumOfMyPart"), "ok" if sum_ok else "MISMATCH",
                                       rec.get("CountPlayerSeeOther"), len(rec.get("ChatHistory") or []),
                                       rec.get("isAgreed"), rec.get("PlayerName"), rec.get("otherPlayerName"),
                                       e["key"], e["format"], type_check, n > 0 or len(entries) > 1])
                if missing:
                    issues.append("P%d missing rounds %s" % (role, missing))
                fin_entries = finals.get((run, role), [])
                if len(fin_entries) > 1:
                    issues.append("P%d duplicate final records: %s" % (role, [e["key"] for e in fin_entries]))
                win_res, win_ok = None, None
                if fin_entries:
                    fin = fin_entries[0]
                    owner, rec = fin["owner"], fin["rec"]
                    role_owners.add(rec.get("UnityPlayerId") or owner)
                    formats.add(fin["format"])
                    if rec.get("RunId") != run or rec.get("PlayerRole") != role:
                        issues.append("P%d final key/record identity mismatch" % role)
                    idx = rec.get("WinRandIndex")
                    win_index[role] = idx
                    if (run, role, idx) in rounds:
                        win_res = rounds[(run, role, idx)][0]["rec"].get("SumOfMyPart")
                        win_ok = abs(winnings_formula(win_res) - rec.get("Winnings", -1)) < 1e-2
                        if not win_ok:
                            issues.append("P%d Winnings != 30 + max(0, (x - 45) * 1.5)" % role)
                    stored = rec.get("PaymentRoundResult")
                    if stored is not None and win_res is not None and abs(stored - win_res) > 1e-3:
                        issues.append("P%d stored payment-round result %s != round record %s" % (role, stored, win_res))
                    completed = rec.get("Completed")
                    if completed is False:
                        issues.append("P%d final record is marked as not completed" % role)
                    elif completed is True and missing:
                        issues.append("P%d final record is marked as completed but rounds are missing" % role)
                    listed = rec.get("RoundKeys") or []
                    unlisted = []
                    for k in listed:
                        kind, info = classify(k)
                        if kind != "round" or (info["run"], info["role"], info["round"]) not in rounds:
                            unlisted.append(k)
                    if unlisted:
                        issues.append("P%d final lists round keys not found: %s" % (role, unlisted))
                    wp.writerow([run, role, owner, len(present), " ".join(map(str, missing)), True, idx, win_res,
                                 rec.get("Winnings"), {None: "n/a", True: "ok", False: "MISMATCH"}[win_ok],
                                 rec.get("UserID"), rec.get("SurveyID"), len(listed), fin["key"]]
                                + ([rec.get(x) for x in PII_FIELDS] if include_pii else [])
                                + [completed, stored])
                else:
                    issues.append("P%d final record missing" % role)
                    wp.writerow([run, role, "", len(present), " ".join(map(str, missing)), False, "", "", "", "n/a",
                                 "", "", "", ""] + (["" for _ in PII_FIELDS] if include_pii else []) + ["", ""])
                if len(role_owners) > 1:
                    issues.append("P%d records from %d different players" % (role, len(role_owners)))
                owners |= role_owners
            if roles != [1, 2]:
                issues.append("roles present %s (expected [1, 2])" % roles)
            # Cross-player checks per round: shared condition, identical cell counts, mirrored region values.
            for r in range(EXPECTED_ROUNDS):
                a, b = rounds.get((run, 1, r)), rounds.get((run, 2, r))
                if not (a and b):
                    continue
                a, b = a[0]["rec"], b[0]["rec"]
                ok = a.get("ScenarioType") == b.get("ScenarioType") and a.get("AmountOfColor") == b.get("AmountOfColor") \
                    and all(abs(a["OtherPlayerColorValues"][x] - b["PlayerColorValues"][x]) < 1e-3 for x in REGIONS) \
                    and all(abs(b["OtherPlayerColorValues"][x] - a["PlayerColorValues"][x]) < 1e-3 for x in REGIONS)
                got = sorted([i for i in a.get("PlayerChoosenColors", []) + b.get("PlayerChoosenColors", []) if i >= 0])
                ok = ok and got == [0, 1, 2, 3]
                cross.append("R%d:%s" % (r, "ok" if ok else "MISMATCH"))
                if not ok:
                    issues.append("R%d cross-player mismatch" % r)
            first = next((rounds[k][0]["rec"] for k in sorted(rounds) if k[0] == run), None) or \
                next((finals[k][0]["rec"] for k in sorted(finals) if k[0] == run), {})
            same_idx = len(set(win_index.values())) == 1 and len(win_index) == 2
            if len(win_index) == 2 and not same_idx:
                issues.append("payment round differs between the players: %s" % win_index)
            complete = not issues
            we.writerow([run, first.get("RunIdShared"), first.get("RoomName"), " ".join(map(str, roles)), len(owners),
                         complete, same_idx, " ".join(cross), " | ".join(issues), " ".join(sorted(formats))])

    with open(os.path.join(out_dir, "legacy_keys.csv"), "w", newline="", encoding="utf-8") as fl:
        wl = csv.writer(fl)
        wl.writerow(["OwnerPlayerId", "Key", "Schema"])
        for owner, key in sorted(set(legacy)):
            wl.writerow([owner, key, 1])
    with open(os.path.join(out_dir, "unknown_keys.csv"), "w", newline="", encoding="utf-8") as fu:
        wu = csv.writer(fu)
        wu.writerow(["OwnerPlayerId", "Key", "Reason"])
        for row in sorted(set(unknown)):
            wu.writerow(row)
    n_rounds = sum(len(v) for v in rounds.values())
    n_finals = sum(len(v) for v in finals.values())
    print("runs: %d, round records: %d, final records: %d, legacy keys: %d, unknown keys: %d -> %s"
          % (len(runs), n_rounds, n_finals, len(set(legacy)), len(set(unknown)), out_dir))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
