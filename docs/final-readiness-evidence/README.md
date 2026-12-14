# Final readiness batch — evidence (2026-12-14, `feature/final-readiness`)

All captures are **test mode** (Editor Play Mode or the WebGL Development build `uxtest_fr1` served by `tools/webgl_test/serve_test_build.py`); the red badge marks them. No production service was used. "Before" images for comparison: [help-tooltip-evidence/01](../help-tooltip-evidence/01_help_page_960x600.jpg), [02](../help-tooltip-evidence/02_help_page_1920x1080.jpg) (old Help), [game-feel-evidence/12–14, 18](../game-feel-evidence/README.md) (old tutorial cards and practice result).

| # | File | What it shows |
|---|---|---|
| 01–04 | `help_real_{960,1280,1600,1920}` | Real-game Help (CutScene), Editor Play Mode at the four resolutions. The connection notice (Editor alone, no room) was hidden for the capture — test-only, in Play Mode, nothing saved |
| 05–08 | `help_practice_*` | Practice Help (CutSceneAITutorial) at the four resolutions, opened from the "?" after the tutorial unlocked |
| 09–10 | `tut_step0a_*` | New first card Step 0a (objective, values, county %), gameplay locked |
| 11 | `tut_step0_960` | Step 0: original four sentences + value caption + cut picture |
| 12–14 | `tut_step1_P1_960`, `tut_step1_P2_*` | Step 1, both role versions with the role-specific 1-2-1 picture; the region buttons stay visible |
| 15–16 | `practice_result_960`, `real_result_960` | Result plate in Hebrew ("סך הכול קיבלתם") with caption, practice and real round |
| 17–20 | `webgl_room`, `webgl_step0`, `webgl_step1_P1`, `webgl_practice_result` | Same tutorial in the WebGL build at 960×600 (Player 1, real mouse input) |
| 21 | `webgl_help_real` | Real-game Help in WebGL, 960×600 |
| 22–24 | `webgl_r3_opponent`, `webgl_r5_chat`, `webgl_r6_result` | Two-client run: Info round opponent view, chat delivered Editor → WebGL, round 6 result |
| 25 | `webgl_finish` | End screen after Finish: confirmed save, return button disabled in test mode |
| 26 | `endgame_missing_ids_960` | End screen without valid survey IDs (simulated in the Editor): return button hidden, contact-the-research-team line |

Run summary (run `20261214-203936-f9c183`, room `Room_1`, pool `uxtest_2.42`, Cloud Save `development`): see PROJECT_CONTEXT §17 "Final readiness batch".

**Updated 2026-12-14 after the owner's visual review** (example badges `לדוגמה` / `דוגמה לתוצאה`, shorter tutorial texts): 01, 04–15 were recaptured in the Editor (test mode). 02–03 (real-game Help at 1280/1600) and the WebGL images 17–26 show the state before these adjustments. The real-game Help layout is the same as in the practice scene (05–08).
