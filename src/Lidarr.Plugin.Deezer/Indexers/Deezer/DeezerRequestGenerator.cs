using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Music;
using NzbDrone.Plugin.Deezer;

namespace NzbDrone.Core.Indexers.Deezer
{
    public class DeezerRequestGenerator : IIndexerRequestGenerator
    {
        private const int PageSize = 100;
        private const int MaxPages = 30;
        private const int MaxAlternateTitles = 3;
        private const int MaxBarcodeLookups = 12;

        private IList<string> _barcodeForms;

        public DeezerIndexerSettings Settings { get; set; }
        public Logger Logger { get; set; }

        // reads a release group's barcodes; MusicBrainzBarcodes.GetBarcodes when unset
        public Func<string, IList<string>> BarcodeSource { get; set; }

        // skips the barcode tier while Deezer's public api is refusing lookups
        public DeezerPublicApiGate PublicApi { get; set; } = DeezerPublicApiGate.Default;

        public static readonly TimeSpan BarcodeLookupTimeout = TimeSpan.FromSeconds(15);

        public virtual IndexerPageableRequestChain GetRecentRequests()
        {
            var pageableRequests = new IndexerPageableRequestChain();

            pageableRequests.AddTier(GetRequests($"never gonna give you up"));

            // TODO: this seems to cause problems in some cases, but I have yet to debug further, the above is a basic workaround which should work fine
            /*Dictionary<string, string> data = new()
            {
                { "gateway_input", new JObject()
                    {
                        ["PAGE"] = "channels/explore",
                        ["VERSION"] = "2.3",
                        ["SUPPORT"] = new JObject()
                        {
                            ["grid"] = new JArray()
                            {
                                "channel",
                                "album"
                            },
                            ["horizontal-grid"] = new JArray()
                            {
                                "album"
                            }
                        },
                        ["LANG"] = "us"
                    }.ToString(Newtonsoft.Json.Formatting.None)
                }
            };

            var url = DeezerAPI.Instance!.GetGWUrl("page.get", data);
            var req = new IndexerRequest(url, HttpAccept.Json);
            req.HttpRequest.Method = System.Net.Http.HttpMethod.Post;
            req.HttpRequest.Cookies.Add("sid", DeezerAPI.Instance.Client.SID);

            pageableRequests.Add(new[]
            {
                req
            });*/

            return pageableRequests;
        }

        // Lidarr runs a tier only when every tier before it found nothing, so the later tiers cost nothing for albums the
        // first two find. They cover albums Deezer lists under another title ("Vol. 1" for MusicBrainz's "Volume One"),
        // under another artist name, or only under a query without the artist (most Various Artists compilations).
        public IndexerPageableRequestChain GetSearchRequests(AlbumSearchCriteria searchCriteria)
        {
            var chain = new IndexerPageableRequestChain();

            var artist = searchCriteria.ArtistQuery;
            var title = searchCriteria.AlbumTitle;
            var minTrackCount = GetMinTrackCount(searchCriteria);
            var maxTrackCount = GetMaxTrackCount(searchCriteria);
            var album = searchCriteria.Albums is { Count: 1 } ? searchCriteria.Albums[0] : null;

            chain.AddTier(GetRequests($"artist:\"{artist}\" album:\"{searchCriteria.AlbumQuery}\"", artist, title, minTrackCount, maxTrackCount: maxTrackCount));
            chain.AddTier(GetRequests($"{artist} {searchCriteria.AlbumQuery}", artist, title, minTrackCount, maxTrackCount: maxTrackCount));

            // the titles of the album's other MusicBrainz releases, which often match Deezer's spelling of it
            var alternateTitles = GetAlternateTitles(album, title);
            if (alternateTitles.Count > 0)
            {
                chain.AddTier();
                foreach (var alternateTitle in alternateTitles)
                {
                    chain.Add(GetRequests($"{artist} {alternateTitle}", artist, alternateTitle, minTrackCount, maxPages: 1, reportAlbumAs: title, maxTrackCount: maxTrackCount));
                }
            }

            // the album's barcodes; each lookup is its own pageable request, since Lidarr stops paging a request at the
            // first page that isn't full
            if (!string.IsNullOrWhiteSpace(album?.ForeignAlbumId) && !PublicApi.IsPaused)
            {
                chain.AddTier();
                for (var i = 0; i < MaxBarcodeLookups; i++)
                {
                    chain.Add(GetBarcodeRequest(i, album.ForeignAlbumId, artist, title));
                }
            }

            chain.AddTier(GetRequests(searchCriteria.AlbumQuery, artist, title, minTrackCount, maxPages: 1, isFallback: true, maxTrackCount: maxTrackCount));

            return chain;
        }

        // distinct by normalized spelling, so "Volume One" and "Volume one" don't both run
        private List<string> GetAlternateTitles(Album album, string title)
        {
            try
            {
                var searched = DeezerResultFilter.Normalize(title);
                var titles = album?.AlbumReleases?.Value?
                    .Select(r => r.Title)
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Select(t => t.Trim())
                    .GroupBy(DeezerResultFilter.Normalize)
                    .Where(g => g.Key.Length > 0 && g.Key != searched)
                    .Select(g => g.First())
                    .Take(MaxAlternateTitles)
                    .ToList();

                return titles ?? new List<string>();
            }
            catch (Exception ex)
            {
                Logger?.Debug(ex, "Couldn't read the release titles of {0}", title);
                return new List<string>();
            }
        }

