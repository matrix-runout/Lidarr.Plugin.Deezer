using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using NzbDrone.Common.Http;
using NzbDrone.Core.Download.Clients.Deezer;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Deezer;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Music;
using Shouldly;

namespace Lidarr.Plugin.Deezer.Test
{
    // "Best of Moody Recordings, Volume One" (MusicBrainz) is "Best Of Moody Recordings, Vol. 1" on Deezer (album 6892476),
    // and Deezer's search finds nothing for "Various Artists Best of Moody Recordings, Volume One"
    public class ExpandedAlbumSearchTests
    {
        private const string LidarrTitle = "Best of Moody Recordings, Volume One";
        private const string DeezerTitle = "Best Of Moody Recordings, Vol. 1";
        private const string ReleaseGroupId = "f74d5209-4155-4284-b606-481fad2bb04f";

        private static AlbumSearchCriteria Criteria(params string[] releaseTitles)
        {
            var album = new Album
            {
                Title = LidarrTitle,
                ForeignAlbumId = ReleaseGroupId,
                AlbumReleases = releaseTitles.Select(t => new AlbumRelease { Title = t, TrackCount = 10 }).ToList()
            };

            return new AlbumSearchCriteria
            {
                Artist = new Artist { Name = "Various Artists" },
                AlbumTitle = LidarrTitle,
                Albums = new List<Album> { album }
            };
        }

        private static DeezerRequestGenerator Generator(Func<string, IList<string>> barcodes = null)
        {
            return new DeezerRequestGenerator { BarcodeSource = barcodes ?? (_ => new List<string> { "811868319896" }) };
        }

        private static string Query(IndexerRequest request)
        {
            return JObject.Parse(Encoding.UTF8.GetString(request.HttpRequest.ContentData))["query"]!.ToString();
        }

        private static List<IndexerRequest> Requests(IndexerPageableRequestChain chain, int tier)
        {
            return chain.GetTier(tier).SelectMany(p => p).ToList();
        }

        [Fact]
        public void TiersRunFromStrictestToLoosest()
        {
            var chain = Generator().GetSearchRequests(Criteria(LidarrTitle, DeezerTitle));

            chain.Tiers.ShouldBe(5);
            Query(Requests(chain, 0)[0]).ShouldBe($"artist:\"Various Artists\" album:\"{LidarrTitle}\"");
            Query(Requests(chain, 1)[0]).ShouldBe($"Various Artists {LidarrTitle}");
            Query(Requests(chain, 2).Single()).ShouldBe($"Various Artists {DeezerTitle}");
            Requests(chain, 3).Select(r => r.Url.FullUri).ShouldBe(new[]
            {
                "https://api.deezer.com/album/upc:811868319896",
                "https://api.deezer.com/album/upc:0811868319896"
            });
            Query(Requests(chain, 4).Single()).ShouldBe(LidarrTitle);
        }

        [Fact]
        public void OnlyTheLastTierIsTheFallback()
        {
            var chain = Generator().GetSearchRequests(Criteria(LidarrTitle, DeezerTitle));

            for (var tier = 0; tier < chain.Tiers; tier++)
            {
                Requests(chain, tier).Cast<DeezerSearchRequest>().ShouldAllBe(r => r.IsFallback == (tier == chain.Tiers - 1));
            }
        }

        [Fact]
        public void AlternateTitleResultsAreReportedUnderLidarrsTitle()
        {
            var request = (DeezerSearchRequest)Requests(Generator().GetSearchRequests(Criteria(DeezerTitle)), 2).Single();

            request.SearchedAlbum.ShouldBe(DeezerTitle);
            request.ReportAlbumAs.ShouldBe(LidarrTitle);
        }

        [Fact]
        public void ReleaseTitlesSpelledLikeTheAlbumAddNoTier()
        {
            var chain = Generator().GetSearchRequests(Criteria(LidarrTitle, "Best Of Moody Recordings, Volume One"));

            chain.Tiers.ShouldBe(4);
            Requests(chain, 2).ShouldAllBe(r => ((DeezerSearchRequest)r).IsBarcodeLookup);
        }

        [Fact]
        public void MusicBrainzIsOnlyAskedWhenTheBarcodeTierRuns()
        {
            var calls = 0;
            var chain = Generator(_ =>
            {
                calls++;
                return new List<string> { "811868319896" };
            }).GetSearchRequests(Criteria(DeezerTitle));

            calls.ShouldBe(0);

            Requests(chain, 3).Count.ShouldBe(2);
            calls.ShouldBe(1);
        }

        [Fact]
        public void BarcodeTierIsEmptyWhenMusicBrainzFails()
        {
            var chain = Generator(_ => throw new System.Net.Http.HttpRequestException("503")).GetSearchRequests(Criteria(DeezerTitle));

            Requests(chain, 3).ShouldBeEmpty();
        }

        [Fact]
        public void SearchesForSeveralAlbumsKeepTheOriginalTiers()
        {
            var criteria = Criteria(DeezerTitle);
            criteria.Albums.Add(new Album { Title = "Other", ForeignAlbumId = "x" });

            Generator().GetSearchRequests(criteria).Tiers.ShouldBe(3);
        }

