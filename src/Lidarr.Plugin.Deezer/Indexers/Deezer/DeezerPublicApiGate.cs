using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NLog;
using NzbDrone.Common.Http;

namespace NzbDrone.Core.Indexers.Deezer
{
    // Guards the barcode tier's lookups on Deezer's public api (api.deezer.com), which Deezer is closing to
    // unauthenticated callers in January 2027. A barcode lookup is an extra way to find an album, so whatever the public
    // api does must not reach Lidarr as an indexer failure: Lidarr would stop the search before the last tier and pause
    // the indexer for every other search. Once a lookup is refused, the tier is skipped for an hour, so a closed api
    // costs one request an hour instead of up to twelve per search.
    public class DeezerPublicApiGate
    {
        public static readonly DeezerPublicApiGate Default = new();

        public static readonly TimeSpan PauseDuration = TimeSpan.FromHours(1);

        // "no data": the public api's answer for a barcode it doesn't know, which is no result and not a refusal
        private const int NoDataErrorCode = 800;

        private long _pausedUntilTicks;
        private int _warned;

        public Func<DateTime> Clock { get; init; } = () => DateTime.UtcNow;

        public bool IsPaused => Clock().Ticks < Interlocked.Read(ref _pausedUntilTicks);

        public async Task<IndexerResponse> Fetch(IndexerRequest request, Func<Task<IndexerResponse>> send, Logger logger = null)
        {
            if (IsPaused)
            {
                return Empty(request);
            }

            try
            {
                var response = await send();
                if (IsRefusal(response.HttpResponse.StatusCode, response.Content))
                {
                    // the body goes no further: the parser would read any object with an id as an album
                    Pause(logger, $"HTTP {(int)response.HttpResponse.StatusCode}");
                    return Empty(request);
                }

                // the api is answering again, so the next refusal is worth a warning
                Interlocked.Exchange(ref _warned, 0);
                return response;
            }
            catch (Exception ex)
            {
                Pause(logger, ex.Message);
                return Empty(request);
            }
        }

        // anything other than an album or "no data" means the public api isn't answering barcode lookups
        public static bool IsRefusal(HttpStatusCode status, string content)
        {
            if ((int)status >= 400)
            {
                return true;
            }

            JObject json;
            try
            {
                json = JObject.Parse(content ?? string.Empty);
            }
            catch (JsonException)
            {
                return true;
            }

            var error = json["error"];
            if (error == null || error.Type == JTokenType.Null)
            {
                // an album has a numeric id and a title; any other object is some other service's answer
                // (Json.NET reads a title that looks like a timestamp as a date)
                return json["id"]?.Type != JTokenType.Integer || json["title"]?.Type is not (JTokenType.String or JTokenType.Date);
            }

            var code = error.Type == JTokenType.Object ? error["code"] : null;
            return code?.Type != JTokenType.Integer || code.Value<int>() != NoDataErrorCode;
        }

        private void Pause(Logger logger, string reason)
        {
            Interlocked.Exchange(ref _pausedUntilTicks, (Clock() + PauseDuration).Ticks);

            const string message = "Deezer's public API didn't answer a barcode lookup ({0}), so the plugin is skipping barcode lookups for an hour. Searches by artist and title aren't affected. If this keeps happening: Deezer is closing this API to unauthenticated callers in January 2027.";
            if (Interlocked.Exchange(ref _warned, 1) == 0)
            {
                logger?.Warn(message, reason);
            }
            else
            {
                logger?.Debug(message, reason);
            }
        }

        // an empty body parses as no result
        private static IndexerResponse Empty(IndexerRequest request)
        {
            return new IndexerResponse(request, new HttpResponse(request.HttpRequest, new HttpHeader(), string.Empty));
        }
    }
}
