using System.Linq;
using NzbDrone.Core.Indexers.Deezer;
using NzbDrone.Core.Parser;
using NzbDrone.Core.Parser.Model;
using Shouldly;

namespace Lidarr.Plugin.Deezer.Test
{
    // A search for Stace Cadet's single "Energy" returned the single and five remix singles, each larger than the
    // original. Lidarr accepted all six and listed the remixes first.
    public class ReleaseOrderTests
    {
        private static ReleaseInfo Release(string album, long size)
        {
            return new ReleaseInfo { Album = album, Size = size };
        }

        [Fact]
        public void LidarrParsesARemixSingleAsTheSearchedSingle()
        {
            // why the remixes pass the album search at all; a Lidarr update that changes this shows up here
            Parser.ParseAlbumTitle("Stace Cadet - Energy (Mell Hall Remix) (2020) [FLAC] [WEB]")!.AlbumTitle.ShouldBe("Energy");
        }

        [Fact]
        public void TheSearchedTitleComesBeforeLargerVersionsOfIt()
        {
            var releases = new[]
            {
                Release("Energy (Mell Hall Remix)", 57_000_000),
                Release("Energy (LO'99 Remix)", 54_600_000),
                Release("Energy", 26_700_000),
                Release("Energy (Endor Remix)", 49_900_000)
            };

            DeezerParser.OrderReleases(releases, "Energy").Select(r => r.Album).ShouldBe(new[]
            {
                "Energy",
                "Energy (Mell Hall Remix)",
                "Energy (LO'99 Remix)",
                "Energy (Endor Remix)"
            });
        }

        [Fact]
        public void EveryQualityOfTheSearchedTitleComesFirst()
        {
            var releases = new[]
            {
                Release("Energy (Mell Hall Remix)", 57_000_000),
                Release("Energy (Mell Hall Remix)", 17_700_000),
                Release("Energy", 26_700_000),
                Release("Energy", 8_000_000)
            };

            DeezerParser.OrderReleases(releases, "Energy").Take(2).ShouldAllBe(r => r.Album == "Energy");
        }

        [Fact]
        public void SizeOrdersResultsWhenNoTitleWasSearched()
        {
            var releases = new[] { Release("Energy", 1), Release("Energy (Mell Hall Remix)", 3), Release("Other", 2) };

            DeezerParser.OrderReleases(releases, null).Select(r => r.Size).ShouldBe(new long[] { 3, 2, 1 });
        }

        [Theory]
        [InlineData("Energy", "Energy")]
        [InlineData("ENERGY", "Energy")]
        [InlineData("Don’t Stop Me Now", "Don't Stop Me Now")]
        [InlineData("Energy (Remixes)", "Energy (Remixes)")]
        [InlineData("Blow Your Mind (Mwah)", "Blow Your Mind Mwah")]
        [InlineData("+", "+")]
        [InlineData(" ÷ ", "÷")]
        public void IsExactTitleIgnoresCaseAndPunctuation(string deezerTitle, string searched)
        {
            DeezerResultFilter.IsExactTitle(deezerTitle, searched).ShouldBeTrue();
        }

        [Theory]
        [InlineData("Energy (Mell Hall Remix)", "Energy")]
        [InlineData("Energy", "Energy (Remixes)")]
        [InlineData("+ (Deluxe)", "+")]
        [InlineData("÷", "+")]
        [InlineData("Hybrid Theory (20th Anniversary Edition)", "Hybrid Theory")]
        [InlineData("Energy", null)]
        [InlineData("Energy", "")]
        [InlineData(null, "Energy")]
        public void IsExactTitleRejectsOtherVersions(string deezerTitle, string searched)
        {
            DeezerResultFilter.IsExactTitle(deezerTitle, searched).ShouldBeFalse();
        }
    }
}
