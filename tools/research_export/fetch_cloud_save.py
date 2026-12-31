#!/usr/bin/env python3
"""Download every player's Cloud Save records of one environment (read-only, standard library only).

Writes one <playerId>.json per player into OUT_DIR, in the layout that cc_export.py reads. It only sends GET requests;
it never writes, changes or deletes cloud data. Run it on a researcher's machine, never from the game or a build.

Usage:
  set UNITY_SERVICE_ACCOUNT_KEY_ID and UNITY_SERVICE_ACCOUNT_SECRET in the environment, then
  python fetch_cloud_save.py OUT_DIR --project-id ID --environment-id ID [--refresh]

The service account needs the project role "Cloud Save Viewer" only. Credentials are read from the environment, never
from the command line, and are never printed or stored. OUT_DIR must be outside a Git repository, because the files hold
research data. A repeated run continues: players whose file is already complete are skipped unless --refresh is given
(use --refresh for the final export, so that records saved after an earlier download are included).

Service limits (Cloud Save Admin API): 100 player IDs per page, 20 records per page, 60 requests per second and 1000
requests per 30 minutes. One participant with a single experiment has 7 records (one page), so 800 participants need
about 808 requests. The script stays below the limit by itself and waits when the service answers 429.
"""
import argparse
import base64
import json
import os
import re
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

BASE_URL = "https://services.api.unity.com"
PLAYER_ID = re.compile(r"^[A-Za-z0-9_-]{1,128}$")
WINDOW_SECONDS, WINDOW_REQUESTS = 30 * 60, 950
MAX_ATTEMPTS = 6


class Client:
    def __init__(self, base_url, authorization, clock=time.monotonic, sleep=time.sleep, window_requests=WINDOW_REQUESTS):
        self.base_url, self.authorization = base_url.rstrip("/"), authorization
        self.clock, self.sleep, self.window_requests = clock, sleep, window_requests
        self.sent = []
        self.requests = self.throttled = 0

    def _pace(self):
        now = self.clock()
        self.sent = [t for t in self.sent if now - t < WINDOW_SECONDS]
        if len(self.sent) >= self.window_requests:
            wait = WINDOW_SECONDS - (now - self.sent[0]) + 1
            print("waiting %d s: the service allows 1000 requests per 30 minutes" % wait)
            self.sleep(wait)
        self.sent.append(self.clock())

    def get(self, path, params):
        url = self.base_url + path + ("?" + urllib.parse.urlencode(params) if params else "")
        for attempt in range(1, MAX_ATTEMPTS + 1):
            self._pace()
            self.requests += 1
            request = urllib.request.Request(url, headers={"Authorization": self.authorization, "Accept": "application/json"})
            try:
                with urllib.request.urlopen(request, timeout=60) as response:
                    return json.loads(response.read().decode("utf-8"))
            except urllib.error.HTTPError as error:
                retry_after = error.headers.get("Retry-After") if error.headers else None
                error.close()
                if error.code == 429:
                    self.throttled += 1
                elif error.code < 500:
                    raise SystemExit("Cloud Save answered HTTP %d for %s (check the IDs and the service account's role)"
                                     % (error.code, path.split("/players")[0] + "/players..."))
            except (urllib.error.URLError, TimeoutError, ConnectionError):
                retry_after = None
            if attempt < MAX_ATTEMPTS:
                delay = float(retry_after) if (retry_after or "").strip().isdigit() else min(60.0, 2.0 ** attempt)
                self.sleep(delay)
        raise SystemExit("Cloud Save did not answer after %d attempts; run the same command again to continue" % MAX_ATTEMPTS)


def pages(client, path, cursor_name, id_field, first_params):
    """All results of a paged list. The next page starts at the cursor in links.next, or after the last ID received."""
    params, seen = dict(first_params), set()
    while True:
        doc = client.get(path, params)
        fresh = [r for r in doc.get("results") or [] if r.get(id_field) not in seen]
        for row in fresh:
            seen.add(row.get(id_field))
            yield row
        following = (doc.get("links") or {}).get("next")
        if not following or not fresh:
            return
        query = urllib.parse.parse_qs(urllib.parse.urlparse(following).query)
        params[cursor_name] = query.get(cursor_name, [fresh[-1][id_field]])[0]


def inside_git_repository(path):
    path = os.path.abspath(path)
    while True:
        if os.path.exists(os.path.join(path, ".git")):
            return True
        parent = os.path.dirname(path)
        if parent == path:
            return False
        path = parent


def download(client, project_id, environment_id, out_dir, refresh=False):
    """Returns (players listed, players downloaded, records downloaded)."""
    root = "/cloud-save/v1/data/projects/%s/environments/%s/players" % (project_id, environment_id)
    os.makedirs(out_dir, exist_ok=True)
    listed = downloaded = records = 0
    for player in pages(client, root, "start", "id", {"limit": 100}):
        player_id = player.get("id") or ""
        if not PLAYER_ID.match(player_id):
            raise SystemExit("unexpected player ID format in the player list")
        listed += 1
        target = os.path.join(out_dir, player_id + ".json")
        if os.path.exists(target) and not refresh:
            continue
        results = list(pages(client, "%s/%s/items" % (root, player_id), "after", "key", {}))
        expected = ((player.get("accessClasses") or {}).get("default") or {}).get("numKeys")
        if expected is not None and len(results) < expected:
            raise SystemExit("a player has %d records but only %d were read; run the command again" % (expected, len(results)))
        temporary = target + ".part"   # a stopped run never leaves a half-written player file behind
        with open(temporary, "w", encoding="utf-8") as f:
            json.dump({"results": results}, f, ensure_ascii=False)
        os.replace(temporary, target)
        downloaded += 1
        records += len(results)
    return listed, downloaded, records


def main(argv):
    parser = argparse.ArgumentParser(description="Download Cloud Save records (read-only).")
    parser.add_argument("out_dir")
    parser.add_argument("--project-id", required=True)
    parser.add_argument("--environment-id", required=True)
    parser.add_argument("--refresh", action="store_true", help="download players again even if their file exists")
    args = parser.parse_args(argv)
    key_id, secret = os.environ.get("UNITY_SERVICE_ACCOUNT_KEY_ID"), os.environ.get("UNITY_SERVICE_ACCOUNT_SECRET")
    if not key_id or not secret:
        print("UNITY_SERVICE_ACCOUNT_KEY_ID and UNITY_SERVICE_ACCOUNT_SECRET are not set")
        return 2
    if inside_git_repository(args.out_dir):
        print("refused: OUT_DIR is inside a Git repository; research data must stay outside it")
        return 2
    token = base64.b64encode(("%s:%s" % (key_id, secret)).encode("utf-8")).decode("ascii")
    client = Client(BASE_URL, "Basic " + token)
    listed, downloaded, records = download(client, args.project_id, args.environment_id, args.out_dir, args.refresh)
    print("players: %d, downloaded now: %d, records: %d, requests: %d, rate-limit answers: %d -> %s"
          % (listed, downloaded, records, client.requests, client.throttled, args.out_dir))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
