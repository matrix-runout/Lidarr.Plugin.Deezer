using System.Collections.Generic;
using System.Linq;
using NzbDrone.Common.Http;
using NzbDrone.Core.Download.Clients.Deezer;
using NzbDrone.Core.Indexers;
using NzbDrone.Core.Indexers.Deezer;
using Shouldly;

namespace Lidarr.Plugin.Deezer.Test
{
    // Deezer files "Same Man" (album 6093484), credited to DJ Delicious and Till West, under DJ Delicious. Lidarr rejected
    // "DJ Delicious - Same Man" as "Unknown Artist" in a search for Till West's "Same Man".
    public class CoCreditedArtistTests
    {
        private const string Url = "https://www.deezer.com/ajax/gw-light.php";

        private static IList<DeezerGwAlbum> Filter(DeezerSearchRequest request, params DeezerGwAlbum[] results)
        {
            var response = new IndexerResponse(request, new HttpResponse(request.HttpRequest, new HttpHeader(), string.Empty));
            return new DeezerParser().FilterSearchResults(response, results.ToList());
        }

        private static DeezerGwAlbum Result(string artist, params string[] credited)
        {
            return new DeezerGwAlbum
            {
                AlbumId = "6093484",
                AlbumTitle = "Same Man",
                ArtistName = artist,
                Artists = credited.Select(a => new DeezerGwArtist { ArtistName = a }).ToList(),
                TrackCount = "4"
            };
        }

        private static DeezerSearchRequest AlbumSearch(bool isFallback = false)
        {
            return new DeezerSearchRequest(Url, HttpAccept.Json, "Till West", "Same Man", 2, isFallback);
        }

        [Fact]
        public void AnAlbumCreditingTheSearchedArtistIsReportedUnderThem()
        {
            var kept = Filter(AlbumSearch(), Result("DJ Delicious", "DJ Delicious", "Till West")).Single();

            kept.ArtistName.ShouldBe("Till West");
        }

        [Theory]
        [InlineData("Till West")]
        [InlineData("Till West & DJ Delicious")]
        [InlineData("till west")]
        public void AnAlbumFiledUnderTheSearchedArtistKeepsDeezersName(string artist)
        {
            Filter(AlbumSearch(), Result(artist, "Till West", "DJ Delicious")).Single().ArtistName.ShouldBe(artist);
        }

        [Fact]
        public void ArtistSearchesKeepDeezersName()
        {
            var request = new DeezerSearchRequest(Url, HttpAccept.Json, "Till West", null, null, false);

            Filter(request, Result("DJ Delicious", "DJ Delicious", "Till West")).Single().ArtistName.ShouldBe("DJ Delicious");
        }

        [Fact]
        public void AnAlbumThatDoesntCreditTheSearchedArtistKeepsDeezersName()
        {
            // the last tier keeps titled results by anyone when nothing credits the artist; those are left for Lidarr
            var kept = Filter(AlbumSearch(isFallback: true), Result("DJ Delicious", "DJ Delicious")).Single();

            kept.ArtistName.ShouldBe("DJ Delicious");
        }

        [Fact]
        public void IsMainArtistComparesOnlyTheNameDeezerFilesTheAlbumUnder()
        {
            var album = Result("DJ Delicious", "DJ Delicious", "Till West");

            DeezerResultFilter.IsMainArtist(album, "DJ Delicious").ShouldBeTrue();
            DeezerResultFilter.IsMainArtist(album, "Till West").ShouldBeFalse();
            DeezerResultFilter.IsCreditedTo(album, "Till West").ShouldBeTrue();
        }
    }
}
