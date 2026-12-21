using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Moq;
using NLog;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Download.Clients.Deezer;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Deezer;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Music;
using NzbDrone.Core.Parser;
using Shouldly;

namespace Lidarr.Plugin.Deezer.Test
{
    // These drive the real Deezer indexer, HttpIndexerBase.FetchReleases, generator, gate and parser; only IHttpClient
    // (the HTTP boundary) and the MusicBrainz barcode source are faked. Each search gets its own gate.
    public class PublicApiGateSearchTests
    {
        private const string EmptySearch = @"{""error"":[],""results"":{""data"":[],""total"":0}}";

        private class TestDeezer : NzbDrone.Core.Indexers.Deezer.Deezer
        {
            public TestDeezer(IHttpClient http, IIndexerStatusService status)
                : base(Mock.Of<IDeezerProxy>(), Mock.Of<IEventAggregator>(), http, status, Mock.Of<IConfigService>(), Mock.Of<IParsingService>(), LogManager.CreateNullLogger())
            {
            }

            public override IIndexerRequestGenerator GetRequestGenerator()
            {
                var generator = (DeezerRequestGenerator)base.GetRequestGenerator();
                generator.BarcodeSource = _ => new List<string> { "811868319896", "602537347377" };
                return generator;
            }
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

        // runs one album search; publicApi answers api.deezer.com the way Lidarr's HttpClient would hand it back
        private static async Task<(Mock<IIndexerStatusService> Status, List<string> Urls)> Search(Func<HttpRequest, HttpResponse> publicApi)
        {
            var urls = new List<string>();
            var http = new Mock<IHttpClient>();
            http.Setup(h => h.ExecuteAsync(It.IsAny<HttpRequest>())).Returns<HttpRequest>(request =>
            {
                urls.Add(request.Url.FullUri);
                if (request.Url.Host != "api.deezer.com")
                {
                    return Task.FromResult(new HttpResponse(request, new HttpHeader(), EmptySearch));
                }

                var response = publicApi(request);

                // what NzbDrone.Common.Http.HttpClient.ExecuteAsync does with an error status
                if (!request.SuppressHttpError && response.HasHttpError)
                {
                    throw new HttpException(request, response);
                }

                return Task.FromResult(response);
            });

            var status = new Mock<IIndexerStatusService>();
            var indexer = new TestDeezer(http.Object, status.Object)
            {
                Definition = new IndexerDefinition { Id = 1, Name = "Deezer", Settings = new DeezerIndexerSettings() },
                PublicApi = new DeezerPublicApiGate()
            };

            (await indexer.Fetch(Criteria())).ShouldBeEmpty();

            return (status, urls);
        }

        private static void ShouldNotHaveFailedTheIndexer((Mock<IIndexerStatusService> Status, List<string> Urls) run)
        {
            run.Status.Verify(s => s.RecordFailure(It.IsAny<int>(), It.IsAny<TimeSpan>()), Times.Never);
            run.Status.Verify(s => s.RecordConnectionFailure(It.IsAny<int>()), Times.Never);
            run.Status.Verify(s => s.RecordSuccess(1), Times.Once);

            // one barcode lookup, then the title-only tier still ran
            run.Urls.Count(u => u.Contains("api.deezer.com")).ShouldBe(1);
            run.Urls.Count(u => !u.Contains("api.deezer.com")).ShouldBe(3);
            run.Urls.Last().ShouldNotContain("api.deezer.com");
        }

        [Fact]
        public async Task Control_UnknownBarcodesRunEveryLookupAndDontFail()
        {
            var run = await Search(r => new HttpResponse(r, new HttpHeader(), @"{""error"":{""type"":""DataException"",""message"":""no data"",""code"":800}}"));

            run.Status.Verify(s => s.RecordFailure(It.IsAny<int>(), It.IsAny<TimeSpan>()), Times.Never);
            run.Status.Verify(s => s.RecordSuccess(1), Times.Once);
            run.Urls.Count(u => u.Contains("api.deezer.com")).ShouldBeGreaterThan(1);
        }

        [Fact]
        public async Task ConnectionRefused()
        {
            ShouldNotHaveFailedTheIndexer(await Search(_ => throw new System.Net.Http.HttpRequestException("Connection refused")));
        }

