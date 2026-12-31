#!/usr/bin/env python3
"""Tests for reward_list.py with synthetic records only (no participant data, no network).

Run:  python tools/research_export/test_reward_list.py
"""
import csv
import json
import os
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import cc_export  # noqa: E402
import reward_list  # noqa: E402
from test_cc_export import add_run, add_verification_fields  # noqa: E402


def set_ids(items, run, role, survey_id, user_id):
    """Sets the survey IDs of one player's round records and final record of one run."""
    for key, rec in items[role].items():
        if rec.get("RunId") == run:
            if rec.get("RecordType") == "final":
                rec["SurveyID"], rec["UserID"] = survey_id, user_id
            else:
                rec["surveyID"], rec["userID"] = survey_id, user_id


class RewardListTests(unittest.TestCase):
    def run_tools(self, items, extra_args=()):
        with tempfile.TemporaryDirectory() as tmp:
            paths = []
            for role in (1, 2):
                p = os.path.join(tmp, "player-%d.json" % role)
                with open(p, "w", encoding="utf-8") as f:
                    json.dump(items[role], f)
                paths.append(p)
            out = os.path.join(tmp, "out")
            self.assertEqual(cc_export.main([out] + paths + ["--include-pii"]), 0)
            self.assertEqual(reward_list.main([out] + list(extra_args)), 0)
            with open(os.path.join(out, "reward_list.csv"), encoding="utf-8", newline="") as f:
                rows = list(csv.reader(f))
            with open(os.path.join(out, "reward_review.csv"), encoding="utf-8", newline="") as f:
                review = list(csv.DictReader(f))
            return rows, review

    def test_clean_runs_listed_with_stored_amount(self):
        items = {1: {}, 2: {}}
        add_run(items, "20261214-100000-aaaaaa", "Info", "readable")
        set_ids(items, "20261214-100000-aaaaaa", 1, "S100", "U001")
        set_ids(items, "20261214-100000-aaaaaa", 2, "S100", "U002")
        items[2]["PlayerData_20261214-100000-aaaaaa_P2"]["Winnings"] = 41.123457
        items[2]["CutAChoose_2_Info_20261214-100000-aaaaaa_P2"]["SumOfMyPart"] = (41.123457 - 30) / 1.5 + 45
        delta = (41.123457 - 30) / 1.5 + 45 - 60.0   # P2 picks regions 1 and 2 (40 + 20 = 60)
        items[2]["CutAChoose_2_Info_20261214-100000-aaaaaa_P2"]["PlayerColorValues"]["GreenO"] += delta
        items[1]["CutAChoose_2_Info_20261214-100000-aaaaaa_P1"]["OtherPlayerColorValues"]["GreenO"] += delta
        rows, review = self.run_tools(items)
        self.assertEqual(rows[0], ["surveyID", "userID", "winnings"])
        self.assertEqual(sorted(rows[1:]), [["S100", "U001", "37.5"], ["S100", "U002", "41.123457"]])
        self.assertTrue(all(r["Status"] == "INCLUDED" for r in review))
        p2 = [r for r in review if r["PlayerRole"] == "2"][0]
        self.assertEqual((p2["DisplayedAmount"], p2["Username"], p2["PaymentRound"]), ("41.12", "QA-2", "3"))

    def test_placeholder_test_and_duplicate_ids_are_flagged_not_listed(self):
        items = {1: {}, 2: {}}
        add_run(items, "20261214-110000-bbbbbb", "Chat", "readable")
        add_run(items, "20261214-120000-cccccc", "Info", "readable")
        set_ids(items, "20261214-110000-bbbbbb", 1, "defaultSurveyID", "defaultUserID")  # no IDs in the URL
        set_ids(items, "20261214-110000-bbbbbb", 2, "test22", "12345")                     # provider test entry
        set_ids(items, "20261214-120000-cccccc", 1, "S200", "U777")
        set_ids(items, "20261214-120000-cccccc", 2, "S200", "U777")                        # same participant twice
        rows, review = self.run_tools(items)
        self.assertEqual(rows[1:], [])
        by = {(r["RunId"], r["PlayerRole"]): r for r in review}
        self.assertIn("missing or placeholder survey identifiers", by[("20261214-110000-bbbbbb", "1")]["Issues"])
        self.assertIn("test record", by[("20261214-110000-bbbbbb", "2")]["Issues"])
        for role in ("1", "2"):
            self.assertIn("duplicate participant ID within survey", by[("20261214-120000-cccccc", role)]["Issues"])
            self.assertEqual(by[("20261214-120000-cccccc", role)]["Status"], "NEEDS_REVIEW")

    def test_missing_final_incomplete_and_inconsistent_reward_are_flagged(self):
        items = {1: {}, 2: {}}
        add_run(items, "20261214-130000-dddddd", "Info", "readable")
        set_ids(items, "20261214-130000-dddddd", 1, "S300", "U301")
        set_ids(items, "20261214-130000-dddddd", 2, "S300", "U302")
        del items[2]["PlayerData_20261214-130000-dddddd_P2"]                  # P2 never saved the final record
        del items[1]["CutAChoose_4_InfoAChat_20261214-130000-dddddd_P1"]       # P1 missing a round
        items[1]["PlayerData_20261214-130000-dddddd_P1"]["Winnings"] = 99.0    # P1 reward does not match its round
        rows, review = self.run_tools(items)
        self.assertEqual(rows[1:], [])
        by = {r["PlayerRole"]: r for r in review}
        self.assertIn("missing final record", by["2"]["Issues"])
        self.assertIn("incomplete run (missing rounds 4)", by["1"]["Issues"])
        self.assertIn("winnings inconsistent with the payment-round result", by["1"]["Issues"])
        self.assertNotIn("final record missing", by["1"]["Issues"])  # the partner's issue is not P1's

    def test_completion_flag_keeps_only_completed_players_on_the_list(self):
        items = {1: {}, 2: {}}
        run = "20261214-150000-ffffff"
        add_run(items, run, "Info", "readable")
        set_ids(items, run, 1, "S400", "U401")
        set_ids(items, run, 2, "S400", "U402")
        add_verification_fields(items)
        items[2]["PlayerData_%s_P2" % run]["Completed"] = False
        rows, review = self.run_tools(items)
        self.assertEqual(rows[1:], [["S400", "U401", "37.5"]])
        p2 = [r for r in review if r["PlayerRole"] == "2"][0]
        self.assertEqual(p2["Status"], "NEEDS_REVIEW")
        self.assertIn("P2 final record is marked as not completed", p2["Issues"])

    def test_test_pattern_can_be_disabled(self):
        items = {1: {}, 2: {}}
        add_run(items, "20261214-140000-eeeeee", "Info", "readable")
        set_ids(items, "20261214-140000-eeeeee", 1, "TEST_s", "TEST_u1")
        set_ids(items, "20261214-140000-eeeeee", 2, "TEST_s", "TEST_u2")
        rows, _ = self.run_tools(items)
        self.assertEqual(rows[1:], [])
        rows, review = self.run_tools(items, ["--test-pattern", ""])
        self.assertEqual(len(rows) - 1, 2, [r["Issues"] for r in review])

    def test_displayed_amount_matches_end_screen_format(self):
        self.assertEqual(reward_list.displayed_amount(30.0), "30")
        self.assertEqual(reward_list.displayed_amount(37.5), "37.50")
        self.assertEqual(reward_list.displayed_amount(41.123457), "41.12")


if __name__ == "__main__":
    unittest.main()
