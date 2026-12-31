# Participant Text Inventory and Microcopy Proposals (Game-feel Stage 3)

> Status 2026-11-12, branch `feat/game-feel-visual-polish`. Inventory of the participant-facing texts in the lobby, gameplay and waiting states, tutorial, Help, result presentation and `EndGameFlow`, with a research classification. **No participant-facing string was changed in Stage 3 or Stage 4** (exact list of changed strings: *none*). Stage 3 changed presentation only (grouping, hierarchy, typography). Every wording idea below is a **proposal that needs research-owner approval**.
>
> How the list was produced: every `m_text` / `m_Text` in `MainScene`, `CutSceneAITutorial`, `CutScene`, `EndGameFlow` and `Assets/Objects/SessionDialogs.prefab`, plus every Hebrew string literal in `Assets/Script` (178 entries; script `inv.py` in the session scratchpad). The same extraction after the batch gives the same 178 strings; the only diff is mechanical — the C# literal `"\nסבב "` in `EndGamePlayerDataManager` became `"\n" + "סבב …"`, and the displayed sentences are byte-identical.

## Classification key

| Class | Meaning | Rule in this batch |
|---|---|---|
| **A** | Research-critical instruction (50 % guarantee, valuation subjectivity, information/chat conditions, payment and finishing) | Unchanged, verbatim |
| **B** | Gameplay rule or required explanation (cut, 1-2-1 selection, allocation and result display) | Unchanged |
| **C** | Operational status / message (waiting, connecting, errors, dialogs) | Change only if clearly equivalent and shorter |
| **D** | Decorative or repeated UI text (headings, labels) | Change only if unambiguous |

## Inventory by screen

### Lobby (`MainScene`, `Launcher.cs`) — English, legacy `Text`

| Text | Source | Class |
|---|---|---|
| `Fair Division Game` | scene `LobbyTitle` | D |
| *(replaced 2026-12-31, see "Automatic matchmaking")* `1. Enter your name.` / `2. Choose a room.` / `3. You will play with the other player who chooses the same room.` | scene `LobbyInstructions` | C (pairing procedure) |
| `Enter Your Name...` | `NameField` placeholder | C |
| `Room N  (k/2 players)` | `Launcher.Start`, `OnRoomListUpdate` | C |
| `Connecting to the game server...` / `Loading the lobby...` / `Joining the room...` | `Launcher` | C |
| `This room is full or unavailable.` / `Please choose another room.` | `Launcher.OnJoinRoomFailed` | C (error) |
| `השחקן השני יצא מהמשחק.` / `לא ניתן להמשיך במשחק הנוכחי.` / `חזרה למסך הראשי` | `GameSessionDialogs` (lobby partner-exit notice, Batch 6) | C |

### Gameplay and waiting (`CutScene`; practice fork uses "המחשב" for "השחקן השני")

