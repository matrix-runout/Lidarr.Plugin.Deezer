using NzbDrone.Plugin.Deezer;
using Shouldly;

namespace Lidarr.Plugin.Deezer.Test
{
    public class ARLUtilitiesTests
    {
        [Theory]
        [InlineData(null, "")]
        [InlineData("   ", "")]
        [InlineData("abc", "****")]
        [InlineData("abcd", "****")]
        [InlineData("abcdefgh", "****efgh")]
        [InlineData("  abcdefgh  ", "****efgh")]
        public void GetHintShowsOnlyTheLastFourCharacters(string arl, string expected)
        {
            ARLUtilities.GetHint(arl).ShouldBe(expected);
        }

        [Theory]
        [InlineData(null, "")]
        [InlineData("", "")]
        [InlineData("   ", "")]
        [InlineData("0a1b2c3d", "0a1b2c3d")]
        [InlineData("  0a1b2c3d\r\n", "0a1b2c3d")]
        [InlineData("0a1b\n2c3d", "0a1b2c3d")]
        [InlineData("0a1b 2c3d", "0a1b2c3d")]
        [InlineData("\"0a1b2c3d\"", "0a1b2c3d")]
        [InlineData("'0a1b2c3d'", "0a1b2c3d")]
        [InlineData("arl=0a1b2c3d", "0a1b2c3d")]
        [InlineData("ARL=0a1b2c3d;", "0a1b2c3d")]
        [InlineData("arl = \"0a1b2c3d\" ;", "0a1b2c3d")]
        [InlineData("********", "********")]
        public void CleanKeepsOnlyTheArlValue(string pasted, string expected)
        {
            ARLUtilities.Clean(pasted).ShouldBe(expected);
        }

        [Fact]
        public void TheIndexerSettingsCleanAPastedArl()
        {
            var settings = new NzbDrone.Core.Indexers.Deezer.DeezerIndexerSettings { Arl = " arl=0a1b2c3d;\n" };

            settings.Arl.ShouldBe("0a1b2c3d");
            settings.ArlHint.ShouldBe("****2c3d");
        }
    }
}
