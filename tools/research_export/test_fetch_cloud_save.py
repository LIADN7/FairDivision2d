#!/usr/bin/env python3
"""Tests for fetch_cloud_save.py against a local mock of the Cloud Save Admin API (synthetic records, no internet).

The last test runs the whole export for 800 synthetic participants: download, cc_export.py, reward_list.py.
Run:  python tools/research_export/test_fetch_cloud_save.py
"""
import contextlib
import csv
import glob
import io
import json
import os
import sys
import tempfile
import threading
import unittest
import urllib.parse
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import cc_export  # noqa: E402
import fetch_cloud_save as fetch  # noqa: E402
import reward_list  # noqa: E402
from test_cc_export import add_run, add_verification_fields  # noqa: E402

ROOT = "/cloud-save/v1/data/projects/PROJECT/environments/ENVIRONMENT/players"


class MockCloudSave:
    """players: {playerId: {key: value}}; paging as documented (100 player IDs, 20 records, links.next, cursors)."""

    def __init__(self, players, throttle_every=0):
        self.players, self.throttle_every, self.count, self.methods = players, throttle_every, 0, set()
        mock = self

        class Handler(BaseHTTPRequestHandler):
            protocol_version = "HTTP/1.1"
            wbufsize = -1  # one packet per reply; two small writes wait for a delayed acknowledgement

            def do_GET(self):
                mock.count += 1
                mock.methods.add(self.command)
                url = urllib.parse.urlparse(self.path)
                query = {k: v[0] for k, v in urllib.parse.parse_qs(url.query).items()}
                if self.headers.get("Authorization") != "Basic synthetic":
                    return self.reply(401, {})
                if mock.throttle_every and mock.count % mock.throttle_every == 0:
                    return self.reply(429, {}, {"Retry-After": "7"})
                if url.path == ROOT:
                    ids = [i for i in sorted(mock.players) if i > query.get("start", "")]
                    size, rows = int(query.get("limit", 20)), ids
                    page = [{"id": i, "accessClasses": {"default": {"numKeys": len(mock.players[i])}}} for i in rows[:size]]
                    last, cursor = page[-1]["id"] if page else "", "start"
                else:
                    items = mock.players[url.path[len(ROOT) + 1:-len("/items")]]
                    size, rows = 20, [k for k in sorted(items) if k > query.get("after", "")]
                    page = [{"key": k, "value": items[k]} for k in rows[:size]]
                    last, cursor = page[-1]["key"] if page else "", "after"
                more = len(rows) > size
                self.reply(200, {"results": page, "links": {"next": "%s?%s=%s" % (url.path, cursor, last) if more else ""}})

            def reply(self, status, doc, headers=None):
                body = json.dumps(doc).encode("utf-8")
                self.send_response(status)
                for name, value in (headers or {}).items():
                    self.send_header(name, value)
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                self.wfile.write(body)

            def log_message(self, *args):
                pass

        self.server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        threading.Thread(target=self.server.serve_forever, daemon=True).start()
        self.url = "http://127.0.0.1:%d" % self.server.server_address[1]

    def close(self):
        self.server.shutdown()
        self.server.server_close()