| Text | Source | Class |
|---|---|---|
| `אנא חלקו את המפה לשני חלקים (אם תחלקו לשני חלקים שווים, מובטח שתקבלו לפחות 50%)` + `אפשר לשרטט מחדש עד שתלחצו על אישור החלוקה.` | `Player` note | **A** (50 % guarantee) |
| `המפה מחולקת ל־50%` + `(אם תרצו, תוכלו לשנות את החלוקה או לבחור שלא לחלק באופן שווה)` | `Player` | **A** |
| `שרטטו קו על המפה` / `לחצו על אישור החלוקה` | `UpdatePhaseInstruction` | B |
| `בחרו חלק אחד` / `בחרו שני חלקים` / `בחרו חלק נוסף` | `UpdatePhaseInstruction` | B (1-2-1) |
| `שחקן 1 בחר חלק אחד.` `תורכם לבחור שני חלקים.` / `שחקן 2 בחר חלק אחד.` `המתינו לבחירת השחקן השני.` | `Player` | B |
| `חלק N - צבע`, `שווה לכם: `, `שווה לשחקן השני: `, `נבחר על ידכם`, `נבחר על ידי שחקן N`, `קיבלתם את החלק האחרון שנשאר`, `החלק שנשאר - שלכם` / `- לשחקן 1` | `Player` region labels | B |
| `הצד האדום` / `הצד הירוק`, `שרטטו קו כדי לראות את השווי` | `Player` readouts | B / C |
| `האחוזים מציינים את שווי השטח עבורכם - לא את גודלו.` `ייתכן שעבור השחקן השני הערך שונה.` | scene value caption | **A** (subjective valuations) |
| `שווי המשבצת עבורכם` / `שווי המשבצת עבור השחקן השני`, `נמוך` `בינוני` `גבוה` | `Manager` legend | B |
| `מוצגים הערכים שלכם` / `מוצגים הערכים של השחקן השני`, `הצגת מפת החום של השחקן השני` | `Manager`, scene | **A** (Info condition) |
| `הקו השחור: החיתוך שלכם` / `הקו הלבן: החיתוך של השחקן השני` | `Player` | B |
| `קיבלתם:` + breakdown, `You get total: x%` (English legacy) | `Player`, `Manager` | B |
| `צ'אט עם השחקן השני`, `אפשר לשוחח עם השחקן השני.`, `סמנו אם הגעתם להסכמה בצ'אט.` | scene `ChatLayer` | **A** (Chat condition, saved `isAgreed`) |
| `כתבו הודעה כאן...`, `שליחה`, `אני`, `השחקן השני` | scene, `Player`, `RtlChatInputWebGL` | C |
| `ממתינים לחיתוך של השחקן השני`, `ממתינים לבחירת השחקן השני`, `ממתינים לשחקן השני`, `עוברים לסבב הבא`, `עוברים לסיום המשחק` | `Player` waiting overlay | C |
| `ממתינים להתחברות השחקן השני!` | `Player` note (cut while alone in the room) | C |
| `השחקן השני ממשיך במשחק...` | `Player.GameOverClicked` note | C |
| `אישור החלוקה`, `המשך`, `יציאה` | buttons | C / D |
| `Player name and ID` / `This is round number N` (English legacy) | `Player` | D |
| Help page (`הוראות המשחק`, bulleted rules incl. 1-2-1 and the 50 % sentences, `חזרה למשחק`) | scene Help panel | **A** |
| `לצאת מהמשחק?`, `ההתקדמות בסבב הנוכחי לא תישמר.`, `ביטול`, `יציאה` | `SessionDialogs` exit dialog | C |
| `החיבור לשחקן השני נותק.`, `החיבור לשרת המשחק נותק.`, `לא ניתן להמשיך בסבב הנוכחי.`, `לא ניתן להמשיך במשחק.` | `SessionDialogs` connection notice | C |

### Tutorial (`CutSceneAITutorial`)