        // runs only when Lidarr reaches the barcode tier: the first slot asks MusicBrainz for the barcodes, and every
        // slot past the last barcode yields nothing. So does every slot after the public api refuses a lookup.
        private IEnumerable<IndexerRequest> GetBarcodeRequest(int index, string releaseGroupId, string artist, string title)
        {
            if (PublicApi.IsPaused)
            {
                yield break;
            }

            _barcodeForms ??= LoadBarcodeForms(releaseGroupId, title);
            if (index >= _barcodeForms.Count)
            {
                yield break;
            }

            var url = DeezerAPI.Instance!.GetPublicUrl($"album/upc:{_barcodeForms[index]}");
            var request = new DeezerSearchRequest(url, HttpAccept.Json, artist, title, null, false)
            {
                IsBarcodeLookup = true,
                ReportArtistAs = artist,
                ReportAlbumAs = title
            };

            // an error status is the gate's to judge; Lidarr's http client would throw it as an indexer failure
            request.HttpRequest.SuppressHttpError = true;

            // a public api that hangs shouldn't hold the search for Lidarr's full timeout
            request.HttpRequest.RequestTimeout = BarcodeLookupTimeout;
            yield return request;
        }

        private IList<string> LoadBarcodeForms(string releaseGroupId, string title)
        {
            try
            {
                var forms = (BarcodeSource ?? MusicBrainzBarcodes.GetBarcodes)(releaseGroupId)
                    .SelectMany(MusicBrainzBarcodes.LookupForms)
                    .Distinct()
                    .Take(MaxBarcodeLookups)
                    .ToList();

                Logger?.Debug("Looking up '{0}' on Deezer by {1} barcode forms from MusicBrainz", title, forms.Count);
                return forms;
            }
            catch (Exception ex)
            {
                // MusicBrainz being slow or down only skips this tier
                Logger?.Debug(ex, "Couldn't read the barcodes of '{0}' from MusicBrainz", title);
                return Array.Empty<string>();
            }
        }

        // the shortest MusicBrainz release of the searched album, so the parser can skip the title-track single Deezer
        // lists under the same name; null when Lidarr is searching several albums or has no release data
        private int? GetMinTrackCount(AlbumSearchCriteria searchCriteria)
        {
            try
            {
                if (searchCriteria.Albums is not { Count: 1 })
                    return null;

                var counts = searchCriteria.Albums[0].AlbumReleases?.Value?
                    .Select(r => r.TrackCount)
                    .Where(c => c > 0)
                    .ToList();

                return counts is { Count: > 0 } ? counts.Min() : null;
            }
            catch (Exception ex)
            {
                Logger?.Debug(ex, "Couldn't read the release track counts for {0}", searchCriteria);
                return null;
            }
        }

        // the longest MusicBrainz release of a searched single or EP, so the parser can skip the album Deezer lists under
        // the same name. A search for MILEY's 2-track single "Can't Be Tamed" returned the 12-track album, which Lidarr
        // imported over the album it already had. Null for albums, whose Deezer editions can have many bonus tracks.
        private int? GetMaxTrackCount(AlbumSearchCriteria searchCriteria)
        {
            try
            {
                if (searchCriteria.Albums is not { Count: 1 })
                    return null;

                var album = searchCriteria.Albums[0];
                if (!string.Equals(album.AlbumType, "Single", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(album.AlbumType, "EP", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                var counts = album.AlbumReleases?.Value?
                    .Select(r => r.TrackCount)
                    .Where(c => c > 0)
                    .ToList();

                return counts is { Count: > 0 } ? counts.Max() : null;
            }
            catch (Exception ex)
            {
                Logger?.Debug(ex, "Couldn't read the release track counts for {0}", searchCriteria);
                return null;
            }
        }

        public IndexerPageableRequestChain GetSearchRequests(ArtistSearchCriteria searchCriteria)
        {
            var chain = new IndexerPageableRequestChain();

            chain.AddTier(GetRequests($"artist:\"{searchCriteria.ArtistQuery}\"", searchCriteria.ArtistQuery));
            chain.AddTier(GetRequests(searchCriteria.ArtistQuery, searchCriteria.ArtistQuery, isFallback: true));

            return chain;
        }

        // searchedArtist, searchedAlbum and minTrackCount let the parser drop unrelated results before it looks up their
        // album pages
        private IEnumerable<IndexerRequest> GetRequests(string searchParameters, string searchedArtist = null, string searchedAlbum = null, int? minTrackCount = null, bool isFallback = false, int maxPages = MaxPages, string reportAlbumAs = null, int? maxTrackCount = null)
        {
            DeezerAPI.Instance?.TryUpdateToken();

            for (var page = 0; page < maxPages; page++)
            {
                JObject data = new()
                {
                    ["query"] = searchParameters,
                    ["start"] = $"{page * PageSize}",
                    ["nb"] = $"{PageSize}",
                    ["output"] = "ALBUM",
                    ["filter"] = "ALL",
                };

                var url = DeezerAPI.Instance!.GetGWUrl("search.music");
                var req = new DeezerSearchRequest(url, HttpAccept.Json, searchedArtist, searchedAlbum, minTrackCount, isFallback)
                {
                    ReportAlbumAs = reportAlbumAs,
                    MaxTrackCount = maxTrackCount
                };
                req.HttpRequest.SetContent(data.ToString(Newtonsoft.Json.Formatting.None));
                req.HttpRequest.Method = System.Net.Http.HttpMethod.Post;
                req.HttpRequest.Cookies.Add("sid", DeezerAPI.Instance.Client.SID);
                yield return req;
            }
        }
    }
}
