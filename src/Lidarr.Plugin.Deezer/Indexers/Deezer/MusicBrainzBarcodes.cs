using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using Newtonsoft.Json.Linq;

namespace NzbDrone.Core.Indexers.Deezer
{
    // Lidarr's metadata doesn't carry release barcodes, so the barcode search tier reads them from MusicBrainz: one browse
    // request per release group, made only when every title-based tier came back empty.
    public static class MusicBrainzBarcodes
    {
        private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(24);

        // MusicBrainz allows one request a second per client
        private static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(1100);

        private static readonly HttpClient Client = CreateClient();
        private static readonly ConcurrentDictionary<string, (DateTime Fetched, IList<string> Barcodes)> Cache = new();
        private static readonly SemaphoreSlim Gate = new(1, 1);
        private static DateTime _lastRequest = DateTime.MinValue;

        // the barcodes of a release group's releases, digital releases first, each once
        public static IList<string> GetBarcodes(string releaseGroupId)
        {
            if (string.IsNullOrWhiteSpace(releaseGroupId))
            {
                return Array.Empty<string>();
            }

            if (Cache.TryGetValue(releaseGroupId, out var cached) && DateTime.UtcNow - cached.Fetched < CacheDuration)
            {
                return cached.Barcodes;
            }

            var url = $"https://musicbrainz.org/ws/2/release?release-group={Uri.EscapeDataString(releaseGroupId)}&inc=media&fmt=json&limit=100";

            Gate.Wait();
            try
            {
                var wait = _lastRequest + MinInterval - DateTime.UtcNow;
                if (wait > TimeSpan.Zero)
                {
                    Thread.Sleep(wait);
                }

                _lastRequest = DateTime.UtcNow;
                var json = Client.GetStringAsync(url).GetAwaiter().GetResult();
                var barcodes = ParseBarcodes(json);
                Cache[releaseGroupId] = (DateTime.UtcNow, barcodes);
                return barcodes;
            }
            finally
            {
                Gate.Release();
            }
        }

        public static IList<string> ParseBarcodes(string json)
        {
            var releases = JObject.Parse(json)["releases"] as JArray;
            if (releases == null)
            {
                return Array.Empty<string>();
            }

            return releases
                .Select((release, index) => new
                {
                    Barcode = release["barcode"]?.Type == JTokenType.String ? release["barcode"]!.Value<string>()!.Trim() : null,
                    IsDigital = release["media"] is JArray media &&
                                media.Any(m => string.Equals(m["format"]?.ToString(), "Digital Media", StringComparison.OrdinalIgnoreCase)),
                    Index = index
                })
                .Where(r => !string.IsNullOrEmpty(r.Barcode) && r.Barcode.All(char.IsAsciiDigit))
                .OrderByDescending(r => r.IsDigital)
                .ThenBy(r => r.Index)
                .Select(r => r.Barcode)
                .Distinct()
                .ToList();
        }

        // Deezer's album/upc: lookup only answers for the exact digits it stores, and MusicBrainz has some barcodes as
        // 12-digit UPC-A and others as 13-digit EAN-13 with a leading zero ("811868319896" finds the album,
        // "0811868319896" doesn't), so both forms are tried
        public static IEnumerable<string> LookupForms(string barcode)
        {
            yield return barcode;

            if (barcode.Length == 12)
            {
                yield return "0" + barcode;
            }
            else if (barcode.Length == 13 && barcode[0] == '0')
            {
                yield return barcode[1..];
            }
        }

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var version = typeof(MusicBrainzBarcodes).Assembly.GetName().Version?.ToString() ?? "0";

            // MusicBrainz asks every client to identify itself
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"Lidarr.Plugin.Deezer/{version} ( https://github.com/matrix-runout/Lidarr.Plugin.Deezer )");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            return client;
        }
    }
}
