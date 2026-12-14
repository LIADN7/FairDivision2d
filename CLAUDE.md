# CLAUDE.md

Unity 6 (6000.2.10f1) + Photon PUN 2 research game for two-player fair division (Symmetric Cut and Choose).

## Read first

- **[docs/PROJECT_CONTEXT.md §17 — Current Status and Handoff](docs/PROJECT_CONTEXT.md#17-current-status-and-handoff)** — current branch, finished UX batches, known issues, next batch.
- **[docs/PROJECT_CONTEXT.md](docs/PROJECT_CONTEXT.md)** — project overview, experiment conditions and schedule, data schema, environment, Unity Editor access, **test mode** (§13.2) and **release checklist** (§13.3). Read it before planning any change.
- **[docs/CUT_AND_CHOOSE_REFERENCE.md](docs/CUT_AND_CHOOSE_REFERENCE.md)** — algorithm implementation, state machines, synchronization, dependency map, high-risk coupling points and research invariants. Read it before touching gameplay, UI flow, networking or data code.
- **[docs/RESEARCH_DATA.md](docs/RESEARCH_DATA.md)** — Cloud Save layout (legacy schema 1 vs run-scoped schema 2), save lifecycle and completion gate, limits, export helper. Read it before touching persistence or the end screen.

## Development priorities

- **Primary objective: improve the player's UX/UI** — clarity, instructions, feedback, readability — with minimal risk to gameplay and research results.
- **Preserve research behavior and results.** Never change selection rules, valuations, experimental conditions, synchronization, data logging or reward calculations without explicit research-owner approval.
- **Prefer minimal, isolated changes** to existing scenes and scripts. Avoid general refactoring or architecture redesign; refactor only when strictly required by an approved feature or bug fix, and say so in the plan.
- **Every implementation includes regression verification** appropriate to its risk (e.g. both clients show the same regions, the 1-2-1 order, identical percentages and saved values before/after), and the plan states how it will be checked.
- **UI/UX batch workflow (mandatory, owner decision 2026-12-14):**
  1. Implement the approved changes.
  2. Run only the essential checks: compilation, scene references, research-data diff (valuations, rules, records unchanged), test-mode safety, and a short smoke test.
  3. Present the result for human visual review (Editor screenshots of the changed screens).
  4. **Stop and wait for explicit owner approval** of the visual direction.
  5. Address the visual feedback.
  6. Only after visual approval, run the comprehensive validation (WebGL Development build, two-client run, saves, export) as the batch requires.
  7. Request final approval before merging.
  - No expensive builds or full end-to-end runs before the visual direction is approved.
  - For minor presentation corrections after comprehensive testing, run focused regression checks proportional to the actual change (compile, references, changed panels, research-data diff, short smoke test), not the whole suite again.
- **Branch model:** `dev` is the shared integration branch; start each new UX batch on a feature branch from `dev`. `main` is strictly human-controlled.

## Working rules

- **Preserve research logic.** Do not change anything listed in *Research invariants* (CUT_AND_CHOOSE_REFERENCE §14) — rules, valuations, round schedule, information/chat conditions, payment, data schema, participant-facing texts — without explicit approval from the research owners, even during UX work. If code and the stated rules disagree, report the discrepancy and ask; do not silently resolve it.
- **Inspect real assets before editing.** Behavior is split between C# and serialized scenes/prefabs (button wiring, cell valuations, inspector values). Check the relevant `.unity` / `.prefab` data, not only scripts. Never edit `.meta` files or GUIDs by hand.
- **Mirror shared logic.** The practice scene uses forked copies of the core classes (`Assets/Script/AITutorial/*`); rule changes usually need to be applied to both.
- **Ask before significant architecture changes** (refactors across classes, new packages, changes to `Packages/` or `ProjectSettings/`, networking or persistence changes).
- **Git:** never push to or merge into `main`, and never force-push shared branches (`dev`, `main`). Check the current branch before working and preserve uncommitted work.
- **Secrets:** never print, copy or commit credentials, API keys, Photon App IDs or Cloud service keys (some already exist in the repo and are treated as exposed — see PROJECT_CONTEXT §11).
- Do not start Play Mode, builds or external services (Photon, Unity Cloud, survey redirect) unless asked. When runtime testing is approved, test only in **test mode** (Editor or Development build: separate Photon pool, `development` Unity Services, TEST MODE badge) and never against production; do not change the isolation code without approval.
- **Test builds:** build and serve WebGL Development (test-mode) players only with the procedure in PROJECT_CONTEXT §13.2 "Safe Development (test) build" (`--options` must include `Development`; `DevelopmentBuildGuard` refuses mismatches; run `tools/webgl_test/serve_test_build.py … --check-only`, then `--mode offline`, before any online test). Never connect a build whose checks failed.
- **Release safety:** participant builds use the Release profile with Development Build OFF and no TEST MODE badge (PROJECT_CONTEXT §13.3). Never publish a Development/test build to participants.
- **Agents may commit and push feature branches. Agents may merge a feature branch into `dev` only after explicit owner approval of that batch and successful batch checks (merge commit, no rebase/squash of shared history). Agents never merge into `main`;** a full regression run and Release validation (PROJECT_CONTEXT §13.3) are required before any human-led `main` integration.
