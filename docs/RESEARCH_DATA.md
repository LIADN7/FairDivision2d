# Research Data — Cloud Save Layout, Export and Validation

> Cloud Save & data integrity batch (`feat/cloud-save-data-integrity`, from `dev` `fd5917d`, 2026-11-12). Owner-approved: run-scoped keys, a shared experiment ID, confirmed saves and a two-step end screen. Research rules, valuations, conditions, payment and reward formula are unchanged. Evidence for every statement below: [PROJECT_CONTEXT §17 "Cloud Save & data integrity batch"](PROJECT_CONTEXT.md#17-current-status-and-handoff).

## 1. Two schemas in the same Cloud Save project

| | Schema 1 (legacy, all data collected before this batch) | Schema 2 (this batch onwards) |
|---|---|---|
| Round record key | `CutAChoose_<round>_<type>`, e.g. `CutAChoose_3_Chat` | `CutAChoose_<round>_<ScenarioType>_<runId>_P<role>`, e.g. `CutAChoose_3_Chat_20261113-093438-da6d43_P2` |
| Reward record key | `PlayerData` | `PlayerData_<runId>_P<role>`, e.g. `PlayerData_20261113-093438-da6d43_P1` |
| Value | a JSON **string** containing the record | a JSON **object** (same field names and values) |
| Link between the two players | nicknames only (`PlayerName` / `otherPlayerName`) | shared `RunId` + `PlayerRole` |
| Repeat play by the same anonymous player | overwrites the previous run's keys | new keys per run; nothing is overwritten |

Cloud Save returns object fields in alphabetical order (field order is not meaningful in JSON). WebGL timestamps have millisecond precision (e.g. `2026-11-12T22:55:02.269+02:00`), Editor ones 100 ns; the stored text is the client's own. Identify the schema by the key: `CutAChoose_<round>_<type>` and `PlayerData` **without** a run ID and role are schema 1; keys that end in `_<runId>_P<role>` (or start with `CC_`) are schema 2. *Readable keys (2026-11-13, `fix/research-data-completeness-keys`, owner-approved):* schema 2 keys begin like the historical ones — round index and condition first — and still carry the run ID and role. The first schema 2 test builds (2026-11-12, `development` only, never deployed) wrote the same payloads under `CC_<runId>_P<role>_R<round>` / `CC_<runId>_P<role>_final`; those test records are left as they are and the exporter reads both styles. Schema 2 records also carry `"SchemaVersion": 2`. The batch never writes, migrates or deletes schema 1 keys; analyse the two schemas separately. Within schema 1, a key holds only the **last** run of that anonymous player (earlier runs of the same browser were overwritten), and the two players of a pair can be matched only through nicknames, round and condition.

## 2. Identities

| Identity | Where it comes from | Field |
|---|---|---|
| Experiment (run) | Drawn once by the client that **creates** the Photon room and stored as the custom room property `ccRunId` at creation (`RoomOptions.CustomRoomProperties`, applied only when the room is created). The joining client receives the same property with the room. Format `yyyyMMdd-HHmmss-xxxxxx` (UTC creation time + 24 random bits, `System.Guid`; `UnityEngine.Random` is not used, so gameplay draws are unchanged). Cached on each client until the lobby starts a new experiment (room button) | `RunId` |
| Shared or local | `true` when the ID came from the room. `false` only if a room had no property (e.g. a room created by an older build): the client then uses a local ID prefixed with `L`, which the partner cannot share — analyse such runs by nickname as in schema 1 | `RunIdShared` |
| Pair / session | Photon room name (`Room_1` … `Room_3`) plus `RunId` | `RoomName` |
| Player 1 / Player 2 | `PhotonNetwork.IsMasterClient` at the start of each real round (1 = master = first chooser, receives the remainder) | `PlayerRole`, and `P<role>` in the key |
| Unity player | Anonymous Unity Authentication player ID (owner of the record; one per browser profile and origin, cached session token) | `UnityPlayerId` |
| Round | `ScenarioNum` 0–5 (shown to players as round 1–6) and `R<round>` in the key | `ScenarioNum`, `ScenarioType` |
| Survey participant | URL parameters `surveyID`, `userID` (WebGL bridge `MasterURL.jslib`: the game page's own URL first, else the embedding page's referrer, e.g. the itch.io page). `Config.CaptureSurveyIds` keeps the first valid value per field for the whole session (never replaced by a placeholder or a later different value); with none, the placeholders `defaultSurveyID` / `defaultUserID` are stored, the end screen offers no survey return, and the record is a manual-review case (§6 "Reward list"). The lobby username is stored separately (`Name`, round `PlayerName`) and never replaces `UserID` (2026-12, `feature/final-readiness`) | `userID` / `surveyID` (round), `UserID` / `SurveyID` (final) |

Two players who share one anonymous identity (two tabs of the same browser profile on the same site) still get different keys, because the role is part of the key.

## 3. Record layout

**Round record** (`CutAChoose_<round>_<ScenarioType>_<runId>_P<role>`; the condition in the key is the record's own `ScenarioType`; one per player and round, saved when the player presses Next). Added fields, all at the top: `SchemaVersion` (2), `RecordType` (`"round"`), `RunId`, `RunIdShared`, `PlayerRole`, `UnityPlayerId`, `RoomName`. All historical fields keep their names, values and meanings (PROJECT_CONTEXT §11): `userID`, `surveyID`, `ScenarioNum`, `ScenarioType`, `PlayerName`, `otherPlayerName`, `ChatHistory`, `isAgreed`, `PlayerCutValues`, `PlayerColorValues`, `OtherPlayerColorValues`, `AmountOfColor`, `PlayerStartTime`, `PlayerTimeCut`, `CountPlayerSeeOther`, `PlayerChoosenColors`, `SumOfMyPart`, `playerCutSquares`. Dates keep the original Newtonsoft text (client local time with offset). Valid zero/empty values: `CountPlayerSeeOther = 0`, empty `ChatHistory`, `isAgreed = false`, an empty region (`0` value, `0` cells).

**Final record** (`PlayerData_<runId>_P<role>`, saved by the end-screen Save button): `SchemaVersion`, `RecordType` (`"final"`), `RunId`, `RunIdShared`, `PlayerRole`, `UnityPlayerId`, `RoomName`, the unchanged legacy reward fields `SurveyID`, `UserID`, `Name`, `Email`, `PhoneNumber`, `ID`, `WinRandIndex`, `Winnings`, and `RoundKeys` (the round keys this client saved in the run). `Email`, `PhoneNumber` and `ID` are empty with the current lobby and end screen (their inputs are inactive); `Name` is the lobby nickname. `Winnings = 30 + max(0, (x − 45)·1.5)` with x = `SumOfMyPart` of round `WinRandIndex` (unchanged).

## 4. Save lifecycle

1. Next in a real round → the round record is frozen (a JSON snapshot) and submitted to `ResearchSaveQueue`. Gameplay continues at once; the save runs in the background and survives the scene load.
2. Each save is confirmed only when the Cloud Save call returns successfully (the service acknowledged the key). A failed attempt is retried up to 3 times per request (1 s, 3 s). After that the record stays `Failed` in memory, with its payload.
3. End screen, **Step A — Save** (`שלח`): registers the final record once (same reward and payment round on every retry), then retries every failed round record, waits for pending ones, and saves the final record. Shows `שומרים את הנתונים...` while saving. Success only when this client recorded **exactly one record for each real round 0–5** (round indices, not a count; a refused or second record for one round counts as a conflict) **and** all 7 records of the player are confirmed: `הנתונים נשמרו בהצלחה.`, Save hidden, return button shown. Failure: `השמירה נכשלה. בדקו את החיבור לאינטרנט ולחצו שוב על "שלח".`, Save enabled for a manual retry. When a round was never recorded or conflicted, a retry cannot help: the same failure state shows `חסרים נתונים מאחד הסבבים ולא ניתן להשלים את השמירה. אנא פנו לצוות המחקר.` instead (agent wording, needs owner confirmation); the recorded rounds and the final record are still saved, and the log names the missing rounds. Repeated presses during a save are ignored.
4. **Step B — return** (`חזרה לאתר הסקר`): a separate click, only after a confirmed save, once per visit; calls the unchanged `Config.RedirectToSurvey` (panel4all URL with `surveyID`, `userID`, `status=finish`, `winnings`); never writes to Cloud Save. Test mode shows it disabled with `מצב בדיקה: המעבר לסקר אינו זמין.` (the redirect is suppressed there anyway). No automatic navigation.

Retries write the same key with the same payload, so they cannot create duplicate records. Practice is still never saved.

## 5. Cloud Save limits (checked 2026-11-12)

Source: Unity Cloud Save docs (player data concept page; Cloud Save client API spec). Per player and access class (this game uses the default class): **2000 keys** and **5 MiB** total; keys must match `[A-Za-z0-9_-]{1,50}`; 600 requests per minute per player.

| Measured (test run, 2026-11-12) | Size |
|---|---|
| Key length (readable keys) | rounds 43 (`Info`/`Chat`), 45 (`Normal`), 48 (`InfoAChat`); final 36; local fallback ID +1. Run IDs are limited to 24 characters, so the longest possible key is exactly 50; a 49- and a 50-character key were saved and read back in `development` (2026-11-13). Earlier `CC_` keys: 31 / 34 |
| Round record | 10.8–11.7 KB (≈10 KB is `playerCutSquares`, 474 cells) |
| Final record | 0.5 KB |
| One run, one player (6 rounds + final) | ≈68 KB, 7 keys |

A participant normally plays once: ≈68 KB of 5 MiB (≈1.3 %) and 7 of 2000 keys. A full chat history (max 200 messages, ≈120 bytes each) adds up to ≈24 KB per round, ≈210 KB per run in the worst case. A **test identity** that plays many runs reaches the 5 MiB limit after roughly 25–75 runs; switch the Authentication profile (or clear the browser's site data) for long test campaigns. Schema 1 keys of the same identity count toward the same limits.

## 6. Export and analysis

**Fetching (privileged, not automated here).** Reading every player's data needs a Unity service account with the `cloud_save.data.read` (and, to list players, `cloud_save.entities.list`) scopes — role *Cloud Save Viewer*. Endpoints (Cloud Save Admin API):
- list players with data: `GET https://services.api.unity.com/cloud-save/v1/data/projects/<projectId>/environments/<environmentId>/players` (`start`, `limit` ≤ 100);
- one player's items: `GET .../players/<playerId>/items` (all keys; pages of 20 keys; pass the last key as `after`). A key prefix can no longer select one run — the run ID sits in the middle of the readable keys — and `?prefix=CutAChoose_` would also return schema 1 keys; fetch all keys and let the exporter classify them.

Create the service account in the Unity dashboard, keep its key in a password manager or environment variables, and never commit it. The historical exporter `UnityCloudDataScraper.cs` / `.py` (removed 2026-11-14) embedded credentials that remain in the public Git history (PROJECT_CONTEXT §11); never reuse them. Use the `production` environment ID for research data and `development` only for tests. This step was **not** validated in this batch (no service account was used). *Still unvalidated at the 2026-11-13 release-readiness check:* the join step was re-run on fresh read-backs of two known test players (PROJECT_CONTEXT §17 "Release-readiness validation"), but listing and fetching all participants needs the new read-only service account first; the repository is public, so the old keys from the removed scraper files must be revoked, never reused.

**Joining (validated).** Save each player's merged `results` as `<playerId>.json`, then:

```bash
python tools/research_export/cc_export.py out_dir exports/*.json
```

Outputs (standard library only, no network, no credentials; personal fields `Name`, `Email`, `PhoneNumber`, `ID` only with `--include-pii`):
- `experiments.csv` — one row per run: roles present, distinct player IDs, `Complete`, same payment index on both sides, per-round cross-checks (same condition, identical cell counts, mirrored region values, choices cover regions 0–3), issues.
- `players.csv` — one row per run and role: rounds present/missing, final present, `WinRandIndex`, payment round result, `Winnings` and a formula check.
- `rounds.csv` — one row per round record (identity, condition, cut values, region values both ways, cells, choices, `SumOfMyPart` check, see-other count, number of chat messages, `isAgreed`).
- `legacy_keys.csv` — schema 1 keys found (not parsed; no run ID is invented for them).
- `unknown_keys.csv` — any key that matches no known format, or a run-scoped key whose value is not a JSON object (never dropped silently).

Key styles read: readable `CutAChoose_<round>_<ScenarioType>_<runId>_P<role>` / `PlayerData_<runId>_P<role>`, earlier `CC_<runId>_P<role>_R<round>` / `CC_<runId>_P<role>_final`, schema 1 fixed keys. Records are grouped by (run, role, round) whatever the style. Added checks: the condition in a readable key must equal the record's `ScenarioType`; two records for one (run, role, round), or two final records for one (run, role), are reported as duplicates; round indices outside 0–5 and one role's records coming from several players are reported. Added columns (existing columns unchanged): `rounds.csv` `Key`, `KeyFormat`, `KeyScenarioCheck`, `Duplicate`; `players.csv` `FinalKey`; `experiments.csv` `KeyFormats`. Tests: `python tools/research_export/test_cc_export.py` (synthetic records only).

How to: **identify one experiment** — one `RunId` row in `experiments.csv`; **find both players** — `players.csv` rows with that `RunId` (`PlayerRole` 1 and 2, `OwnerPlayerId`); **locate the six rounds** — `rounds.csv` rows `RunId`, `PlayerRole`, `ScenarioNum` 0–5; **chat / info data** — `ChatHistory` and `CountPlayerSeeOther` in the round JSON (counts in `rounds.csv`); **reward** — `players.csv` `WinRandIndex`, `Winnings`; **two experiments** — different `RunId` (the prefix is the UTC creation time); **incomplete experiment** — `Complete = False` with the reason in `Issues` (missing role, missing rounds, missing final record).

**Reward list (2026-12, `feature/final-readiness`).** After `cc_export.py`:

```bash
python tools/research_export/reward_list.py out_dir reward_out [--test-pattern REGEX] [--include-pii]
```

- `reward_list.csv` — `surveyID,userID,winnings`, one row per **clean** final record only (both IDs valid, final record present, winnings numeric and `WinningsCheck` ok, complete run, no duplicate, not a test record). `winnings` is copied exactly as stored in the final record (no rounding, no currency conversion); the end screen shows the same value with one decimal (`DisplayedAmount` in the review file).
- `reward_review.csv` — every final/player row with `Status` (`OK` / `REVIEW`), the IDs, `winnings`, `DisplayedAmount`, `Username` (lobby name; the PII column `Name` only with `--include-pii`), `RunId`, `PlayerRole`, `WinRandIndex`, `PaymentRound`, `PaymentRoundResult`, `WinningsCheck`, `RoundsMissing`, `FinalKey`, `Issues`. Flags: missing final record; missing or non-numeric winnings; placeholder or empty IDs; test record (`--test-pattern`, default `(?i)test|^SYN_|^QA` on IDs, run and name); the same (`surveyID`,`userID`) more than once (all copies flagged, none chosen); `WinningsCheck` mismatch; incomplete run; run-level issues for that role.
- Nothing is resolved automatically: every `REVIEW` row needs a human decision before payment. Tests: `python tools/research_export/test_reward_list.py` (synthetic records only).

**Production export prerequisites (not done here).** A read-only service account (*Cloud Save Viewer*, §6 "Fetching") created by the owner in the Unity dashboard, its key kept outside the repository; the `production` environment ID; one `<playerId>.json` per player fetched with it; then `cc_export.py` and `reward_list.py` on a local, access-controlled machine. No real participant data was read or exported while building this tool.

## 7. Test-mode read-back (validation helper)

Editor and Development builds only (compiled out of Release): `DatabaseManager.TestReadBackAsync(filter)` reads **the signed-in player's own** data back from Cloud Save — every key with its modification time and the full values of the keys that **contain** the filter (since 2026-11-13 a substring, e.g. the run ID, because the run ID sits in the middle of the readable keys). In WebGL call `unityInstance.SendMessage("DatabaseManager", "TestReadBackRecords", "<runId>")`; it logs `READBACK-PART <id> <i>/<n> <text>` lines (WebGL truncates a log line at 8191 characters); joining the parts gives the read-back document, which `cc_export.py` accepts directly. Read-only; it logs no tokens (the anonymous player ID is not a credential).

## 8. Limitations

- Nothing is stored locally: closing or reloading the tab before a save reaches the service loses that record (pending or failed). The end screen reports it only while the page is open.
- A round that is never finished with Next (Home, disconnect) is not saved (unchanged).
- A client hidden in a background tab stops (WebGL), so its saves are delayed until it is shown again.
- The Save button can be pressed again after a failure without limit; each press runs at most 3 attempts per unconfirmed record.
- Chat messages that arrive after a player pressed Next are not in that player's record (owner decision: not a priority).
- `RunIdShared = false` runs (room without the property) cannot be linked by ID.
- Survey return (Release only; suppressed in test mode): after a confirmed save the button opens `https://www.panel4all.co.il/survey_runtime/external_survey_status.php?surveyID=<id>&userID=<id>&status=finish` (URL-encoded, no winnings parameter). Without valid IDs the button is hidden and the end screen asks the participant to contact the research team. The live endpoint was never called during development.
- *(2026-12-16)* The bridge matches the parameter names `surveyID` / `userID` case-insensitively. A client that receives no IDs stores `defaultSurveyID` / `defaultUserID` in all its records (flagged by the export) and never borrows the partner's; verified in a two-client run (PROJECT_CONTEXT, "Participant survey identity").
- *(2026-12-16, follow-up)* If a client's IDs only reach its page after some rounds were saved (or only before the end screen), the final `PlayerData_<runId>_P<role>` record and the redirect carry the IDs, but the round records already written keep the placeholders; the final record of the same run and role is the key to join them. A read that contradicts the IDs a client already holds is ignored, so a participant's records never mix two ID pairs. See PROJECT_CONTEXT, "Survey identity follow-up".
- On itch.io the IDs reach the game only through the page's referrer (the game iframe URL carries no query): this works in browsers that honour itch's `no-referrer-when-downgrade` policy; a browser that trims cross-site referrers loses them (record → manual review). See PROJECT_CONTEXT §17 "Final readiness batch".
- *(2026-12-17)* **Regular-play visitors.** A client whose survey identifiers are missing can choose "המשך למשחק רגיל" at entry (`IdentityEntryGate`, PROJECT_CONTEXT §17). It plays the same complete game; its records are written exactly as before with the placeholders `defaultSurveyID` / `defaultUserID` (no new field, key or schema change), the identifiers are frozen for the session (a page that gains IDs later is ignored), and there is no survey return. In the export these rows stay `missing or placeholder survey identifiers` (REVIEW) and never enter `reward_list.csv`. A valid half-pair (one ID received) is kept as received next to one placeholder and is flagged the same way.
