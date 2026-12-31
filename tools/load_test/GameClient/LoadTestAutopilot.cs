// Test harness only. This file is NOT part of the game: it lives outside Assets and is copied into a temporary checkout by
// build_game_client.py. The next line makes a participant build impossible even if someone copied it into the project.
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
#error LoadTestAutopilot may only be compiled into a Development (test mode) build.
#endif
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using Photon.Pun;
using Unity.Services.Core;
using Unity.Services.Core.Environments;
using Unity.Services.Authentication;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Plays the real, unmodified game in a headless Windows Development build: it presses the buttons that the scenes contain
// (found by the method they are wired to) and draws a random cut through the game's own FinishDrawing. Everything else -
// matchmaking, practice, RPCs, the 1-2-1 order, saving, the completion gate - is the game itself.
//
// Command line: -autopilot <number> -out <folder> [-tag <text>] [-delay <s>] [-pace <s>] [-limit <s>] [-quitIn <scene>]
public class LoadTestAutopilot : MonoBehaviour
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    private static int index = -1;
    private static string folder, tag, quitIn;
    private static float delay, pace, limit;
    private static System.Random random;

    private readonly JObject report = new JObject();
    private readonly JArray events = new JArray();
    private readonly JArray problems = new JArray();
    private readonly HashSet<string> once = new HashSet<string>();
    private string scenePlayed = "";
    private int roundsPlayed, finalPresses;
    private bool finished;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Begin()
    {
        string number = Argument("-autopilot", null);
        if (number == null) return;
        index = int.Parse(number);
        folder = Argument("-out", ".");
        tag = Argument("-tag", "run");
        delay = Number("-delay", 0f);
        pace = Number("-pace", 1f);
        limit = Number("-limit", 600f);
        quitIn = Argument("-quitIn", null);
        random = new System.Random(unchecked(tag.GetHashCode() * 397 ^ index * 7919 ^ Environment.TickCount));
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 15;
        // Every process needs its own anonymous player. DatabaseManager asks for the profile "uxtest"; Unity Services keeps the
        // options of the first request, so this earlier one decides the profile. The environment is the same test environment.
        var options = new InitializationOptions();
        options.SetEnvironmentName("development");
        options.SetProfile("load" + index);
        _ = UnityServices.InitializeAsync(options);
        var host = new GameObject("LoadTestAutopilot");
        DontDestroyOnLoad(host);
        host.AddComponent<LoadTestAutopilot>();
    }

    private void Awake()
    {
        report["index"] = index;
        report["tag"] = tag;
        report["surveyID"] = "LOADTEST_" + tag;
        report["userID"] = "SYN_" + tag + "_" + index;
        report["events"] = events;
        report["problems"] = problems;
        Application.logMessageReceived += OnLog;
        StartCoroutine(Play());
    }

    private void OnLog(string message, string stack, LogType type)
    {
        if (type != LogType.Log && type != LogType.Warning && problems.Count < 60)
        {
            problems.Add(type + " @" + Time.realtimeSinceStartup.ToString("0.0") + " " + SceneManager.GetActiveScene().name + ": " + Short(message));
        }
        else if (message.StartsWith("SAVE:") || message.StartsWith("MATCH:")) Note("log", Short(message));
    }

    private static string Short(string text) { return text.Length > 300 ? text.Substring(0, 300) : text; }

    private void Note(string name, string detail = null)
    {
        var e = new JObject { ["t"] = Math.Round(Time.realtimeSinceStartup, 2), ["utc"] = DateTime.UtcNow.ToString("o"), ["event"] = name };
        if (detail != null) e["detail"] = detail;
        events.Add(e);
    }

    private IEnumerator Play()
    {
        yield return null;
        yield return new WaitForSecondsRealtime(delay);
        Note("begin");
        while (!finished)
        {
            string scene = SceneManager.GetActiveScene().name;
            if (scene != scenePlayed) { scenePlayed = scene; Note("scene", scene); }
            if (Time.realtimeSinceStartup > delay + limit) { Finish("limit"); break; }
            if (quitIn == scene && Time.timeSinceLevelLoad > 3f) { Finish("quit in " + scene); break; }
            try
            {
                if (scene == "MainScene") Lobby();
                else if (scene == "CutSceneAITutorial") Practice();
                else if (scene == "CutScene") RealRound();
                else if (scene == "EndGameFlow") End();
            }
            catch (Exception ex) { problems.Add("autopilot: " + ex); Finish("autopilot error"); break; }
            yield return new WaitForSecondsRealtime(pace * (0.6f + 0.8f * (float)random.NextDouble()));
        }
    }

    private void Lobby()
    {
        if (roundsPlayed > 0 || Config.inst == null) return;
        if (!Config.inst.HasSurveyIds())
        {
            Config.inst.surveyID = (string)report["surveyID"];
            Config.inst.userID = (string)report["userID"];
        }
        if (once.Contains("enter"))
        {
            // The panel's "search again" button is offered after a time limit or a connection problem.
            GameObject retry = GameObject.Find("RetryButton");
            if (retry != null && Press(retry.GetComponent<Button>())) Note("search again");
            return;
        }
        GameObject name = GameObject.Find("NameField");
        if (name == null) return;
        name.GetComponent<InputField>().text = "Load " + index;
        if (PressMethod("FindMatch")) { once.Add("enter"); Note("enter"); }
    }

    private void Practice()
    {
        if (once.Contains("practiceNext")) return;
        if (PlayerAITutorial.inst == null) return;
        if (PressMethod("OnNextButtonClicked")) return;
        if (PressMethod("ShowAndHide", "BackToGameBT")) return;
        if (PressMethod("NextGame")) { once.Add("practiceNext"); Note("practice done"); return; }
        CutOrChoose("practice", FindFirstObjectByType<LineDrawingManagerAITutoria>());
    }

    private void RealRound()
    {
        Player player = Player.inst;
        if (player == null || Config.inst == null) return;
        // Named by the scene's Player object: the round number already advances shortly before the next scene is loaded.
        string round = "round #" + player.GetInstanceID();
        if (once.Contains(round + " next")) return;
        if (once.Add(round)) Note("round start", (Config.inst.getRoundNumber() + 1) + " " + Config.inst.getScenarioTypeName() + " run " + ExperimentRun.RunId + " P" + ExperimentRun.PlayerRole);
        if (PressMethod("ShowAndHide", "BackToGameBT")) return;
        if (PressMethod("NextGame")) { once.Add(round + " next"); roundsPlayed++; Note("round done", roundsPlayed.ToString()); return; }
        if (once.Add(round + " chat")) SendChat();
        CutOrChoose(round, FindFirstObjectByType<LineDrawingManager>());
    }

    // The send button is usable only in the chat conditions; there one line is sent, as a participant would.
    private void SendChat()
    {
        Button send = FindButton("sendMessage2", null);
        if (send == null) return;
        ((InputField)typeof(Player).GetField("chatInput", Hidden).GetValue(Player.inst)).text = "hello from " + index;
        if (Press(send)) Note("chat sent", Config.inst.getScenarioTypeName());
    }

    private void CutOrChoose(string round, Component lines)
    {
        Button cut = FindButton("CutView", null);
        if (cut != null)
        {
            if (once.Add(round + " line")) { DrawRandomLine(lines); return; }
            if (Press(cut)) Note("cut", round);
            return;
        }
        var regions = FindButtons("ChooseView", null);
        if (regions.Count > 0) Press(regions[random.Next(regions.Count)]); // the game ignores presses outside this player's turn
    }

    // The mouse is the only thing that cannot be operated without a screen: the two end points of the drag are set as
    // StartDrawing/UpdateDrawing would set them, then the game's own FinishDrawing colours the cells and updates the round.
    private static void DrawRandomLine(Component lines)
    {
        if (lines == null) throw new InvalidOperationException("no line drawing manager in this scene");
        Type t = lines.GetType();
        var center = (Vector3)t.GetField("mapCenter", Hidden).GetValue(lines);
        var size = (Vector2)t.GetField("mapSize", Hidden).GetValue(lines);
        double angle = random.NextDouble() * Math.PI;
        var direction = new Vector3((float)Math.Cos(angle) * size.x * 0.45f, (float)Math.Sin(angle) * size.y * 0.45f, 0f);
        var middle = center + new Vector3(((float)random.NextDouble() - 0.5f) * size.x * 0.1f, ((float)random.NextDouble() - 0.5f) * size.y * 0.1f, 0f);
        Vector3 start = middle - direction, end = middle + direction;
        t.GetField("startPoint", Hidden).SetValue(lines, start);
        t.GetField("endPoint", Hidden).SetValue(lines, end);
        t.GetField("isDrawing", Hidden).SetValue(lines, true);
        var line = (LineRenderer)t.GetField("playerLineRenderer", Hidden).GetValue(lines);
        line.enabled = true;
        line.SetPosition(0, start);
        line.SetPosition(1, end);
        t.GetMethod("FinishDrawing", Hidden).Invoke(lines, null);
    }

    private void End()
    {
        if (once.Contains("read back")) return;
        if (!once.Contains("end")) { once.Add("end"); Note("end screen", "photon connected " + PhotonNetwork.IsConnected); return; }
        GameObject back = null;
        foreach (Button b in FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (b.name == "ReturnToSurveyButton") back = b.gameObject;
        if (back != null && back.activeInHierarchy)
        {
            once.Add("read back");
            Note("saved");
            ReadBack();
            return;
        }
        if (finalPresses < 4 && PressMethod("HideInputFields")) { finalPresses++; Note("final save pressed"); }
    }

    // Reads this player's own records back from Cloud Save with the game's existing test-mode helper.
    private async void ReadBack()
    {
        try
        {
            report["playerId"] = AuthenticationService.Instance.PlayerId;
            string json = await FindFirstObjectByType<DatabaseManager>().TestReadBackAsync(ExperimentRun.RunId);
            File.WriteAllText(Path.Combine(folder, "records_" + index + ".json"), json);
            Note("read back", json.Length + " characters");
            Finish("completed");
        }
        catch (Exception ex) { problems.Add("read back: " + ex.Message); Finish("read back failed"); }
    }

    private void Finish(string outcome)
    {
        if (finished) return;
        finished = true;
        Note("finish", outcome);
        report["outcome"] = outcome;
        report["runId"] = ExperimentRun.RunId;
        report["role"] = ExperimentRun.PlayerRole;
        report["rounds"] = roundsPlayed;
        File.WriteAllText(Path.Combine(folder, "client_" + index + ".json"), report.ToString());
        Application.Quit(outcome == "completed" ? 0 : 2);
    }

    // ---- buttons ----

    private static bool PressMethod(string method, string objectName = null) { return Press(FindButton(method, objectName)); }

    private static bool Press(Button button)
    {
        if (button == null || !button.isActiveAndEnabled || !button.IsInteractable()) return false;
        button.onClick.Invoke();
        return true;
    }

    private static Button FindButton(string method, string objectName)
    {
        List<Button> found = FindButtons(method, objectName);
        return found.Count > 0 ? found[0] : null;
    }

    private static List<Button> FindButtons(string method, string objectName)
    {
        var found = new List<Button>();
        foreach (Button button in FindObjectsByType<Button>(FindObjectsSortMode.InstanceID))
        {
            if (!button.isActiveAndEnabled || !button.IsInteractable() || (objectName != null && button.name != objectName)) continue;
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                if (button.onClick.GetPersistentMethodName(i) == method) { found.Add(button); break; }
        }
        return found;
    }

    private static string Argument(string name, string fallback)
    {
        string[] args = Environment.GetCommandLineArgs();
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
    }

    private static float Number(string name, float fallback)
    {
        string text = Argument(name, null);
        return text == null ? fallback : float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
    }
}
