using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NLog;
using NzbDrone.Common.Cache;
using NzbDrone.Common.Http;
using NzbDrone.Core.Configuration;
using NzbDrone.Core.Download.Clients.Deezer;
using NzbDrone.Core.Messaging.Events;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using NzbDrone.Plugin.Deezer;
using NzbDrone.Plugin.Deezer.HealthChecks;

namespace NzbDrone.Core.Indexers.Deezer
{
    public class Deezer : HttpIndexerBase<DeezerIndexerSettings>
    {
        public override string Name => "Deezer";
        public override string Protocol => nameof(DeezerDownloadProtocol);
        public override bool SupportsRss => false;
        public override bool SupportsSearch => true;
        public override int PageSize => 100;
        // search requests can page up to 30 times per tier with no other pacing; avoid hammering Deezer's endpoint
        public override TimeSpan RateLimit => TimeSpan.FromSeconds(1);

        // shared by every search, so one refused barcode lookup pauses the tier for all of them
        public DeezerPublicApiGate PublicApi { get; set; } = DeezerPublicApiGate.Default;

        private readonly IDeezerProxy _deezerProxy;
        private readonly IEventAggregator _eventAggregator;

        public Deezer(IDeezerProxy deezerProxy,
            IEventAggregator eventAggregator,
            IHttpClient httpClient,
            IIndexerStatusService indexerStatusService,
            IConfigService configService,
            IParsingService parsingService,
            Logger logger)
            : base(httpClient, indexerStatusService, configService, parsingService, logger)
        {
            _deezerProxy = deezerProxy;
            _eventAggregator = eventAggregator;
        }

        public override IIndexerRequestGenerator GetRequestGenerator()
        {
            DeezerAPI.Instance?.CheckAndSetARL(Settings.Arl);

            return new DeezerRequestGenerator()
            {
                Settings = Settings,
                Logger = _logger,
                PublicApi = PublicApi
            };
        }

        // a barcode lookup goes to Deezer's public api, which must never fail the search or pause the indexer
        protected override Task<IndexerResponse> FetchIndexerResponse(IndexerRequest request)
        {
            if (request is DeezerSearchRequest { IsBarcodeLookup: true })
            {
                return PublicApi.Fetch(request, () => base.FetchIndexerResponse(request), _logger);
            }

            return base.FetchIndexerResponse(request);
        }

        // runs once per search, on the results of every page and request, after Lidarr sets the indexer's priority
        protected override IList<ReleaseInfo> CleanupReleases(IEnumerable<ReleaseInfo> releases, bool isRecent = false)
        {
            return DeezerParser.RankSearchedTitleFirst(base.CleanupReleases(releases, isRecent));
        }

        public override IParseIndexerResponse GetParser()
        {
            return new DeezerParser()
            {
                Settings = Settings,
                Logger = _logger,
                OnArlRejected = () => _eventAggregator.PublishEvent(new DeezerArlRejectedEvent())
            };
        }
    }
}
