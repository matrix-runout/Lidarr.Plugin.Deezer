using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using NzbDrone.Common.Http;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Deezer;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Music;
using Shouldly;

namespace Lidarr.Plugin.Deezer.Test
{
    // Deezer is closing its public api to unauthenticated callers in January 2027. The barcode tier is the plugin's only
    // use of it, and it has to fail without Lidarr counting an indexer failure.
    public class PublicApiGateTests
    {
        private const string NoData = @"{""error"":{""type"":""DataException"",""message"":""no data"",""code"":800}}";
        private const string Album = @"{""id"":6892476,""title"":""Best Of Moody Recordings, Vol. 1""}";

        private static DeezerSearchRequest BarcodeRequest()
        {
            return new DeezerSearchRequest("https://api.deezer.com/album/upc:811868319896", HttpAccept.Json, "Various Artists", "Title", null, false)
            {
                IsBarcodeLookup = true
            };
        }

        private static IndexerResponse Response(IndexerRequest request, HttpStatusCode status, string content)
        {
            return new IndexerResponse(request, new HttpResponse(request.HttpRequest, new HttpHeader(), content, status));
        }

        [Theory]
        [InlineData(HttpStatusCode.OK, Album)]
        [InlineData(HttpStatusCode.OK, NoData)]
        [InlineData(HttpStatusCode.OK, @"{""id"":6892476,""title"":""2020-01-01T00:00:00Z""}")]
        public void AnAlbumOrAnUnknownBarcodeIsNotARefusal(HttpStatusCode status, string content)
        {
            DeezerPublicApiGate.IsRefusal(status, content).ShouldBeFalse();
        }

        [Theory]
        [InlineData(HttpStatusCode.Unauthorized, "")]
        [InlineData(HttpStatusCode.Forbidden, Album)]
        [InlineData(HttpStatusCode.NotFound, "")]
        [InlineData(HttpStatusCode.Gone, "")]
        [InlineData(HttpStatusCode.TooManyRequests, "")]
        [InlineData(HttpStatusCode.ServiceUnavailable, "")]
        [InlineData(HttpStatusCode.OK, "")]
        [InlineData(HttpStatusCode.OK, null)]
        [InlineData(HttpStatusCode.OK, "<html>developers.deezer.com is closed</html>")]
        [InlineData(HttpStatusCode.OK, "[]")]
        [InlineData(HttpStatusCode.OK, @"{""error"":{""type"":""OAuthException"",""message"":""An active access token must be used"",""code"":200}}")]
        [InlineData(HttpStatusCode.OK, @"{""error"":{""type"":""Exception"",""message"":""Quota limit exceeded"",""code"":4}}")]
        [InlineData(HttpStatusCode.OK, @"{""error"":""closed""}")]
        [InlineData(HttpStatusCode.OK, "{}")]
        [InlineData(HttpStatusCode.OK, @"{""id"":4012,""status"":""closed""}")]
        [InlineData(HttpStatusCode.OK, @"{""id"":""req-8f3a"",""message"":""This API is closed""}")]
        public void AnythingElseIsARefusal(HttpStatusCode status, string content)
        {
            DeezerPublicApiGate.IsRefusal(status, content).ShouldBeTrue();
        }

        [Fact]
        public async Task AnAnsweredLookupIsPassedThrough()
        {
            var gate = new DeezerPublicApiGate();
            var request = BarcodeRequest();

            var response = await gate.Fetch(request, () => Task.FromResult(Response(request, HttpStatusCode.OK, Album)));

            response.Content.ShouldBe(Album);
            gate.IsPaused.ShouldBeFalse();
        }

        [Fact]
        public async Task ARefusedLookupIsNoResultAndPausesTheTier()
        {
            var gate = new DeezerPublicApiGate();
            var request = BarcodeRequest();

            var response = await gate.Fetch(request, () => Task.FromResult(Response(request, HttpStatusCode.Forbidden, "Forbidden")));

            DeezerParser.ParseBarcodeResponse(response.Content).Data.ShouldBeEmpty();
            gate.IsPaused.ShouldBeTrue();
        }

        [Fact]
        public async Task AnUnreachablePublicApiIsNoResultInsteadOfAnError()
        {
            var gate = new DeezerPublicApiGate();
            var request = BarcodeRequest();

            var response = await gate.Fetch(request, () => throw new System.Net.Http.HttpRequestException("No such host is known."));

            response.Request.ShouldBeSameAs(request);
            DeezerParser.ParseBarcodeResponse(response.Content).Data.ShouldBeEmpty();
            gate.IsPaused.ShouldBeTrue();
        }

