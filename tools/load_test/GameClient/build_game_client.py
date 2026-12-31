#!/usr/bin/env python3
"""Builds the headless test client: the game's own code plus LoadTestAutopilot, in a separate checkout (never this one).

  python build_game_client.py <folder of the separate checkout> <Unity.exe>

The checkout is made once with:  git worktree add --detach <folder outside the repository> <commit>
Only the two harness files are added to it. The result, Builds/uxtest_loadclient, is a Development build: Photon pool
"uxtest_2.42", Unity Services environment "development", no survey redirect (PROJECT_CONTEXT.md 13.2).
"""
import pathlib
import shutil
import subprocess
import sys

HERE = pathlib.Path(__file__).resolve().parent
REPOSITORY = HERE.parents[2]


def main(checkout, unity):
    checkout = pathlib.Path(checkout).resolve()
    if checkout == REPOSITORY or REPOSITORY in checkout.parents:
        sys.exit("refused: build in a separate checkout, not in the project itself")
    if not (checkout / "ProjectSettings" / "ProjectVersion.txt").is_file():
        sys.exit("refused: %s is not a checkout of the project" % checkout)
    target = checkout / "Assets" / "LoadTest"
    (target / "Editor").mkdir(parents=True, exist_ok=True)
    shutil.copyfile(HERE / "LoadTestAutopilot.cs", target / "LoadTestAutopilot.cs")
    shutil.copyfile(HERE / "Editor" / "LoadTestBuild.cs", target / "Editor" / "LoadTestBuild.cs")
    log = checkout / "build.log"
    code = subprocess.call([unity, "-batchmode", "-nographics", "-projectPath", str(checkout), "-buildTarget", "Win64",
                            "-executeMethod", "LoadTestBuild.Build", "-logFile", str(log)])
    for line in log.read_text(encoding="utf-8", errors="replace").splitlines():
        if "error CS" in line or line.startswith("LOADTEST BUILD") or line.startswith("[DevelopmentBuildGuard]"):
            print(line[:300])
    return code


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    sys.exit(main(*sys.argv[1:]))
