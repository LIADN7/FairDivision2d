using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Builds the headless test client (see LoadTestAutopilot). Called by build_game_client.py in a temporary checkout only.
public static class LoadTestBuild
{
    public static void Build()
    {
        // Own product name: the PlayerPrefs of these clients are kept apart from those of any other build of the game.
        PlayerSettings.productName = "FairDivisionLoadClient";
        PlayerSettings.forceSingleInstance = false;
        var options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = "Builds/uxtest_loadclient/FairDivisionLoadClient.exe",
            target = BuildTarget.StandaloneWindows64,
            targetGroup = BuildTargetGroup.Standalone,
            options = BuildOptions.Development
        };
        BuildSummary summary = BuildPipeline.BuildPlayer(options).summary;
        Debug.Log("LOADTEST BUILD " + summary.result + " errors=" + summary.totalErrors + " size=" + summary.totalSize);
        EditorApplication.Exit(summary.result == BuildResult.Succeeded ? 0 : 1);
    }
}
