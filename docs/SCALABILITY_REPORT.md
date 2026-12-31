# Scalability and reliability: what was built and what was measured (2026-12-31)

Branch `feat/scalable-matchmaking`. Goal: up to 800 participants, 200 at the same time, two players per match, six rounds,
one verifiable payment per person who finishes. All tests used synthetic IDs, the separate test pools of the existing Photon
application (`uxtest_2.42`, `uxload..._2.42`) and the Unity environment `development`. Nothing was deployed and no
participant data was read.

## 1. What was wrong before

| Finding | Consequence |
|---|---|
| Three fixed rooms of two players | At most **6 people** could play at once |
| The first player in a room started practice alone, and the room stayed open during the whole game | A stranger could enter a running match after a departure |
| Every open lobby or end screen kept a Photon connection | People who were not playing used the 200 concurrent users |
| A failed first connection left the lobby on "Connecting..." forever | The participant had to reload |
| The final record had no result of the payment round and no completion flag | A payment could be checked only by joining it with a round record |
| No tool downloaded all records (the old one held credentials and was removed) | No complete export for 800 people |

## 2. What changed

- **Matchmaking** (`Assets/Script/Matchmaking/MatchmakingFlow.cs`, `Launcher.cs`): one button. Photon's `JoinRandomOrCreateRoom`
  finds or opens a room for two. Before anything else happens in that room, the waiting client closes it and waits for the
  server's confirmation; only then does it start, search again or time out. So a match starts once, with two people, and
  nobody can enter it later.
- **People who press at the same moment** may each open a room. A waiting client therefore searches again after a random
  3-13 s (later 6-26 s).
- **Old and new versions never mix**: rooms carry a version mark that older builds do not have. App ID, region and
  AppVersion are unchanged.
- **The same survey link in two tabs is never paired with itself**: the Photon user ID is a one-way hash of the survey IDs.
- **Connections** exist only while someone searches or plays.
- **Waiting card**, three-minute limit, search again, exit ([wording awaiting approval](MICROCOPY_INVENTORY.md)).
- **End screen**: `showRewardAmount` (Inspector, `EndGamePlayerDataManager` in `EndGameFlow`), off by default. Display only.
- **Final record**: `PaymentRoundResult`, `Completed`. **Export**: `fetch_cloud_save.py`, checks for the new fields.

Not changed: valuations, cutting and choosing, round schedule, conditions, payment draw and formula, saving moments, survey URL.

## 3. Load tests

Each lightweight client is a real Photon connection running the game's own matchmaking code; its six rounds are simulated
messages, and its seven records are real Cloud Save writes of realistic size. "Entry to match" starts at the button press.

| Clients (arrival) | Connected at once | Matches | Entry to match, s: median / p95 / max | Records stored / expected | 429 | Unmatched, double starts, foreign messages |
|---|---|---|---|---|---|---|
| 2 (together) | 2 | 1 | 15.2 / 15.4 / 15.4 | 14 / 14 | 0 | 0 |
| 10 (gradual) | 10 | 5 | 1.4 / 3.3 / 3.3 | 70 / 70 | 0 | 0 |
| 20 (together) | 20 | 10 | 6.6 / 9.8 / 10.0 | 140 / 140 | 0 | 0 |
| 50 (waves) | 50 | 25 | 6.0 / 7.9 / 10.8 | 350 / 350 | 0 | 0 |
| 100 (gradual) | 100 | 50 | 1.5 / 1.8 / 12.0 | 700 / 700 | 0 | 0 |
| 150 (together) | 150 | 75 | 10.8 / 16.6 / 30.5 | 1,050 / 1,050 | 0 | 0 |
| **200 (gradual)** | **200** | **100** | 1.5 / 1.9 / 2.2 | **1,400 / 1,400** | 0 | 0 |

The records of every stage, and of the mixed run below, were downloaded again and compared with what was sent: none missing, different or unexpected.
At 200 that is 1,200 round records and 200 payment records.

**Complete real games** (the unmodified game as a headless Windows Development build; saves read back from Cloud Save):

| Real clients | At the same time | Finished | Round + payment records | Whole game, s: median / max |
|---|---|---|---|---|
| 10 | - | 10 | 60 + 10 | about 50 |
| 20 | - | 20 | 120 + 20 | 47.5 / 52.2 |
| 20 | + 180 lightweight clients = **200 connections** | 20 (and 180) | 120 + 20 (and 1,080 + 180) | 54.4 / 64.0 |
| 4, one leaves in round 1 | - | 2 | 12 + 2; the other pair has no payment record, and the remaining player sees the existing notice | 40 |

So 200 simultaneous connections with 100 matches are measured; **20 simultaneous complete games** are the most that ran with
the real game. 200 complete browser games at once were **not** tested.

**Complete games in real browsers** (WebGL Development build, two Chromium windows, driven by mouse):

