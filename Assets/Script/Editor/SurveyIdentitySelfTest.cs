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