        private const string PublicAlbum = @"{""id"":6892476,""title"":""Best Of Moody Recordings, Vol. 1"",""upc"":""811868319896"",
            ""nb_tracks"":10,""release_date"":""2013-09-08"",""explicit_content_lyrics"":0,""explicit_content_cover"":2,
            ""contributors"":[{""id"":5080,""name"":""Various Artists""}],""artist"":{""id"":5080,""name"":""Various Artists""}}";

        [Fact]
        public void ParsesAPublicAlbumPage()
        {
            var album = DeezerParser.ParseBarcodeResponse(PublicAlbum).Data.Single();

            album.AlbumId.ShouldBe("6892476");
            album.AlbumTitle.ShouldBe(DeezerTitle);
            album.ArtistName.ShouldBe("Various Artists");
            album.Artists.Single().ArtistName.ShouldBe("Various Artists");
            album.TrackCount.ShouldBe("10");
            album.DigitalReleaseDate.ShouldBe("2013-09-08");
            album.Explicit.ShouldBeFalse();
        }

        [Theory]
        [InlineData(@"{""error"":{""type"":""DataException"",""message"":""no data"",""code"":800}}")]
        [InlineData("not json")]
        public void AnUnknownBarcodeIsNoResult(string content)
        {
            DeezerParser.ParseBarcodeResponse(content).Data.ShouldBeEmpty();
        }

        private static IList<DeezerGwAlbum> Filter(DeezerSearchRequest request, params DeezerGwAlbum[] results)
        {
            var response = new IndexerResponse(request, new HttpResponse(request.HttpRequest, new HttpHeader(), string.Empty));
            return new DeezerParser().FilterSearchResults(response, results.ToList());
        }

        private static DeezerGwAlbum Result(string title, string artist = "Various Artists")
        {
            return new DeezerGwAlbum { AlbumId = "1", AlbumTitle = title, ArtistName = artist, TrackCount = "10" };
        }

        [Fact]
        public void BarcodeMatchesAreReportedUnderLidarrsNames()
        {
            var request = new DeezerSearchRequest("https://api.deezer.com/album/upc:811868319896", HttpAccept.Json, "Various Artists", LidarrTitle, null, false)
            {
                IsBarcodeLookup = true,
                ReportArtistAs = "Various Artists",
                ReportAlbumAs = LidarrTitle
            };

            var kept = Filter(request, Result(DeezerTitle, "Artistes Variés")).Single();

            kept.AlbumTitle.ShouldBe(LidarrTitle);
            kept.ArtistName.ShouldBe("Various Artists");
        }

        [Fact]
        public void OnlyExactAlternateTitleMatchesAreReportedUnderLidarrsTitle()
        {
            var request = new DeezerSearchRequest("https://www.deezer.com/ajax/gw-light.php", HttpAccept.Json, "Various Artists", DeezerTitle, 10, false)
            {
                ReportAlbumAs = LidarrTitle
            };

            var kept = Filter(request, Result("Best of Moody Recordings Vol 1"), Result("Best Of Moody Recordings Vol 2"));

            // volume 2 passes the fuzzy title filter, but must not be passed off as volume one
            kept.Select(r => r.AlbumTitle).ShouldBe(new[] { LidarrTitle, "Best Of Moody Recordings Vol 2" });
        }

        [Fact]
        public void TheLastTierKeepsOnlyAlbumsTitledLikeTheSearchWhenNoneAreByTheArtist()
        {
            var request = new DeezerSearchRequest("https://www.deezer.com/ajax/gw-light.php", HttpAccept.Json, "Some Artist", "Hybrid Theory", 12, true);

            var kept = Filter(request, Result("Hybrid Theory", "Other Name"), Result("Meteora", "Other Name"));

            kept.Select(r => r.AlbumTitle).ShouldBe(new[] { "Hybrid Theory" });
        }

        [Fact]
        public void EarlierTiersComeBackEmptyWhenNoneAreByTheArtist()
        {
            var request = new DeezerSearchRequest("https://www.deezer.com/ajax/gw-light.php", HttpAccept.Json, "Some Artist", "Hybrid Theory", 12, false);

            Filter(request, Result("Hybrid Theory", "Other Name")).ShouldBeEmpty();
        }

        [Fact]
        public void BarcodesComeDigitalFirstAndOnce()
        {
            const string json = @"{""releases"":[
                {""barcode"":""111111111111"",""media"":[{""format"":""CD""}]},
                {""barcode"":"""",""media"":[{""format"":""Digital Media""}]},
                {""barcode"":null,""media"":[]},
                {""barcode"":""811868319896"",""media"":[{""format"":""Digital Media""}]},
                {""barcode"":""not a barcode"",""media"":[]},
                {""barcode"":""111111111111"",""media"":[{""format"":""Vinyl""}]}]}";

            MusicBrainzBarcodes.ParseBarcodes(json).ShouldBe(new[] { "811868319896", "111111111111" });
        }

        [Theory]
        [InlineData("811868319896", new[] { "811868319896", "0811868319896" })]
        [InlineData("0811868319896", new[] { "0811868319896", "811868319896" })]
        [InlineData("5099902987422", new[] { "5099902987422" })]
        public void BarcodesAreLookedUpInBothForms(string barcode, string[] forms)
        {
            MusicBrainzBarcodes.LookupForms(barcode).ShouldBe(forms);
        }
    }
}
