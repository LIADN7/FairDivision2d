using System;
using System.Collections.Generic;
using System.Linq;

namespace FairDivision.LoadTest
{
    /// <summary>
    /// Synthetic records with the field names, types and size of schema 2 (CutAndChoosePlayerDatabase and the final record), so
    /// that tools/research_export reads them like real ones. Values are deterministic per match; they are not game results.
    /// </summary>
    public static class SampleRecords
    {
        private static readonly string[] Regions = { "RedX", "GreenO", "RedO", "GreenX" };
        private static readonly int[] Cells = { 120, 110, 130, 114 };

        public static string Condition(string runId, int round)
        {
            return round < 2 ? "Normal" : round < 4 ? (runId.Last() % 2 == 0 ? "Info" : "Chat") : "InfoAChat";
        }

        private static float[] Values(string runId, int role, int round)
        {
            int seed = 17;
            foreach (char c in runId + role + round) seed = unchecked(seed * 31 + c);
            var r = new Random(seed);
            float a = 15 + r.Next(0, 80) / 4f, b = 15 + r.Next(0, 80) / 4f, c2 = 15 + r.Next(0, 60) / 4f;
            return new[] { a, b, c2, 100 - a - b - c2 };
        }

        private static Dictionary<string, T> ByRegion<T>(T[] v)
        {
            return Regions.Select((n, i) => (n, i)).ToDictionary(x => x.n, x => v[x.i]);
        }

        public static object Round(SimPlayer p, int round, out float result)
        {
            float[] own = Values(p.RunId, p.Role, round), other = Values(p.RunId, 3 - p.Role, round);
            int[] chosen = p.Role == 1 ? new[] { 0, 3 } : new[] { 1, 2 };
            result = own[chosen[0]] + own[chosen[1]];
            string type = Condition(p.RunId, round), now = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss.fffffffzzz");
            var squares = new Dictionary<string, Dictionary<string, string>>();
            for (int i = 0; i < Cells.Sum(); i++) squares[i.ToString()] = new Dictionary<string, string> { { (i % 4).ToString(), "RedX" } };
            return new Dictionary<string, object>
            {
                { "SchemaVersion", 2 }, { "RecordType", "round" }, { "RunId", p.RunId }, { "RunIdShared", true }, { "PlayerRole", p.Role },
                { "UnityPlayerId", p.Name }, { "RoomName", p.RoomName }, { "userID", p.UserId }, { "surveyID", p.SurveyId },
                { "ScenarioNum", round }, { "ScenarioType", type }, { "PlayerName", p.Name }, { "otherPlayerName", p.Partner },
                { "ChatHistory", type.Contains("Chat") ? new object[] { new Dictionary<string, object> { { "Message", "synthetic" }, { "PlayerName", p.Name }, { "Date", now } } } : new object[0] },
                { "isAgreed", false }, { "PlayerCutValues", new Dictionary<string, float> { { "Red", own[0] + own[2] }, { "Green", own[1] + own[3] } } },
                { "PlayerColorValues", ByRegion(own) }, { "OtherPlayerColorValues", ByRegion(other) }, { "AmountOfColor", ByRegion(Cells) },
                { "PlayerStartTime", now }, { "PlayerTimeCut", now }, { "CountPlayerSeeOther", type.Contains("Info") ? 1 : 0 },
                { "PlayerChoosenColors", chosen }, { "SumOfMyPart", result }, { "playerCutSquares", squares }
            };
        }

        public static object Final(SimPlayer p, float result, List<string> roundKeys)
        {
            return new Dictionary<string, object>
            {
                { "SchemaVersion", 2 }, { "RecordType", "final" }, { "RunId", p.RunId }, { "RunIdShared", true }, { "PlayerRole", p.Role },
                { "UnityPlayerId", p.Name }, { "RoomName", p.RoomName }, { "SurveyID", p.SurveyId }, { "UserID", p.UserId }, { "Name", p.Name },
                { "Email", "" }, { "PhoneNumber", "" }, { "ID", "" }, { "WinRandIndex", p.PaymentIndex },
                { "Winnings", 30 + Math.Max(0f, (result - 45) * 1.5f) }, { "PaymentRoundResult", result },
                { "Completed", roundKeys.Count == 6 }, { "RoundKeys", roundKeys }
            };
        }
    }
}