| Game | Result |
|---|---|
| Two browsers, amount hidden (default) | Paired, practice, six rounds, saved: 12 + 2 records, one shared payment round, amounts match the formula, survey return with `surveyID`, `userID`, `status=finish` (to a local test address) |
| One browser, two different participants, amount visible | Same result with different amounts (42.21 and 30, on screen and in the payment list). Both participants share one anonymous cloud player there; 14 separate records, nothing overwritten |
| Two browsers, six rounds, nobody pressed Save | 12 round records, no payment record; the reward list holds both for review instead of paying |

Also checked in the browser: cancel and search again; a link without IDs or with only one ID opens the existing dialog and joins
no room; a visitor who chooses regular play is paired; a waiting page that stood still for 32 s reconnects and is paired.

**Release build** (profile "Web - Desktop - Release", commit `422702e`, unchanged committed settings): succeeded, 0 errors, 10.7 MB
compressed, 30 minutes. Its unpacked files contain no test-mode code, test robot, read-back or redirect probe; the Unity
environment is `production`; `serve_test_build.py --check-only` refuses it, as it should. It was **not started**: it would
connect to production. That is the owner's controlled test (PROJECT_CONTEXT 13.3, item 10).

![Lobby and waiting states](scalability-evidence/lobby_and_waiting_states.png)
![End screen: amount hidden, saved, amount visible](scalability-evidence/end_screen.png)

### Timing at the round changes

At 200 clients all players saved within the same seconds: 1,400 writes in about 50 s, median 0.20 s, slowest 0.65 s, no retry.

### Functional cases (real Photon service, 179 clients, all passed on the final code)

Two enter; one waits 70 s; two, 16 and 20 at the same moment; an odd number; cancel; time limit and retry; 15 presses of the
button; a connection that dies while waiting, while pairing, after the start; the same ID in two tabs; an older build and
another version waiting; both players leaving together (30 pairs); a partner who arrives exactly at the time limit (24 pairs:
18 started, 6 did not, none one-sided).

## 4. Problems found by the tests

| Problem | Kind | Result |
|---|---|---|
| People who pressed at the same moment needed up to 38 s (median 17 s) to find each other | Game (new code) | Wider random search-again range; in two later runs of the same case median 9.0 and 10.5 s, slowest 15.5 and 18.6 s; slowest in the 150-client burst 30.5 s |
| Chat counts of 10 real clients did not match | Test tool: its robot sent a second line while the next round was loading | Fixed; 20 and 20+180 clients then matched |
| One `NullReferenceException` in the test tool at 180+20 clients | **Not explained.** It appeared once, in one lightweight client; that client, its match and all its records were complete. It did not come back in 9 further runs with stack traces switched on (four with 180 clients, four with 60 clients leaving in pairs, and the full 180+20 run) | Open; never seen in a real game client |
| The browser script clicked 21 pixels too high, and missed the Save button when the amount is hidden | Test tool | Fixed; both complete games ran through |

## 5. Cloud Save for 800 participants

Measured with 40 real game clients: 7 records and 68.4 KB per participant (round record 10.8-11.6 KB, payment record 0.7 KB).

| | 800 participants | Limit or free quota |
|---|---|---|
| Stored data | about 55 MB | 5 GiB free; 5 MiB per player |
| Writes | 5,600 (plus retries) | 1,000,000 a month free; 600 a minute per player |
| Reads by the game | 0 (the read-back exists only in test builds) | - |
| Reads for one export | about 808 requests | 1,000 in 30 minutes |
| Sign-ins | about 800 | free; **600 an hour and 15 a second from one IP address** |
| Written at the same moment | 200 records at the end of a round, 200 payments at the end | measured without a delay or a 429 |

No other service or subscription is needed. How much of the monthly quota earlier experiments already use can be seen only in
the Unity dashboard.

## 6. Limits to know before an experiment

- **One network, many people.** More than about 600 sign-ins an hour from one public IP address (a campus, one lab) are
  refused for a while. Participants at home are not affected.
- **200 is the plan's hard edge.** Lobby and end screens do not count, but searching and playing do. If more than 200 press
  at once, the extra people see "the game server is busy" and can try again. Invite in waves of at most about 180.
  Load tests, Editor sessions and other builds of this Photon application share the same 200.
- **A hidden tab stops the game** (browser behaviour). Someone who waits in a background tab cannot be paired. On
  returning, the game reconnects and searches again by itself (tested: a page that stood still for 32 s was then paired).
  The waiting card asks people to keep the window visible.
- **The same person on two devices** is not blocked. The export marks a repeated `surveyID` + `userID` for review.
- **Hiding the amount is not secrecy.** It is still in the browser's memory and in the saved record. The survey URL does not
  contain it.
- **A partner who leaves** ends the match for both, as before; there is no replacement and no payment record.
- **Old build online.** Its players are never paired with this version, so switch completely, not in parallel.

## 7. How to repeat

Load tests: [tools/load_test/README.md](../tools/load_test/README.md). Browser game:
[tools/webgl_test/two_client_e2e/README.md](../tools/webgl_test/two_client_e2e/README.md). Export:
[RESEARCH_DATA.md section 6](RESEARCH_DATA.md#6-export-and-analysis).
