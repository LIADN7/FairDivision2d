# Load and matchmaking tests (test pools only)

Checks that many participants can enter at once, are paired correctly, finish six rounds and leave one complete set of
records each. It uses the project's **existing** Photon application and the UGS environment **`development`**.
Run it only when nobody else needs the Photon capacity: a separate AppVersion separates the matchmaking, **not** the
200 concurrent users of the subscription.

## What is real and what is simulated

| | Lightweight clients (`loadtest`, .NET) | Real game clients (`GameClient/`) |
|---|---|---|
| Photon connections, rooms, matchmaking | real; runs the game's own `Assets/Script/Matchmaking/MatchmakingFlow.cs` (linked, not copied) | real; the unmodified game |
| Six rounds, conditions, chat, scenes | **simulated** messages of realistic number and size | real game code, headless Windows Development build |
| Cloud Save | real writes, record size and keys like the game's | real, through the game's `DatabaseManager` |
| Read-back and comparison | all records, compared with what was sent | all records, checked against the schedule and the partner's record |
| Practical size | up to 200 (hard limit) | about 20-40 on one PC (about 220 MB each) |

Neither one is a browser. WebGL behaviour (hidden tabs, URL parameters, the survey return) is covered by
[`tools/webgl_test/two_client_e2e`](../webgl_test/two_client_e2e/README.md).

## Safety

- Photon AppVersion is always `uxload..._2.42` (or the Development builds' `uxtest_2.42` with `--pool game`), never `_2.42`.
- Cloud Save environment is always `development`. There is no switch for production, and at most 200 clients are accepted.
- A stage stops when Photon reports that the connection limit is reached. 429 answers wait for `Retry-After`.
- App ID and project ID are read from the project while running and are never printed.
- `--state` / output folders hold anonymous test tokens and records: they must be outside the repository (enforced).
- `LoadTestAutopilot.cs` is not part of the game. It is copied into a temporary checkout for the build and has an `#error`
  that stops any build other than Editor / Development. The runner refuses a client without the test-mode literals.

## Lightweight clients

Needs the .NET 10 SDK. Run from the project folder; `LOADTEST_OUT` is where the build output goes (outside the repository).

```powershell
$env:LOADTEST_OUT = "$env:TEMP\fd_loadtest"
dotnet build tools/load_test/LoadTest.csproj -c Release
$t = (Get-ChildItem $env:LOADTEST_OUT -Recurse -Filter loadtest.exe | Where-Object FullName -like '*\bin\*')[0].FullName
& $t check                                                          # offline checks of the safety rules
& $t functional                                                     # cases A-K, M, R and S (L is a browser case), about 80 s
& $t identities --state "$env:TEMP\fd_state" --count 200            # anonymous test players; tokens last one hour
& $t stage --clients 20 --arrival burst --save --state "$env:TEMP\fd_state"
& $t readback --state "$env:TEMP\fd_state" --run <run name>          # after an hour, run identities again first
```

Arrival patterns: `gradual`, `burst` (all at once), `waves`. Increase in steps (2, 10, 20, 50, 100, 150, 200) and stop after an
unexplained failure. Use `gradual` at 200: during a burst the server briefly counts a client twice while it changes servers.
Unity Authentication accepts about 600 sign-ins per hour from one IP address, so reuse the identities.

## Real game clients

```powershell
git worktree add --detach C:\temp\fd_client HEAD
python -B tools/load_test/GameClient/build_game_client.py C:/temp/fd_client "<path to Unity.exe>"
python -B tools/load_test/GameClient/run_game_clients.py C:/temp/fd_client/Builds/uxtest_loadclient/FairDivisionLoadClient.exe C:/temp/fd_out 10 --spread 4
git worktree remove --force C:\temp\fd_client
```

`--quit 1:CutScene` lets client 1 leave in that scene; the runner then expects that its partner does not complete the game.

## Results

Results of the runs on 2026-12-31: [docs/SCALABILITY_REPORT.md](../../docs/SCALABILITY_REPORT.md).