        [Fact]
        public async Task Timeout()
        {
            ShouldNotHaveFailedTheIndexer(await Search(_ => throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.")));
        }

        [Theory]
        [InlineData(HttpStatusCode.Forbidden, "<html>Forbidden</html>")]
        [InlineData(HttpStatusCode.Unauthorized, "")]
        [InlineData(HttpStatusCode.TooManyRequests, "")]
        [InlineData(HttpStatusCode.Gone, @"{""error"":{""type"":""OAuthException"",""message"":""An active access token must be used"",""code"":200}}")]
        [InlineData(HttpStatusCode.OK, "<html>login</html>")]
        [InlineData(HttpStatusCode.OK, "")]
        [InlineData(HttpStatusCode.OK, "null")]
        [InlineData(HttpStatusCode.OK, @"{""error"":{""type"":""OAuthException"",""message"":""An active access token must be used"",""code"":200}}")]
        public async Task Refusals(HttpStatusCode status, string body)
        {
            ShouldNotHaveFailedTheIndexer(await Search(r => new HttpResponse(r, new HttpHeader(), body, status)));
        }

        // an API gateway's error body with its own "id" and no "error" key (a request or problem id)
        [Theory]
        [InlineData(HttpStatusCode.Forbidden, @"{""id"":""req-8f3a"",""message"":""Forbidden""}")]
        [InlineData(HttpStatusCode.Unauthorized, @"{""id"":""urn:problem:unauthorized"",""title"":""Unauthorized"",""status"":401}")]
        public async Task ARefusalWhoseJsonBodyHasAnId(HttpStatusCode status, string body)
        {
            ShouldNotHaveFailedTheIndexer(await Search(r => new HttpResponse(r, new HttpHeader(), body, status)));
        }

        [Fact]
        public async Task A200WhoseJsonBodyHasANonAlbumId()
        {
            ShouldNotHaveFailedTheIndexer(await Search(r => new HttpResponse(r, new HttpHeader(), @"{""id"":""req-8f3a"",""message"":""This API is closed""}")));
        }

        // a body with no content at all, as the dispatcher can hand back
        [Fact]
        public async Task ANullResponseBody()
        {
            ShouldNotHaveFailedTheIndexer(await Search(r => new HttpResponse(r, new HttpHeader(), (byte[])null, HttpStatusCode.Forbidden)));
        }

        // the gate's own empty response through the whole parser, not just ParseBarcodeResponse
        [Fact]
        public async Task TheGatesEmptyResponseParsesToNothingThroughParseResponse()
        {
            var gate = new DeezerPublicApiGate();
            var request = new DeezerSearchRequest("https://api.deezer.com/album/upc:811868319896", HttpAccept.Json, "Various Artists", "Title", null, false)
            {
                IsBarcodeLookup = true,
                ReportArtistAs = "Various Artists",
                ReportAlbumAs = "Title"
            };

            var response = await gate.Fetch(request, () => throw new System.Net.Http.HttpRequestException("refused"));

            new DeezerParser().ParseResponse(response).ShouldBeEmpty();
        }

        // many searches hitting a dead api at once: all get an empty answer, the gate ends up paused
        [Fact]
        public async Task ConcurrentRefusalsAllComeBackEmptyAndPause()
        {
            var gate = new DeezerPublicApiGate();
            var sent = 0;

            var responses = await Task.WhenAll(Enumerable.Range(0, 64).Select(_ => Task.Run(async () =>
            {
                var request = new DeezerSearchRequest("https://api.deezer.com/album/upc:811868319896", HttpAccept.Json, "a", "t", null, false) { IsBarcodeLookup = true };
                return await gate.Fetch(request, async () =>
                {
                    Interlocked.Increment(ref sent);
                    await Task.Yield();
                    throw new System.Net.Http.HttpRequestException("refused");
                });
            })));

            responses.ShouldAllBe(r => r.Content == string.Empty);
            gate.IsPaused.ShouldBeTrue();
            sent.ShouldBeLessThanOrEqualTo(64);
        }

        // a lookup that works in between makes the next refusal a warning again
        [Fact]
        public async Task ARefusalAfterTheApiAnsweredAgainIsWarnedAbout()
        {
            var now = new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);
            var gate = new DeezerPublicApiGate { Clock = () => now };
            var request = new DeezerSearchRequest("https://api.deezer.com/album/upc:811868319896", HttpAccept.Json, "a", "t", null, false) { IsBarcodeLookup = true };

            var target = new NLog.Targets.MemoryTarget { Layout = "${level}" };
            var factory = new LogFactory();
            var config = new NLog.Config.LoggingConfiguration(factory);
            config.AddRuleForAllLevels(target);
            factory.Configuration = config;
            var logger = factory.GetLogger("gate");

            // December: one 503
            await gate.Fetch(request, () => Task.FromResult(new IndexerResponse(request, new HttpResponse(request.HttpRequest, new HttpHeader(), string.Empty, HttpStatusCode.ServiceUnavailable))), logger);

            // an hour later it answers
            now = now.AddHours(2);
            await gate.Fetch(request, () => Task.FromResult(new IndexerResponse(request, new HttpResponse(request.HttpRequest, new HttpHeader(), @"{""error"":{""code"":800}}"))), logger);

            // January: the api closes, and stays closed
            now = new DateTime(2027, 1, 15, 12, 0, 0, DateTimeKind.Utc);
            await gate.Fetch(request, () => Task.FromResult(new IndexerResponse(request, new HttpResponse(request.HttpRequest, new HttpHeader(), string.Empty, HttpStatusCode.Forbidden))), logger);

            now = now.AddHours(2);
            await gate.Fetch(request, () => Task.FromResult(new IndexerResponse(request, new HttpResponse(request.HttpRequest, new HttpHeader(), string.Empty, HttpStatusCode.Forbidden))), logger);

            target.Logs.ShouldBe(new[] { "Warn", "Warn", "Debug" });
        }
    }
}
