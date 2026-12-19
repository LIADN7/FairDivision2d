using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Regression self-test for the participant survey identity (Config): parsing of the page parameters, capture-once,
// per-participant ownership, the exact completion URL and the missing-identifier behaviour. Editor only, no Play Mode,
// no network and no scene change: it creates temporary Config components and destroys them.
//
//   Tools > Survey identity self-test            (Console shows the report)
//   unity command "script eval" ... SurveyIdentitySelfTest.Run()   (returns the report)
//
// Scene-change preservation and the real browser URL are covered by the WebGL two-client run (PROJECT_CONTEXT section 17),
// not here: they need the player.
public static class SurveyIdentitySelfTest
{
    const string Endpoint = "https://www.panel4all.co.il/survey_runtime/external_survey_status.php";

    [MenuItem("Tools/Survey identity self-test")]
    public static void RunFromMenu()
    {
        Debug.Log(Run());
    }

    public static string Run()
    {
        var lines = new List<string>();
        int failures = 0;
        void Check(string name, bool ok)
        {
            lines.Add((ok ? "PASS " : "FAIL ") + name);
            if (!ok) failures++;
        }

        // 1. Parsing of the bridge JSON (canonical key names; the bridge matches the page's names case-insensitively).
        Check("parse: both ids", Config.TryParseSurveyIds("{\"surveyID\":\"S1\",\"userID\":\"U1\"}", out var s, out var u) && s == "S1" && u == "U1");
        Check("parse: empty object", !Config.TryParseSurveyIds("{}", out s, out u) && s == null && u == null);
        Check("parse: null and blank", !Config.TryParseSurveyIds(null, out s, out u) && !Config.TryParseSurveyIds("  ", out s, out u));
        Check("parse: only userID", Config.TryParseSurveyIds("{\"userID\":\"U2\"}", out s, out u) && s == null && u == "U2");
        Check("parse: placeholders rejected", !Config.TryParseSurveyIds("{\"surveyID\":\"" + Config.DefaultSurveyID + "\",\"userID\":\"" + Config.DefaultUserID + "\"}", out s, out u) && s == null && u == null);
        Check("parse: extra parameters ignored", Config.TryParseSurveyIds("{\"x\":\"1\",\"surveyID\":\"S3\",\"userID\":\"U3\"}", out s, out u) && s == "S3" && u == "U3");
        Check("parse: special characters kept exactly", Config.TryParseSurveyIds("{\"surveyID\":\"S 1&x=y/\\u00e4\",\"userID\":\"u+1#?%\"}", out s, out u) && s == "S 1&x=y/ä" && u == "u+1#?%");

        var objects = new List<GameObject>();
        Config NewConfig()
        {
            var go = new GameObject("SurveyIdentitySelfTest_Config") { hideFlags = HideFlags.HideAndDontSave };
            objects.Add(go);
            return go.AddComponent<Config>();
        }

        try
        {
            // 2. A fresh session has no identifiers and refuses to redirect.
            Config fresh = NewConfig();
            Check("fresh: placeholders, no valid ids", !fresh.HasSurveyIds() && fresh.surveyID == Config.DefaultSurveyID && fresh.userID == Config.DefaultUserID);
            Check("fresh: redirect refused", fresh.RedirectToSurvey(12f) == false);

            // 3. Two participants (two clients = two Config instances). Capture order and finishing order must not matter.
            Config a = NewConfig();
            Config b = NewConfig();
            b.CaptureSurveyIds("TEST_SURVEY_B", "TEST_USER_B"); // B captures first
            a.CaptureSurveyIds("TEST_SURVEY_A", "TEST_USER_A");
            Check("ownership: A keeps A", a.surveyID == "TEST_SURVEY_A" && a.userID == "TEST_USER_A");
            Check("ownership: B keeps B", b.surveyID == "TEST_SURVEY_B" && b.userID == "TEST_USER_B");
            string urlB = b.BuildSurveyRedirectUrl();
            string urlA = a.BuildSurveyRedirectUrl(); // A finishes after B
            Check("url: A exact", urlA == Endpoint + "?surveyID=TEST_SURVEY_A&userID=TEST_USER_A&status=finish");
            Check("url: B exact", urlB == Endpoint + "?surveyID=TEST_SURVEY_B&userID=TEST_USER_B&status=finish");
            Check("url: no cross-contamination", !urlA.Contains("_B") && !urlB.Contains("_A"));
            Check("url: no winnings parameter", !urlA.Contains("winnings"));
            Check("url: filterout status", a.BuildSurveyRedirectUrl(false).EndsWith("&status=filterout"));

            // 4. Capture-once: later reads never replace a valid identifier, placeholders and partial reads never erase one.
            a.CaptureSurveyIds("OTHER_SURVEY", "OTHER_USER");
            a.CaptureSurveyIds(null, null);
            a.CaptureSurveyIds(Config.DefaultSurveyID, Config.DefaultUserID);
            Check("capture-once: valid ids stay", a.surveyID == "TEST_SURVEY_A" && a.userID == "TEST_USER_A" && a.HasSurveyIds());

            // 5. Partial identifiers: only the missing field may be filled in later, a placeholder is never "valid".
            Config partial = NewConfig();
            Check("partial: survey only is not enough", !partial.CaptureSurveyIds("S_ONLY", null) && !partial.HasSurveyIds());
            Check("partial: redirect refused", partial.RedirectToSurvey() == false);
            Check("partial: user filled later", partial.CaptureSurveyIds(null, "U_LATE") && partial.surveyID == "S_ONLY" && partial.userID == "U_LATE");

            // 6. Encoding of special characters in the completion URL.
            Config special = NewConfig();
            special.CaptureSurveyIds("S 1&x=y/ä", "u+1#?%");
            Check("url: encoded", special.BuildSurveyRedirectUrl() == Endpoint + "?surveyID=S%201%26x%3Dy%2F%C3%A4&userID=u%2B1%23%3F%25&status=finish");

            // 7. Valid ids: the redirect is accepted (suppressed in the Editor test mode, so nothing is opened).
            Check("redirect: accepted with valid ids", a.RedirectToSurvey(0f) == true);

            // 9. Timing scenarios (the bridge JSON is fed read by read, as the checkpoints would see the page).
            const string both = "{\"surveyID\":\"T_SURVEY\",\"userID\":\"T_USER\",\"fdSource\":\"page\"}";
            const string none = "{\"fdSource\":\"referrer-without-ids\"}";
            Config t = NewConfig(); // A: both available immediately
            Check("A immediate: captured at the first checkpoint", t.CaptureFromJson(both, "startup") && t.FirstCompleteCheckpoint == "startup" && t.CompleteSource == "page" && t.CaptureAttempts == 1);
            t = NewConfig(); // B: unavailable first, available later (temporary failure, or a page that changed)
            Check("B delayed: first read missing", !t.CaptureFromJson(none, "startup") && !t.HasSurveyIds());
            Check("B delayed: later read captures", !t.CaptureFromJson("{}", "lobby-join") && t.CaptureFromJson(both, "round-1") && t.FirstCompleteCheckpoint == "round-1" && t.surveyID == "T_SURVEY" && t.userID == "T_USER" && t.CaptureAttempts == 3);
            t = NewConfig(); // C: only surveyID first
            Check("C survey first, user later", !t.CaptureFromJson("{\"surveyID\":\"T_SURVEY\"}", "startup") && t.CaptureFromJson(both, "practice") && t.userID == "T_USER" && t.FirstCompleteCheckpoint == "practice");
            t = NewConfig(); // D: only userID first
            Check("D user first, survey later", !t.CaptureFromJson("{\"userID\":\"T_USER\"}", "startup") && t.CaptureFromJson(both, "round-2") && t.surveyID == "T_SURVEY");
            t = NewConfig(); // E: permanently absent
            for (int i = 0; i < 8; i++) { t.CaptureFromJson(i % 2 == 0 ? "{}" : none, "checkpoint-" + i); }
            Check("E permanent absence: nothing captured, no placeholder accepted", !t.HasSurveyIds() && t.surveyID == Config.DefaultSurveyID && t.userID == Config.DefaultUserID && t.CaptureAttempts == 8);
            Check("E permanent absence: redirect refused", t.RedirectToSurvey() == false && t.FirstCompleteCheckpoint == "");
            t = NewConfig(); // F: valid, then failed reads
            t.CaptureFromJson(both, "startup");
            t.CaptureFromJson("{}", "round-1"); t.CaptureFromJson(null, "round-2"); t.CaptureFromJson("{broken", "round-3"); t.CaptureFromJson(none, "round-4");
            Check("F valid then failed reads: pair kept", t.HasSurveyIds() && t.surveyID == "T_SURVEY" && t.userID == "T_USER" && t.FirstCompleteCheckpoint == "startup");
            // G: valid, then default / conflicting values
            t.CaptureFromJson("{\"surveyID\":\"" + Config.DefaultSurveyID + "\",\"userID\":\"" + Config.DefaultUserID + "\"}", "round-5");
            Check("G placeholders never overwrite", t.surveyID == "T_SURVEY" && t.userID == "T_USER" && t.IgnoredConflicts == 0);
            t.CaptureFromJson("{\"surveyID\":\"OTHER_S\",\"userID\":\"OTHER_U\"}", "round-6");
            t.CaptureFromJson("{\"surveyID\":\"T_SURVEY\",\"userID\":\"OTHER_U\"}", "end-screen"); // half-matching read: whole read ignored
            Check("G conflicting values ignored (also a half-matching read)", t.surveyID == "T_SURVEY" && t.userID == "T_USER" && t.IgnoredConflicts == 2);
            Check("G redirect URL still the first pair", t.BuildSurveyRedirectUrl() == Endpoint + "?surveyID=T_SURVEY&userID=T_USER&status=finish");
            t = NewConfig(); // never mix two different reads into one pair
            t.CaptureFromJson("{\"surveyID\":\"P1_SURVEY\"}", "startup");
            t.CaptureFromJson("{\"surveyID\":\"P2_SURVEY\",\"userID\":\"P2_USER\"}", "round-1");
            Check("no mixing: a read that contradicts the held survey ID is ignored entirely", t.surveyID == "P1_SURVEY" && t.userID == Config.DefaultUserID && !t.HasSurveyIds());
            t = NewConfig(); // special characters through the bridge JSON
            t.CaptureFromJson("{\"surveyID\":\"S 1&x=y/\\u00e4\",\"userID\":\"u+1#?%\",\"fdSource\":\"referrer\"}", "startup");
            Check("special characters kept, source recorded", t.surveyID == "S 1&x=y/\u00e4" && t.userID == "u+1#?%" && t.CompleteSource == "referrer");

            // 10. The record copy kept by PlayerData never shows a placeholder when Config holds the participant's IDs.
            Config previousInst = Config.inst;
            try
            {
                Config.inst = a; // a holds TEST_SURVEY_A / TEST_USER_A
                var pdGo = new GameObject("SurveyIdentitySelfTest_PlayerData") { hideFlags = HideFlags.HideAndDontSave };
                objects.Add(pdGo);
                PlayerData pd = pdGo.AddComponent<PlayerData>();
                pd.SurveyID = Config.DefaultSurveyID; pd.UserID = Config.DefaultUserID; // copy taken before the IDs were captured
                string json = pd.ToJson();
                Check("PlayerData record falls back to Config", json.Contains("TEST_SURVEY_A") && json.Contains("TEST_USER_A") && !json.Contains(Config.DefaultSurveyID));
                pd.SurveyID = "OWN_COPY_S"; pd.UserID = "OWN_COPY_U";
                Check("PlayerData keeps its own valid copy", pd.ToJson().Contains("OWN_COPY_S"));
            }
            finally
            {
                Config.inst = previousInst;
            }

            // 9. Entry identity gate (regular play): the complete game for a visitor without identifiers.
            string both9 = "{\"surveyID\":\"V_SURVEY\",\"userID\":\"V_USER\",\"fdSource\":\"page\"}";
            string noneJson = "{\"fdSource\":\"no-referrer\"}";
            Config v = NewConfig();
            Check("gate: neither id -> placeholders, decision needed", !v.CaptureFromJson(noneJson, "entry-gate") && !v.HasSurveyIds() && !v.RegularPlayChosen);
            Check("gate: retry that still finds nothing changes nothing", !v.CaptureFromJson(noneJson, "entry-retry") && !v.RegularPlayChosen && v.surveyID == Config.DefaultSurveyID);
            Check("gate: retry recovers both ids -> survey flow, regular play refused", v.CaptureFromJson(both9, "entry-retry") && v.HasSurveyIds() && !v.ChooseRegularPlay() && !v.RegularPlayChosen);
            Config w = NewConfig();
            Check("gate: only one id is not enough", !w.CaptureFromJson("{\"userID\":\"W_USER\"}", "entry-gate") && !w.HasSurveyIds());
            Check("gate: regular play can be chosen with a partial pair", w.ChooseRegularPlay() && w.RegularPlayChosen);
            Check("gate: after regular play later page reads are ignored (no silent switch to survey mode)", !w.CaptureFromJson(both9, "round-3") && !w.HasSurveyIds() && w.surveyID == Config.DefaultSurveyID && w.userID == "W_USER");
            Check("gate: regular play never redirects, never builds a survey completion", w.RedirectToSurvey(25f) == false);
            Config x = NewConfig();
            x.ChooseRegularPlay();
            Check("gate: visitor keeps placeholders in every record (nothing invented)", x.surveyID == Config.DefaultSurveyID && x.userID == Config.DefaultUserID && !x.CaptureFromJson(both9, "redirect"));
            Config y = NewConfig();
            y.CaptureFromJson(both9, "startup");
            Check("gate: identified participant: regular play is refused and the redirect is the exact URL", !y.ChooseRegularPlay() && y.RedirectToSurvey(0f) && y.BuildSurveyRedirectUrl() == Endpoint + "?surveyID=V_SURVEY&userID=V_USER&status=finish");
            Check("gate: no second dialog needed after the decision", !(y.HasSurveyIds() ? false : !y.RegularPlayChosen) && w.RegularPlayChosen);

            // 8. Nothing invented: placeholders and empty values are never valid identifiers.
            Check("no fabricated defaults: placeholders invalid", !Config.IsValidSurveyId(Config.DefaultSurveyID) && !Config.IsValidSurveyId(Config.DefaultUserID) && !Config.IsValidSurveyId("") && !Config.IsValidSurveyId(null));
        }
        catch (Exception ex)
        {
            lines.Add("FAIL exception: " + ex);
            failures++;
        }
        finally
        {
            foreach (GameObject go in objects)
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        lines.Add(failures == 0 ? "SURVEY IDENTITY SELF-TEST: ALL PASSED" : "SURVEY IDENTITY SELF-TEST: " + failures + " FAILED");
        return string.Join("\n", lines);
    }
}
