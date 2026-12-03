using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Http;
using NzbDrone.Core.Download.Clients.Deezer;
using NzbDrone.Core.Download.Clients.Deezer.Queue;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Deezer;
using NzbDrone.Core.IndexerSearch.Definitions;
using NzbDrone.Core.Music;
using Shouldly;

namespace Lidarr.Plugin.Deezer.Test
{
    // A search for MILEY's 2-track single "Can't Be Tamed" (MusicBrainz releases of 1 to 5 tracks) returned the 12-track
    // album, which Lidarr imported over the album it already had, five times.
    public class TrackCountRangeTests
    {
        private static AlbumSearchCriteria Criteria(string albumType, params int[] releaseTrackCounts)
        {
            var album = new Album
            {
                Title = "Can't Be Tamed",
                AlbumType = albumType,
                AlbumReleases = releaseTrackCounts.Select(c => new AlbumRelease { Title = "Can't Be Tamed", TrackCount = c }).ToList()
            };

            return new AlbumSearchCriteria
            {
                Artist = new Artist { Name = "MILEY" },
                AlbumTitle = album.Title,
                Albums = new List<Album> { album }
            };
        }

        private static IEnumerable<DeezerSearchRequest> SearchRequests(AlbumSearchCriteria criteria)
        {
            var chain = new DeezerRequestGenerator { BarcodeSource = _ => new List<string>() }.GetSearchRequests(criteria);
            return Enumerable.Range(0, chain.Tiers).SelectMany(t => chain.GetTier(t).SelectMany(p => p)).OfType<DeezerSearchRequest>();
        }

        [Theory]
        [InlineData("Single")]
        [InlineData("EP")]
        public void SinglesAndEpsAreLimitedToTheirLongestRelease(string albumType)
        {
            SearchRequests(Criteria(albumType, 1, 2, 5)).Where(r => !r.IsBarcodeLookup).ShouldAllBe(r => r.MaxTrackCount == 5);
        }

        [Fact]
        public void AlbumsHaveNoLimit()
        {
            // a Deezer deluxe edition can have many more tracks than any MusicBrainz release
            SearchRequests(Criteria("Album", 12, 13)).ShouldAllBe(r => r.MaxTrackCount == null);
        }

        [Theory]
        [InlineData(5, "12", false)]
        [InlineData(5, "10", true)]
        [InlineData(4, "10", false)]
        [InlineData(null, "12", true)]
        [InlineData(5, "", true)]
        public void HasFewEnoughTracksAllowsUpToTwiceTheLongestRelease(int? maxTrackCount, string deezerTrackCount, bool kept)
        {
            DeezerResultFilter.HasFewEnoughTracks(new DeezerGwAlbum { TrackCount = deezerTrackCount }, maxTrackCount).ShouldBe(kept);
        }

        [Fact]
        public void TheAlbumIsDroppedFromASingleSearch()
        {
            var request = new DeezerSearchRequest("https://www.deezer.com/ajax/gw-light.php", HttpAccept.Json, "MILEY", "Can't Be Tamed", 1, false)
            {
                MaxTrackCount = 5
            };
            var response = new IndexerResponse(request, new HttpResponse(request.HttpRequest, new HttpHeader(), string.Empty));

            var kept = new DeezerParser().FilterSearchResults(response, new List<DeezerGwAlbum>
            {
                new() { AlbumId = "1", AlbumTitle = "Can't Be Tamed", ArtistName = "MILEY", TrackCount = "2" },
                new() { AlbumId = "2", AlbumTitle = "Can't Be Tamed", ArtistName = "MILEY", TrackCount = "12" }
            });

            kept.Select(r => r.AlbumId).ShouldBe(new[] { "1" });
        }

        [Fact]
        public void TheMusicBrainzLengthLinesUpByPosition()
        {
            var deezer = new (long id, long size)[] { (10, 0), (11, 0), (12, 0) };

            DownloadItem.GetMusicBrainzSeconds(deezer, new[] { 385, 553, 485 }, 11).ShouldBe(553);
            DownloadItem.GetMusicBrainzSeconds(deezer, new[] { 385, 0, 485 }, 11).ShouldBeNull();
            DownloadItem.GetMusicBrainzSeconds(deezer, new[] { 385, 553 }, 11).ShouldBeNull();
            DownloadItem.GetMusicBrainzSeconds(deezer, null, 11).ShouldBeNull();
        }
    }
}
