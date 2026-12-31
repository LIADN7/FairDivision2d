using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace FairDivision.LoadTest
{
    /// <summary>
    /// The two Unity services the game uses, by their public REST APIs, always in the 'development' environment: anonymous sign-in
    /// and Cloud Save writes of the player's own records (one request per record, as the game does).
    /// </summary>
    public static class Ugs
    {
        private const string Auth = "https://player-auth.services.api.unity.com/v1/authentication/";
        private const string CloudSave = "https://cloud-save.services.api.unity.com/v1/data/projects/";
        private static readonly HttpClient Http = new HttpClient(new SocketsHttpHandler { MaxConnectionsPerServer = 200, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
            { Timeout = TimeSpan.FromSeconds(30) };

        public sealed class Identity { public string PlayerId { get; set; } public string IdToken { get; set; } public string SessionToken { get; set; } public DateTime Expires { get; set; } }

        public static readonly ConcurrentBag<double> WriteSeconds = new ConcurrentBag<double>();
        public static readonly ConcurrentDictionary<string, int> Answers = new ConcurrentDictionary<string, int>();
        public static int WriteRequests, Retries, RateLimited, ReadRequests;
        public static long BytesWritten;

        private static string IdentityFile(string state) => Path.Combine(state, "identities.json");

        public static List<Identity> Load(string state)
        {
            string f = IdentityFile(state);
            return File.Exists(f) ? JsonSerializer.Deserialize<List<Identity>>(File.ReadAllText(f)) : new List<Identity>();
        }

        /// <summary>Creates missing identities and renews expiring tokens, slowly: the service allows 600 requests per hour and IP.</summary>
        public static async Task<bool> CreateIdentities(string state, int count)
        {
            Safety.CheckClients(count);
            List<Identity> all = Load(state);
            int created = 0, renewed = 0, throttled = 0;
            var seconds = new List<double>();
            for (int i = 0; i < count; i++)
            {
                Identity have = i < all.Count ? all[i] : null;
                if (have != null && have.Expires > DateTime.UtcNow.AddMinutes(25)) continue;
                for (int attempt = 0; ; attempt++)
                {
                    var request = new HttpRequestMessage(HttpMethod.Post, Auth + (have == null ? "anonymous" : "session-token"));
                    request.Headers.Add("ProjectId", Safety.UgsProjectId());
                    request.Headers.Add("UnityEnvironment", Safety.UgsEnvironment);
                    request.Content = new StringContent(have == null ? "{}" : JsonSerializer.Serialize(new { sessionToken = have.SessionToken }), Encoding.UTF8, "application/json");
                    var watch = Stopwatch.StartNew();
                    using HttpResponseMessage response = await Http.SendAsync(request);
                    seconds.Add(watch.Elapsed.TotalSeconds);
                    if (response.IsSuccessStatusCode)
                    {
                        JsonNode doc = JsonNode.Parse(await response.Content.ReadAsStringAsync());
                        var id = new Identity { PlayerId = (string)(doc["userId"] ?? doc["user"]?["id"]), IdToken = (string)doc["idToken"], SessionToken = (string)doc["sessionToken"],
                            Expires = DateTime.UtcNow.AddSeconds((int?)doc["expiresIn"] ?? 3600) };
                        if (have == null) { all.Add(id); created++; } else { all[i] = id; renewed++; }
                        break;
                    }
                    if (response.StatusCode != HttpStatusCode.TooManyRequests || attempt >= 3)
                    {
                        File.WriteAllText(IdentityFile(state), JsonSerializer.Serialize(all));
                        Console.WriteLine("sign-in stopped: HTTP " + (int)response.StatusCode + " (created " + created + ")");
                        return false;
                    }
                    throttled++;
                    await Task.Delay(RetryAfter(response) ?? TimeSpan.FromSeconds(10));
                }
                await Task.Delay(120);
            }
            File.WriteAllText(IdentityFile(state), JsonSerializer.Serialize(all));
            Console.WriteLine("test identities: " + all.Count + " (created " + created + ", renewed " + renewed + ", rate-limit answers " + throttled + "); sign-in seconds: " + Checks.Distribution(seconds));
            return true;
        }

        private static TimeSpan? RetryAfter(HttpResponseMessage r) => r.Headers.RetryAfter?.Delta;

        /// <summary>One record. Same policy as ResearchSaveQueue (three attempts, 1 s and 3 s apart); a longer Retry-After is respected.</summary>
        public static async Task<bool> Write(Identity id, string key, object value)
        {
            byte[] body = JsonSerializer.SerializeToUtf8Bytes(new { data = new[] { new { key, value } } });
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                TimeSpan wait = TimeSpan.FromSeconds(attempt == 1 ? 1 : 3);
                var watch = Stopwatch.StartNew();
                System.Threading.Interlocked.Increment(ref WriteRequests);
                try
                {
                    var request = new HttpRequestMessage(HttpMethod.Post, CloudSave + Safety.UgsProjectId() + "/players/" + id.PlayerId + "/item-batch");
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", id.IdToken);
                    request.Content = new ByteArrayContent(body);
                    request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                    using HttpResponseMessage response = await Http.SendAsync(request).ConfigureAwait(false);
                    Answers.AddOrUpdate("HTTP " + (int)response.StatusCode, 1, (_, n) => n + 1);
                    WriteSeconds.Add(watch.Elapsed.TotalSeconds);
                    if (response.IsSuccessStatusCode)
                    {
                        System.Threading.Interlocked.Add(ref BytesWritten, body.Length);
                        return true;
                    }
                    if (response.StatusCode == HttpStatusCode.TooManyRequests)
                    {
                        System.Threading.Interlocked.Increment(ref RateLimited);
                        if (RetryAfter(response) is TimeSpan t && t > wait) wait = t;
                    }
                }
                catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException)
                {
                    Answers.AddOrUpdate(e.GetType().Name, 1, (_, n) => n + 1);
                }
                if (attempt < 3)
                {
                    System.Threading.Interlocked.Increment(ref Retries);
                    await Task.Delay(wait).ConfigureAwait(false);
                }
            }
            return false;
        }

        /// <summary>All pages of a player's key list ("keys", 100 per page) or of selected items ("items", 20 per page).</summary>
        public static async Task<List<JsonNode>> Read(Identity id, string what, IEnumerable<string> keys = null)
        {
            var found = new List<JsonNode>();
            string after = null;
            while (true)
            {
                var query = (keys ?? new string[0]).Select(k => "keys=" + k).ToList();
                if (after != null) query.Add("after=" + Uri.EscapeDataString(after));
                string url = CloudSave + Safety.UgsProjectId() + "/players/" + id.PlayerId + "/" + what + (query.Count > 0 ? "?" + string.Join("&", query) : "");
                JsonNode doc = null;
                for (int attempt = 0; doc == null; attempt++)
                {
                    var request = new HttpRequestMessage(HttpMethod.Get, url);
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", id.IdToken);
                    System.Threading.Interlocked.Increment(ref ReadRequests);
                    using HttpResponseMessage response = await Http.SendAsync(request);
                    if (response.IsSuccessStatusCode) doc = JsonNode.Parse(await response.Content.ReadAsStringAsync());
                    else if (attempt >= 4 || (response.StatusCode != HttpStatusCode.TooManyRequests && (int)response.StatusCode < 500)) throw new InvalidOperationException("read failed: HTTP " + (int)response.StatusCode);
                    else await Task.Delay(RetryAfter(response) ?? TimeSpan.FromSeconds(3));
                }
                JsonArray page = doc["results"].AsArray();
                foreach (JsonNode n in page) found.Add(n.DeepClone());
                string next = (string)doc["links"]?["next"];
                if (string.IsNullOrEmpty(next) || page.Count == 0) return found;
                after = (string)page.Last()["key"];
            }
        }
    }
}