class FetchTests(unittest.TestCase):
    def setUp(self):
        self.now, self.sleeps = 0.0, []

    def client(self, mock, **kwargs):
        def sleep(seconds):
            self.sleeps.append(seconds)
            self.now += seconds
        self.addCleanup(mock.close)
        return fetch.Client(mock.url, "Basic synthetic", clock=lambda: self.now, sleep=sleep, **kwargs)

    def test_pages_of_players_and_records_are_all_read(self):
        players = {"player%04d" % i: {"key%03d" % k: {"n": k} for k in range(45 if i == 7 else 3)} for i in range(250)}
        mock = MockCloudSave(players)
        with tempfile.TemporaryDirectory() as out:
            self.assertEqual(fetch.download(self.client(mock), "PROJECT", "ENVIRONMENT", out), (250, 250, 249 * 3 + 45))
            owner, items, keys = cc_export.load_player_file(os.path.join(out, "player0007.json"))
            self.assertEqual((owner, len(items), len(keys)), ("player0007", 45, 45))
        self.assertEqual(mock.methods, {"GET"})
        self.assertEqual(mock.count, 3 + 249 + 3)

    def test_rate_limit_answers_are_waited_out_and_a_second_run_continues(self):
        players = {"player%02d" % i: {"PlayerData": "{}"} for i in range(12)}
        client = self.client(MockCloudSave(players, throttle_every=5))
        with tempfile.TemporaryDirectory() as out:
            self.assertEqual(fetch.download(client, "PROJECT", "ENVIRONMENT", out), (12, 12, 12))
            self.assertGreater(client.throttled, 0)
            self.assertEqual(self.sleeps, [7.0] * client.throttled)   # exactly what Retry-After asked for
            os.remove(os.path.join(out, "player03.json"))
            self.assertEqual(fetch.download(client, "PROJECT", "ENVIRONMENT", out), (12, 1, 1))
            self.assertEqual(fetch.download(client, "PROJECT", "ENVIRONMENT", out, refresh=True), (12, 12, 12))

    def test_request_window_is_respected(self):
        client = self.client(MockCloudSave({"player%02d" % i: {"k": 1} for i in range(12)}), window_requests=5)
        with tempfile.TemporaryDirectory() as out, contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(fetch.download(client, "PROJECT", "ENVIRONMENT", out), (12, 12, 12))
        self.assertEqual(len(self.sleeps), 2)   # 13 requests in windows of 5
        self.assertTrue(all(s > fetch.WINDOW_SECONDS - 1 for s in self.sleeps))

    def test_wrong_credentials_and_unsafe_output_are_refused(self):
        client = self.client(MockCloudSave({"player": {"k": 1}}))
        client.authorization = "Basic wrong"
        with tempfile.TemporaryDirectory() as out, self.assertRaises(SystemExit) as stop:
            fetch.download(client, "PROJECT", "ENVIRONMENT", out)
        self.assertNotIn("wrong", str(stop.exception))
        os.environ["UNITY_SERVICE_ACCOUNT_KEY_ID"], os.environ["UNITY_SERVICE_ACCOUNT_SECRET"] = "synthetic", "synthetic"
        try:
            with contextlib.redirect_stdout(io.StringIO()) as text:
                self.assertEqual(fetch.main([os.path.dirname(os.path.abspath(__file__)), "--project-id", "P",
                                             "--environment-id", "E"]), 2)
            self.assertIn("inside a Git repository", text.getvalue())
        finally:
            del os.environ["UNITY_SERVICE_ACCOUNT_KEY_ID"], os.environ["UNITY_SERVICE_ACCOUNT_SECRET"]

    def test_payment_list_for_800_participants(self):
        players, expected = {}, {}
        for match in range(400):
            run, items = "20270101-%06d-%06x" % (100000 + match, match), {1: {}, 2: {}}
            owners = ("a%05d" % match, "b%05d" % match)
            # Match 0 is incomplete: Player 1 never recorded round 5; match 1 has the older layout without the new fields.
            add_run(items, run, "Info" if match % 2 else "Chat", "readable", owners=owners)
            if match != 1:
                add_verification_fields(items)
            for role in (1, 2):
                for rec in items[role].values():
                    names = ("SurveyID", "UserID") if rec["RecordType"] == "final" else ("surveyID", "userID")
                    rec[names[0]], rec[names[1]] = "SURVEY1", "U%d%05d" % (role, match)
                if match == 0 and role == 1:
                    del items[1]["CutAChoose_5_InfoAChat_%s_P1" % run]
                    items[1]["PlayerData_%s_P1" % run]["Completed"] = False
                else:
                    expected["U%d%05d" % (role, match)] = str(items[role]["PlayerData_%s_P%d" % (run, role)]["Winnings"])
                players[owners[role - 1]] = items[role]
        client = self.client(MockCloudSave(players))
        with tempfile.TemporaryDirectory() as tmp, contextlib.redirect_stdout(io.StringIO()):
            raw, out = os.path.join(tmp, "raw"), os.path.join(tmp, "out")
            self.assertEqual(fetch.download(client, "PROJECT", "ENVIRONMENT", raw), (800, 800, 400 * 14 - 1))
            self.assertEqual((client.requests, self.sleeps), (808, []))   # inside one 30-minute window, no waiting
            self.assertEqual(cc_export.main([out] + sorted(glob.glob(os.path.join(raw, "*.json")))), 0)
            self.assertEqual(reward_list.main([out]), 0)
            with open(os.path.join(out, "reward_list.csv"), encoding="utf-8", newline="") as f:
                rows = list(csv.DictReader(f))
            with open(os.path.join(out, "reward_review.csv"), encoding="utf-8", newline="") as f:
                review = {r["userID"]: r for r in csv.DictReader(f)}
        self.assertEqual(len(rows), 799)                                   # one row per completed participant
        self.assertEqual({r["userID"]: r["winnings"] for r in rows}, expected)
        self.assertEqual(review["U100000"]["Status"], "NEEDS_REVIEW")
        self.assertIn("marked as not completed", review["U100000"]["Issues"])
        self.assertEqual(review["U200000"]["Status"], "INCLUDED")          # the partner did complete


if __name__ == "__main__":
    unittest.main()
