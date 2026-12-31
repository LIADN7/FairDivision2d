#!/usr/bin/env python3
"""Build the reward list for the survey panel from cc_export.py output (offline, standard library only).

Reads players.csv and experiments.csv written by cc_export.py (run cc_export.py with --include-pii when the review file
should show the entered player usernames). It never connects to Unity services and contains no credentials.

Usage:
  python reward_list.py EXPORT_DIR [OUT_DIR] [--test-pattern REGEX]

Outputs (OUT_DIR defaults to EXPORT_DIR):
  reward_list.csv    surveyID,userID,winnings - only final records with no open issue
  reward_review.csv  every final-record row (and every row without one) with Status INCLUDED / NEEDS_REVIEW, the
                     username, run identity, payment round, its result, the displayed amount and the issues found

Winnings are copied exactly as stored in the final record (the unrounded PlayerData value written by the game); this
tool does not round, convert currency or recompute rewards. DisplayedAmount in the review file is the end-screen
rendering (two decimals, ".00" dropped), for cross-checking only.

Rows go to NEEDS_REVIEW, never to the list, when any of these holds (duplicates are not resolved automatically):
  - missing final record, or missing / non-numeric Winnings
  - missing or placeholder survey identifiers (empty, defaultSurveyID, defaultUserID)
  - test record (surveyID or userID matching --test-pattern, default: contains "test", or starts with SYN_ / QA)
  - the same (surveyID, userID) in more than one row (duplicate participant within a survey)
  - reward inconsistent with the payment-round result (WinningsCheck MISMATCH) or not verifiable (n/a)
  - incomplete run (rounds missing for this player) or a run-level issue reported for this player; this includes a
    final record that the game itself marked as not completed (Completed = false)
"""
import csv
import os
import re
import sys

PLACEHOLDERS = {"", "defaultSurveyID", "defaultUserID"}
DEFAULT_TEST_PATTERN = r"(?i)test|^SYN_|^QA"
LIST_COLUMNS = ["surveyID", "userID", "winnings"]
REVIEW_COLUMNS = ["Status", "surveyID", "userID", "winnings", "DisplayedAmount", "Username", "RunId", "PlayerRole",
                  "WinRandIndex", "PaymentRound", "PaymentRoundResult", "WinningsCheck", "RoundsMissing", "FinalKey",
                  "Issues"]


def displayed_amount(value):
    """End-screen rendering of the reward (EndGamePlayerDataManager.FormatRewardAmount): 2 decimals, '.00' dropped."""
    text = "%.2f" % value
    return text[:-3] if text.endswith(".00") else text


def read_csv(path):
    with open(path, encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f))


def run_issues_for_role(issue_text, role):
    """Run-level issues of experiments.csv that concern this role: 'P<role> ...' or issues naming no player."""
    found = []
    for issue in [i.strip() for i in (issue_text or "").split(" | ") if i.strip()]:
        m = re.match(r"^P(\d+) ", issue)
        if m is None or m.group(1) == str(role):
            found.append(issue)
    return found


def build(players, experiments, test_pattern):
    test_re = re.compile(test_pattern) if test_pattern else None
    run_issues = {e["RunId"]: e.get("Issues", "") for e in experiments}
    ids = {}
    for p in players:
        if p.get("FinalPresent") == "True":
            ids.setdefault((p.get("SurveyID", ""), p.get("UserID", "")), []).append(p)
    review, reward = [], []
    for p in players:
        issues = []
        survey_id, user_id = p.get("SurveyID", ""), p.get("UserID", "")
        winnings_text = p.get("Winnings", "")
        winnings = None
        if p.get("FinalPresent") != "True":
            issues.append("missing final record")
        else:
            try:
                winnings = float(winnings_text)
            except ValueError:
                issues.append("missing or non-numeric winnings")
            if survey_id in PLACEHOLDERS or user_id in PLACEHOLDERS or not survey_id.strip() or not user_id.strip():
                issues.append("missing or placeholder survey identifiers")
            elif test_re and (test_re.search(survey_id) or test_re.search(user_id)):
                issues.append("test record")
            dup = ids.get((survey_id, user_id), [])
            if len(dup) > 1 and survey_id not in PLACEHOLDERS and user_id not in PLACEHOLDERS:
                issues.append("duplicate participant ID within survey (runs: %s)"
                              % " ".join(sorted("%s/P%s" % (d["RunId"], d["PlayerRole"]) for d in dup)))
            check = p.get("WinningsCheck", "")
            if check == "MISMATCH":
                issues.append("winnings inconsistent with the payment-round result")
            elif check != "ok":
                issues.append("payment-round result not found (winnings not verifiable)")
        if p.get("RoundsMissing", "").strip():
            issues.append("incomplete run (missing rounds %s)" % p["RoundsMissing"].strip())
        for issue in run_issues_for_role(run_issues.get(p.get("RunId"), ""), p.get("PlayerRole")):
            if not issue.startswith("P%s missing rounds" % p.get("PlayerRole")) and \
                    not issue.startswith("P%s final record missing" % p.get("PlayerRole")):
                issues.append("run issue: " + issue)
        status = "NEEDS_REVIEW" if issues else "INCLUDED"
        idx = p.get("WinRandIndex", "")
        review.append([status, survey_id, user_id, winnings_text,
                       displayed_amount(winnings) if winnings is not None else "", p.get("Name", ""), p.get("RunId", ""),
                       p.get("PlayerRole", ""), idx, (int(idx) + 1) if idx.lstrip("-").isdigit() else "",
                       p.get("PaymentRoundResult", ""), p.get("WinningsCheck", ""), p.get("RoundsMissing", ""),
                       p.get("FinalKey", ""), " | ".join(issues)])
        if not issues:
            reward.append([survey_id, user_id, winnings_text])
    return reward, review


def main(argv):
    test_pattern = DEFAULT_TEST_PATTERN
    args = []
    i = 0
    while i < len(argv):
        if argv[i] == "--test-pattern" and i + 1 < len(argv):
            test_pattern = argv[i + 1]
            i += 2
            continue
        args.append(argv[i])
        i += 1
    if not args:
        print(__doc__)
        return 2
    export_dir = args[0]
    out_dir = args[1] if len(args) > 1 else export_dir
    players = read_csv(os.path.join(export_dir, "players.csv"))
    experiments_path = os.path.join(export_dir, "experiments.csv")
    experiments = read_csv(experiments_path) if os.path.exists(experiments_path) else []
    reward, review = build(players, experiments, test_pattern)
    os.makedirs(out_dir, exist_ok=True)
    with open(os.path.join(out_dir, "reward_list.csv"), "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(LIST_COLUMNS)
        w.writerows(reward)
    with open(os.path.join(out_dir, "reward_review.csv"), "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(REVIEW_COLUMNS)
        w.writerows(review)
    needs = sum(1 for r in review if r[0] == "NEEDS_REVIEW")
    if "Name" not in (players[0] if players else {}):
        print("note: players.csv has no Name column (run cc_export.py with --include-pii to show usernames)")
    print("reward list: %d rows; review: %d rows, %d need review -> %s" % (len(reward), len(review), needs, out_dir))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
