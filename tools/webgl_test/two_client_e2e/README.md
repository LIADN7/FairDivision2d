# Two-client WebGL end-to-end driver (test mode only)

Helpers used for the participant-identity validation (PROJECT_CONTEXT section 17, "Participant survey identity").
They drive two independent headless Chromium browsers (own context = own storage = own Unity anonymous identity)
through lobby, practice, six rounds, the end screen and a Cloud Save read-back against a **Development (test-mode)**
build that was verified and is served ONLY by `tools/webgl_test/serve_test_build.py` (PROJECT_CONTEXT 13.2). They
click at fixed pixel positions of the 960x600 page (as in its screenshots) and read pixel colours of the screenshots, so a UI layout
change needs the constants in `auto.py` / `session.py` adjusted. Nothing here talks to any service by itself.

- `lib.py` - `Client` (one browser; real mouse events with the hover-then-press timing Unity needs).
- `auto.py` - state detection (Next / prompt / waiting / Submit from pixels) and round helpers.
- `session.py` - `join_match` (automatic matchmaking), `press_start` / `press_cancel` / `press_again` / `press_exit`, `practice`, `real_rounds`, `finish`, `readback` (reads records back through the test-only
  `DatabaseManager.TestReadBackRecords`, which exists only in Development builds).
- `full_game.py <label> [--same-browser] [--wait-first] [--amount]` - one complete game with one command: entry, practice, six rounds,
  saving, read-back of both players' records and the local redirect probe; prints a JSON result.
- `driver.py` - keeps the browsers alive and runs snippets dropped as `cmd_<n>.py` (writes `out_<n>.txt`).
- `embed_server.py <port> [policy]` - local stand-in for an itch.io host: embeds the game in a cross-origin iframe
  without forwarding the query; the Referrer-Policy decides whether the game can read the IDs.

- `probe_server.py <port> <log>` - local redirect probe (127.0.0.1 only). `Client(..., probe="http://127.0.0.1:<port>/probe")`
  makes the Development build's end-screen button call `Application.OpenURL` towards it instead of the survey panel
  (`Config.RedirectProbeActive`, compiled out of Release); `block_popups=True` keeps Chromium's pop-up blocker ON.
- `session.ident(c)` / `session.set_ids(c, query)` - read the game's value-free `IDENTITY:` lines; change the query of the
  page the game reads (IDs appearing / vanishing / conflicting after startup).

Requirements: `pip install playwright pillow`; set `CHROME` to a Chromium executable (or run `playwright install chromium`).
Outputs go to `$E2E_OUT` (default `./out`, not committed).
