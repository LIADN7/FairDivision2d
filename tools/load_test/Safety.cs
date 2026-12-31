using System;
using System.IO;
using System.Text.RegularExpressions;

namespace FairDivision.LoadTest
{
    /// <summary>What this tool may touch. Checked before the first connection; there is no switch that turns it off.</summary>
    public static class Safety
    {
        public const int MaxClients = 200;             // the subscription's concurrent users
        public const string PhotonPrefix = "uxload";   // Photon AppVersion pool of this tool
        public const string GameTestVersion = "uxtest_2.42"; // pool of the game's own Development builds (mixed runs only)
        public const string UgsEnvironment = "development";
        public const string Region = "eu";             // the game's region

        /// <summary>The matchmaking pool: always a test pool, never the participants' version ("_2.42").</summary>
        public static string PhotonVersion(string pool)
        {
            string version = pool == "game" ? GameTestVersion : PhotonPrefix + (string.IsNullOrEmpty(pool) ? "" : "-" + pool) + "_2.42";
            if (!version.StartsWith("ux", StringComparison.Ordinal) || !Regex.IsMatch(version, "^[A-Za-z0-9._-]+$"))
            {
                throw new InvalidOperationException("refused Photon AppVersion");
            }
            return version;
        }

        public static void CheckClients(int count)
        {
            if (count < 1 || count > MaxClients)
            {
                throw new InvalidOperationException("refused: " + count + " clients (1-" + MaxClients + " allowed)");
            }
        }

        /// <summary>Tokens and records of a run: never inside the repository.</summary>
        public static string StateDirectory(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new InvalidOperationException("--state DIR is required (a folder outside the repository)");
            }
            string full = Path.GetFullPath(path);
            for (var d = new DirectoryInfo(full); d != null; d = d.Parent)
            {
                if (Directory.Exists(Path.Combine(d.FullName, ".git")) || File.Exists(Path.Combine(d.FullName, ".git")))
                {
                    throw new InvalidOperationException("refused: the state folder is inside a Git repository");
                }
            }
            Directory.CreateDirectory(full);
            return full;
        }

        public static string RepositoryRoot()
        {
            for (var d = new DirectoryInfo(Directory.GetCurrentDirectory()); d != null; d = d.Parent)
            {
                if (File.Exists(Path.Combine(d.FullName, "ProjectSettings", "ProjectSettings.asset")))
                {
                    return d.FullName;
                }
            }
            throw new InvalidOperationException("run this tool from inside the Unity project");
        }

        // The two identifiers below are read from the project when the tool runs and are never printed or written.
        public static string PhotonAppId()
        {
            return Read(@"Assets\Photon\PhotonUnityNetworking\Resources\PhotonServerSettings.asset", @"AppIdRealtime:\s*([0-9a-fA-F-]{36})");
        }

        public static string UgsProjectId()
        {
            return Read(@"ProjectSettings\ProjectSettings.asset", @"cloudProjectId:\s*([0-9a-fA-F-]{36})");
        }

        private static string Read(string relative, string pattern)
        {
            string file = Path.Combine(RepositoryRoot(), relative.Replace('\\', Path.DirectorySeparatorChar));
            Match m = Regex.Match(File.ReadAllText(file), pattern);
            if (!m.Success)
            {
                throw new InvalidOperationException("identifier not found in " + relative);
            }
            return m.Groups[1].Value;
        }
    }
}