        [Fact]
        public async Task NothingIsSentWhilePaused()
        {
            var gate = new DeezerPublicApiGate();
            var request = BarcodeRequest();
            await gate.Fetch(request, () => Task.FromResult(Response(request, HttpStatusCode.Gone, string.Empty)));

            var sent = 0;
            var response = await gate.Fetch(request, () =>
            {
                sent++;
                return Task.FromResult(Response(request, HttpStatusCode.OK, Album));
            });

            sent.ShouldBe(0);
            DeezerParser.ParseBarcodeResponse(response.Content).Data.ShouldBeEmpty();
        }

        [Fact]
        public async Task LookupsResumeAfterThePause()
        {
            var now = new DateTime(2027, 1, 15, 12, 0, 0, DateTimeKind.Utc);
            var gate = new DeezerPublicApiGate { Clock = () => now };
            var request = BarcodeRequest();
            await gate.Fetch(request, () => Task.FromResult(Response(request, HttpStatusCode.Gone, string.Empty)));

            now += DeezerPublicApiGate.PauseDuration - TimeSpan.FromSeconds(1);
            gate.IsPaused.ShouldBeTrue();

            now += TimeSpan.FromSeconds(1);
            gate.IsPaused.ShouldBeFalse();

            var response = await gate.Fetch(request, () => Task.FromResult(Response(request, HttpStatusCode.OK, Album)));
            response.Content.ShouldBe(Album);
            gate.IsPaused.ShouldBeFalse();
        }

        private static AlbumSearchCriteria Criteria()
        {
            var album = new Album
            {
                Title = "Title",
                ForeignAlbumId = "f74d5209-4155-4284-b606-481fad2bb04f",
                AlbumReleases = new List<AlbumRelease> { new AlbumRelease { Title = "Title", TrackCount = 10 } }
            };

            return new AlbumSearchCriteria
            {
                Artist = new Artist { Name = "Various Artists" },
                AlbumTitle = "Title",
                Albums = new List<Album> { album }
            };
        }

        private static List<IndexerRequest> Requests(IndexerPageableRequestChain chain, int tier)
        {
            return chain.GetTier(tier).SelectMany(p => p).ToList();
        }

        [Fact]
        public void BarcodeLookupsDontThrowOnAnErrorStatus()
        {
            var generator = new DeezerRequestGenerator
            {
                BarcodeSource = _ => new List<string> { "811868319896" },
                PublicApi = new DeezerPublicApiGate()
            };

            var lookups = Requests(generator.GetSearchRequests(Criteria()), 2);

            lookups.ShouldNotBeEmpty();
            lookups.ShouldAllBe(r => r.HttpRequest.SuppressHttpError);
        }

        [Fact]
        public async Task APausedGateLeavesOutTheBarcodeTierAndMusicBrainz()
        {
            var gate = new DeezerPublicApiGate();
            var request = BarcodeRequest();
            await gate.Fetch(request, () => Task.FromResult(Response(request, HttpStatusCode.Gone, string.Empty)));

            var musicBrainzCalls = 0;
            var generator = new DeezerRequestGenerator
            {
                BarcodeSource = _ =>
                {
                    musicBrainzCalls++;
                    return new List<string> { "811868319896" };
                },
                PublicApi = gate
            };

            var chain = generator.GetSearchRequests(Criteria());

            // the two artist-and-title tiers and the title-only tier
            chain.Tiers.ShouldBe(3);
            Enumerable.Range(0, chain.Tiers).SelectMany(t => Requests(chain, t)).ShouldAllBe(r => !((DeezerSearchRequest)r).IsBarcodeLookup);
            musicBrainzCalls.ShouldBe(0);
        }

        [Fact]
        public async Task ARefusalDuringASearchSkipsItsRemainingBarcodes()
        {
            var gate = new DeezerPublicApiGate();
            var generator = new DeezerRequestGenerator
            {
                BarcodeSource = _ => new List<string> { "811868319896", "602537347377" },
                PublicApi = gate
            };

            // Lidarr reads a tier's requests one at a time, fetching each before it asks for the next
            var sent = 0;
            foreach (var pageable in generator.GetSearchRequests(Criteria()).GetTier(2))
            {
                foreach (var request in pageable)
                {
                    sent++;
                    await gate.Fetch(request, () => Task.FromResult(Response(request, HttpStatusCode.Gone, string.Empty)));
                }
            }

            sent.ShouldBe(1);
        }
    }
}