| Text | Source | Class |
|---|---|---|
| Step 0: `גררו קו ישר אחד שמחלק את המפה לאדום וירוק.` / `חלוקה 50/50 לפי הערכים שלכם מבטיחה לכם לפחות 50%.` / `המטרה: לקבל חלקים ששווים לכם כמה שיותר.` / `בסיום לחצו על אישור החלוקה.` (as displayed; the scene stores the numbers digit-reversed, `05/05` and `%05`, for TMP's right-to-left mode) | `Step0_GameIntro` | **A** |
| Step 1 P1 / P2: `המפה מחולקת כעת ל-4 חלקים.` + 1-2-1 sentence with "המחשב" | `Step1_CutIntroP1` / `P2` | B |
| `בסיום הבחירה יוצג סך החלק שלכם באחוזים, לפי הערכים שלכם.` | `Step2_EndGame` (exists, **not wired**) | B |
| `סבב תרגול` | round label, card heading | D |
| Practice Help page (`* בסבב התרגול אתם משחקים מול המחשב. הסבב אינו נכלל בחישוב התשלום.` …) | scene | **A** |

### EndGameFlow

| Text | Source | Class |
|---|---|---|
| `המשימה הושלמה!` / `תודה על השתתפותכם!` / `לחצו על "שלח" כדי לסיים את המשחק` / `ולקבל את התגמול שלכם.` — *release-readiness batch (2026-11-13, owner-approved neutral wording): the provider name was removed from the last line, which was `ולקבל את התגמול שלכם ב-Panel4All` (stored as `…ב-llA4lenaP` for TMP's right-to-left mode); the first three lines are verbatim.* An inactive legacy English object of the same name (`Explation`, never shown) still mentions Panel4All | scene `Explation` | **A** (finish and payment) |
| `התגמול שלכם` | scene | D |
| `X.XX ₪` (display rounding, unrounded value stored) | `EndGamePlayerDataManager.SetWinnings` | B (payment display) |
| `התגמול חושב לפי סבב אחד שנבחר באקראי.` | `SetWinnings` | **A** |
| `סבב N נבחר לחישוב התגמול.` | `SetWinnings` | **A** |
| `שלח` | Finish button (named in the instruction above) | **A**-adjacent |
| `יציאה` | Home button | C |
| `Enter Your Name...` | `NameField` placeholder | C |

## What Stage 3 changed (presentation only, no string change)

| Screen | Change |
|---|---|
| Lobby | Same English strings, regrouped: title and accent above one card; steps on the left, name field and rooms on the right; the room-full message gets a coral plate that appears only while Launcher has written it. |
| EndGameFlow | The instruction keeps its four lines verbatim and gains a check badge. The amount sits in a teal hero card. **The round sentence (`סבב N נבחר לחישוב התגמול.`) moves out of the explanation block into its own highlighted chip directly under the amount; the explanation (`התגמול חושב לפי סבב אחד שנבחר באקראי.`) follows below it.** The two sentences are unchanged, but they now display in the opposite order (round first). The chip is shown under the same condition as before (`RandArrays` holds the drawn index). |
| Dialogs | Same strings; Rubik typography, the safe choice ("ביטול") is the teal primary button, "יציאה" is secondary. |

## Approved changes, 2026-11-27 (`feat/ux-help-tooltip-batch`)

Research-supervisor approved (50 % tooltip) and owner-approved (labels, Help visuals, no auto-open). The rows above describe the earlier state; these strings replace or extend them.

| Text | Where | Class | Change |
|---|---|---|---|
| `אנא חלקו את המפה לשני חלקים.` + `אפשר לשרטט מחדש עד שתלחצו על אישור החלוקה.` | `Player` / `PlayerAITutorial` start note | **A** | Guarantee clause `(אם תחלקו לשני חלקים שווים, מובטח שתקבלו לפחות 50%)` removed |
| `המפה מחולקת ל־50%` + `(אם תרצו, …)` | `statusChange` (both copies) | **A** | Removed (no note at an exact 50 % split) |
| Title `מידע על החלוקה`; body `אם תחלקו את המפה לשני חלקים שערכם עבורכם 50% כל אחד, תוכלו להבטיח לעצמכם לפחות 50% באמצעות בחירה מתאימה. בחלוקה אחרת תוכלו לקבל יותר מ־50%, אבל גם פחות.` | New tooltip `CutStatusPlate/CutInfoIcon/CutInfoTooltip` (`TitleRTL` / `BodyRTL`, both scenes; the body is stored digit-reversed, `%05`, for TMP right-to-left) | **A** | New; hover (or tap) only, own cut phase only. *2026-11-28:* the title `למה כדאי לחלק 50/50?` was replaced by the neutral `מידע על החלוקה`, so the heading does not recommend an exact 50/50 cut and participants stay free to aim higher at a risk; body unchanged |
| `הצג את ערכי השחקן השני` / `חזרה לערכים שלי` | `SeeOtherPlayerBT/TextRTL` via `Manager.UpdateValueOwnerLabel` (CutScene) | **A** (Info condition) | Replace `הצגת מפת החום של השחקן השני`; the label now names the next action in each view |
| `שווי המשבצת עבורכם`, `נמוך` `בינוני` `גבוה` | Help page legend (copy of the map legend) | B | Replace the English `Low` / `High` on the Help page |
| Help page bullets, practice Step 0 | — | **A** | Unchanged (incl. their 50 % sentences) |

## Final readiness batch, 2026-12 (`feature/final-readiness`) — owner review pending

Requested by the owner's Final Readiness brief (Help redesign, values intro card, tutorial visuals, Hebrew result). **Every existing Help bullet (B1–B8) and every existing tutorial sentence is kept verbatim** — the builder reads the bullets from each scene's own Help text and fails if there are not exactly eight; the 50 % guarantee and unequal-cut sentences are among them. Sentences marked *new* are additions for the owner to approve before `dev`.

| Text (logical order) | Where | Class | Change |
|---|---|---|---|
| Headings `מטרת המשחק`, `ערכי המפה`, `חיתוך המפה`, `בחירת חלקים`, `תוצאת הסבב` | Help sections 1–5 (both scenes) | D | *new* |
| `המטרה היא לקבל חלקים מהמפה ששווים לכם כמה שיותר – לפי הערכים האישיים שלכם, ולא בהכרח את השטח הגדול ביותר.` | Help §1, after B1 (real) / after `בסבב התרגול אתם משחקים מול המחשב.` (practice); B8 follows | B | *new* |
| `כל משבצת במפה מייצגת כמה אתם רוצים לקבל את החלק הזה של המפה.` | Help §2, before B5 | B | *new* |
| `האחוז שליד שם כל מחוז הוא החלק של המחוז מתוך השווי הכולל של המפה עבורכם.` | Help §2 after B5; tutorial Step 0a | B | *new* |
| `אפשר לשרטט מחדש עד שתלחצו על אישור החלוקה.` | Help §3, after B2 | B | existing start-note sentence, reused |
| `האחוזים מציינים את שווי השטח עבורכם - לא את גודלו.` | Help §3 (before B6, B7); tutorial Step 0 (last line) | B | existing value-caption sentence, reused |
| `האחוז שמוצג על כל חלק הוא השווי שלו עבורכם.` | Help §4 after B3, B4; tutorial Step 1 P1/P2 (last line) | B | *new* |
| `בסוף הסבב מוצג סך הכול שקיבלתם: השווי של החלקים שלכם עבורכם, באחוזים מתוך השווי של כל המפה.` | Help §5 | B | *new* |
| `סבב התרגול אינו נכלל בחישוב התשלום.` | Help §5 (practice) | **A** | split out of the practice B1 `… הסבב אינו נכלל בחישוב התשלום.`; `הסבב` → `סבב התרגול` so the sentence stands alone in its section — **owner check** |
| Illustration labels: `שחקן 1 / שחקן 2` + `בוחר חלק אחד`, `בוחר שני חלקים`, `מקבל את החלק שנשאר`; region chips `אדום ירוק צהוב כחול`; samples `כחול: 29.7%`, `צהוב: 22.7%`, `סך הכול קיבלתם: 52.4%`, `Tyrone = 7.19%`; legend `שווי המשבצת עבורכם` / `נמוך בינוני גבוה` (existing legend) | Help §2–§5 pictures | D | *new* (example numbers, not real values) |
| Step 0a card: `המטרה: לקבל חלקים מהמפה ששווים לכם כמה שיותר – לפי הערכים האישיים שלכם, ולא בהכרח את השטח הגדול ביותר.` / `כל משבצת מייצגת כמה אתם רוצים לקבל את החלק הזה של המפה: ככל שמשבצת בהירה יותר, היא שווה לכם יותר.` / `האחוז שליד שם כל מחוז הוא החלק של המחוז מתוך השווי הכולל של המפה עבורכם.` | `TutorialStep/Step0a_Values` (new first card, practice) | B | *new* |
| Step 1 pictures: P1 `אתם / המחשב / אתם` + `בוחרים חלק אחד`, `בוחר שני חלקים`, `מקבלים את החלק שנותר`; P2 `המחשב / אתם / המחשב` + `בוחר חלק אחד`, `בוחרים שני חלקים`, `מקבל את החלק שנותר` | `Step1_CutIntroP1` / `P2` illustration | D | *new* (mirrors each card's existing sentence) |
| `סך הכול קיבלתם: X%` + caption `מתוך השווי של כל המפה, לפי הערכים שלכם.` | Round result plate (`Manager.textEndGameStatusRTL`, both scenes) | B | replaces the English `You get total: X%` on screen (P6). The legacy text is still written but its object is inactive; the value and its one-decimal format are unchanged |
| `לא התקבלו פרטי הזיהוי מהסקר, ולכן לא ניתן לחזור לסקר מכאן. אנא פנו לצוות המחקר.` | `EndGamePlayerDataManager` (EndGameFlow), only when no valid survey IDs arrived | C | *new*; the return button is hidden in that case |

### Owner review adjustments (2026-12-14, same branch)

The owner approved the visual direction and asked for example labels and shorter tutorial texts. These rows replace the corresponding rows above.

| Text (logical order) | Where | Change |
|---|---|---|
| `לדוגמה` | Badge on the county-label sample (Help §2, tutorial Step 0a) | *new* — marks `Tyrone = 7.19%` as an example, not the player's value |
| `דוגמה לתוצאה` | Badge on the result sample (Help §5, both scenes) | *new* — marks the 29.7 % / 22.7 % / 52.4 % sample. The live round result is not labelled |
| `המטרה: לקבל שטחים בעלי ערך גבוה עבורכם, לא בהכרח שטחים גדולים יותר.` / `כל משבצת מייצגת כמה אתם רוצים לקבל אותה. ככל שהיא בהירה יותר, היא שווה לכם יותר.` / `האחוז ליד כל מחוז מציין את חלקו מתוך הערך הכולל של המפה עבורכם.` | Step 0a | Owner's wording, replaces the three longer sentences |
| Step 0: `גררו קו ישר אחד שמחלק את המפה לאדום וירוק.` / `חלוקה 50/50 לפי הערכים שלכם מבטיחה לכם לפחות 50%.` / `בסיום לחצו על אישור החלוקה.` / `האחוזים מציינים את שווי השטח עבורכם - לא את גודלו.` | Step 0 | The existing line `המטרה: לקבל חלקים ששווים לכם כמה שיותר.` is removed here because Step 0a states the objective just before. The 50 % sentence is verbatim; the other lines are unchanged |
| `האחוז על כל חלק הוא שוויו עבורכם.` | Step 1 P1 / P2, last line | Shorter form of `האחוז שמוצג על כל חלק הוא השווי שלו עבורכם.`. The role sentences (1-2-1) are unchanged |
| Help sentences | Help, both scenes | Unchanged (approved) |

## Identity entry check (2026-12-17, revised 2026-12-18, `feat/identity-entry-gate`) — owner-approved wording

Shown only when the survey identifiers are missing after the bounded entry recovery (never to identified survey participants). Hebrew, one single-line TMP object per sentence (right-to-left TMP reverses a whole string, so wrapped lines would scramble). Font: `segoeui SDF Hebrew` (the font of the game's other Hebrew texts) through the new prefab `Assets/Resources/IdentityGateFont.prefab`.

| Text (logical order) | Where | Note |
|---|---|---|
| `לא זוהו פרטי השתתפות` | Dialog title | |
| `הגעתם דרך סקר?` + `פתחו את המשחק מחדש מהקישור שקיבלתם כדי שההשתתפות תזוהה.` | Dialog paragraph 1 | One approved sentence pair, drawn on two lines (split after the question mark) |
| `אחרת, אפשר להמשיך לשחק כרגיל.` | Dialog paragraph 2 | |
| `המשך למשחק רגיל` | Primary button (right) | Regular play: same complete game, no survey return |
| `בדיקה חוזרת` | Secondary button (left) | Re-runs the existing identity capture |
| `עדיין לא זוהו פרטי השתתפות.` | Under the text after a failed retry | Added for consistency with the title (not part of the owner's list) |
| *(removed)* `במשחק רגיל אין שיוך לסקר ואין מעבר חזרה אליו.` | | The earlier third line; removed by the owner |

### End screen of a regular-play visitor (`EndGameFlow`, only when `Config.RegularPlayChosen`)

An identified survey participant sees every original text unchanged.

| Element | Survey participant (unchanged) | Regular-play visitor |
|---|---|---|
| Instruction (4 lines) | `המשימה הושלמה!` / `תודה על השתתפותכם!` / `לחצו על "שלח" כדי לסיים את המשחק` / `ולקבל את התגמול שלכם.` | the first three lines only (the payment line is dropped) |
| Card title | `התגמול שלכם` | `התוצאה שלכם` |
| Amount | `X ₪` | unchanged (`X ₪`) — see the open question below |
| Round chip | `סבב N נבחר לחישוב התגמול.` | `סבב N נבחר לחישוב התוצאה.` |
| Explanation | `התגמול חושב לפי סבב אחד שנבחר באקראי.` | `התוצאה חושבה לפי סבב אחד שנבחר באקראי.` |
| Status after saving | `הנתונים נשמרו בהצלחה.` + the return button | `הנתונים נשמרו בהצלחה.` + `המשחק הסתיים כמשחק רגיל, ללא שיוך לסקר וללא מעבר חזרה אליו.`, no return button |

**Open question for the owner (not changed):** the visitor still sees the number with the shekel sign (`30 ₪`), because the amount is the unchanged result value of the game's calculation. Under the neutral title it can still be read as money. Options: keep, or show it without the currency sign / with another unit. This changes only display, never the stored value, but it is a wording decision for the research owners.

## Automatic matchmaking (2026-12-31, `feat/scalable-matchmaking`) — agent wording, owner approval pending

| Text | Where |
|---|---|
| `1. Enter your name.` / `2. Press Start Game.` / `3. Another player will be found for you, and the game will start automatically.` and the button `Start Game` | Lobby (replaces the room instructions and the three room buttons) |
| `מחפשים עבורכם שחקן נוסף` / `המשחק יתחיל אוטומטית כשיימצא שחקן.` / `השאירו את החלון הזה פתוח וגלוי על המסך.` / button `ביטול` | Waiting card. The last line matters: a browser stops the game while its tab is hidden, and a waiting participant then loses the place in the queue |
| `נמצא שחקן נוסף!` / `המשחק מתחיל...` | Pairing succeeded |
| `לא נמצא כרגע שחקן נוסף` / `המשחק עדיין לא התחיל.` / `אפשר להמשיך לחפש או לצאת למסך הראשי.` / buttons `חיפוש נוסף`, `יציאה` | After three minutes |
| `לא הצלחנו להתחבר לשרת המשחק` / `המשחק עדיין לא התחיל.` / `בדקו את החיבור לאינטרנט ונסו שוב.` / buttons `ניסיון נוסף`, `יציאה` | Connection failed |
| `שרת המשחק עמוס כרגע` / `המשחק עדיין לא התחיל.` / `נסו שוב בעוד כמה דקות.` / the same buttons | Photon reports that the connection limit is reached |

End screen: with `showRewardAmount` off (the default) the card with the title `התגמול שלכם` and the amount is not shown. All other sentences are unchanged, including `סבב N נבחר לחישוב התגמול.` and `ולקבל את התגמול שלכם.`

## Deferred wording proposals (owner approval needed — not implemented)

| # | Before | Proposed | Reason |
|---|---|---|---|
| P1 | Lobby in English: `Fair Division Game`, the three steps, `Enter Your Name...`, `Connecting to the game server...`, `Loading the lobby...`, `Joining the room...`, `This room is full or unavailable. Please choose another room.`, `Room N  (k/2 players)` | `משחק חלוקה הוגנת`; `1. הקלידו את שמכם.` `2. בחרו חדר.` `3. תשחקו עם השחקן השני שבוחר באותו חדר.`; `הקלידו את שמכם...`; `מתחברים לשרת המשחק...`; `טוענים את הלובי...`; `מצטרפים לחדר...`; `החדר מלא או לא זמין.` `בחרו חדר אחר.`; `חדר N  (k/2 שחקנים)` | Every other screen is Hebrew. Technical note: the lobby texts are legacy `Text` (no right-to-left); Hebrew needs TMP/RTLTMPro, and typing a Hebrew name has the same limits as the chat field (PROJECT_CONTEXT §17, Batch 5). |
| P2 | Finish button `שלח` and the instruction `לחצו על "שלח" כדי לסיים את המשחק` | `סיום` and `לחצו על "סיום" כדי לסיים את המשחק` (always together) | The button finishes the session; "send" is ambiguous. This is a class A text, so both must change together or not at all. |
| P3 | EndGameFlow name field: unlabeled, prefilled, editable, never read by Finish | Either hide it, or add the label `השם שלכם` and make it read-only | It looks like a required input but has no effect. |
| P4 | `ממתינים להתחברות השחקן השני!` | `ממתינים להתחברות השחקן השני` | Matches the other waiting messages (no exclamation mark). |
| P5 | `השחקן השני ממשיך במשחק...` (replaces the result breakdown on the note) | Keep the breakdown and show `השחקן השני לחץ על המשך` in the waiting overlay instead | The note currently hides the player's own result (pre-existing; behaviour change). |
| P6 | *(result total done in the final readiness batch above; the rest still open)* English legacy `You get total: x%`, `This is round number N`, `Player name and ID`, cut readouts | Hebrew via the existing TextRTL pattern, e.g. `סך הכול קיבלתם: x%`, `סבב N` | Known issue (PROJECT_CONTEXT §17). |
| P7 | Tutorial proposals from the parity pass (card headings, Step 0 last sentence, `Step2_EndGame`, practice Help "שחקן 1 / שחקן 2", repeated 50 % sentence) | See PROJECT_CONTEXT §17 "Deferred text proposals" | Still not approved; nothing implemented. |
