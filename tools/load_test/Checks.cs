using System;
using System.Collections.Generic;
using System.Linq;

namespace FairDivision.LoadTest
{
    /// <summary>Rules every matchmaking run must satisfy, whatever the scenario.</summary>
    public static class Checks
    {
        public static List<string> Violations(IReadOnlyCollection<SimPlayer> players)
        {
            var found = new List<string>();
            foreach (SimPlayer p in players)
            {
                if (p.Error != null) found.Add(p.Name + ": exception " + p.Error);
                if (p.StartCount > 1) found.Add(p.Name + ": started " + p.StartCount + " times");
                if (p.StartMatchCalls > 1) found.Add(p.Name + ": start called " + p.StartMatchCalls + " times");
                if (p.MaxPlayersSeen > 2) found.Add(p.Name + ": saw " + p.MaxPlayersSeen + " players in one room");
                if (p.ForeignMessages > 0) found.Add(p.Name + ": " + p.ForeignMessages + " messages from outside its match");
                if (p.Started && !p.RoomClosedAtStart) found.Add(p.Name + ": the room was open when the match started");
                if (p.Started && p.RunId == "") found.Add(p.Name + ": no run ID");
            }
            foreach (var match in players.Where(p => p.Started).GroupBy(p => p.RoomName))
            {
                SimPlayer[] m = match.ToArray();
                if (m.Length != 2) found.Add("a match started with " + m.Length + " of its players: " + string.Join(",", m.Select(p => p.Name)));
                if (m.Sum(p => p.StartMatchCalls) != 1) found.Add("a match was started " + m.Sum(p => p.StartMatchCalls) + " times");
                if (m.Select(p => p.RunId).Distinct().Count() != 1) found.Add("the players of a match have different run IDs");
                if (m.Length == 2 && (m[0].Partner != m[1].Name || m[1].Partner != m[0].Name)) found.Add("partners do not match: " + m[0].Name + "/" + m[1].Name);
                if (m.Length == 2 && m[0].Role + m[1].Role != 3) found.Add("roles are not Player 1 and Player 2");
                if (m.Length == 2 && m[0].UserId == m[1].UserId && m[0].SurveyId == m[1].SurveyId) found.Add("a participant was matched with themselves");
                if (m.All(p => p.PaymentIndex >= 0) && m.Select(p => p.PaymentIndex).Distinct().Count() != 1) found.Add("different payment rounds in one match");
            }
            if (players.Where(p => p.Started).GroupBy(p => p.RunId).Any(g => g.Select(p => p.RoomName).Distinct().Count() > 1)) found.Add("one run ID in two rooms");
            return found;
        }

        public static int Matches(IEnumerable<SimPlayer> players) => players.Where(p => p.Started).GroupBy(p => p.RoomName).Count(g => g.Count() == 2);

        public static string Distribution(IEnumerable<double> values)
        {
            double[] v = values.OrderBy(x => x).ToArray();
            return v.Length == 0 ? "-" : FormattableString.Invariant($"min {v[0]:0.00} / median {At(v, .5):0.00} / p95 {At(v, .95):0.00} / max {v[^1]:0.00}");
        }

        private static double At(double[] sorted, double q) => sorted[(int)Math.Ceiling(q * sorted.Length) - 1];
    }
}
