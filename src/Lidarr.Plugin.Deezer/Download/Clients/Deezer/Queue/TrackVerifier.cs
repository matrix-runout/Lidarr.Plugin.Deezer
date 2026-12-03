using System;
using System.IO;
using DeezNET.Data;

namespace NzbDrone.Core.Download.Clients.Deezer.Queue
{
    public class TrackVerificationException : Exception
    {
        public TrackVerificationException(string message)
            : base(message)
        {
        }

        public TrackVerificationException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }

    // Bitrate is what the file actually is, which differs from the grab when Deezer fell back to a lower quality
    public record VerifiedTrack(Bitrate Bitrate, TimeSpan Duration)
    {
        public bool IsFlac => Bitrate == Bitrate.FLAC;
    }

    // Checks a decrypted track before it is tagged. A track that finishes downloading can still be unusable: a decryption
    // problem writes noise, and Deezer sometimes serves a 30-second preview in place of the full track. Both used to be
    // reported as Completed, and Lidarr imported them or failed later with a less useful error.
    internal static class TrackVerifier
    {
        // a file this much shorter than Deezer's duration is a preview or an incomplete track
        private const double MinimumDurationRatio = 0.9;

        // Deezer rounds durations to whole seconds, and encoder padding varies, so very short tracks need some slack
        private static readonly TimeSpan DurationSlack = TimeSpan.FromSeconds(2);

        private static readonly TimeSpan PreviewLength = TimeSpan.FromSeconds(30);

        // musicBrainzSeconds is the length of the matching track on the album's MusicBrainz release, when Lidarr knows it
        public static VerifiedTrack Verify(string path, int expectedSeconds, Bitrate requested, bool fallbackAllowed, int? musicBrainzSeconds = null)
        {
            var isFlac = DetectFormat(path);

            if (requested == Bitrate.FLAC && !isFlac && !fallbackAllowed)
                throw new TrackVerificationException($"Deezer returned an MP3 for a FLAC grab of {Path.GetFileName(path)}.");

            var (duration, kbps) = ReadProperties(path, isFlac);
            if (duration <= TimeSpan.Zero)
                throw new TrackVerificationException($"{Path.GetFileName(path)} has no audio.");

            CheckDuration(path, duration, expectedSeconds, musicBrainzSeconds);

            return new VerifiedTrack(isFlac ? Bitrate.FLAC : GetMp3Bitrate(kbps), duration);
        }

        // Deezer's MP3s are constant 128 or 320 kbps; the midpoint keeps encoder rounding from mattering
        internal static Bitrate GetMp3Bitrate(int kbps) => kbps >= 224 ? Bitrate.MP3_320 : Bitrate.MP3_128;

        internal static int Rank(Bitrate bitrate) => bitrate switch
        {
            Bitrate.FLAC => 3,
            Bitrate.MP3_320 => 2,
            Bitrate.MP3_128 => 1,
            _ => 0
        };

        internal static bool DetectFormat(string path)
        {
            var header = new byte[4];
            int read;
            using (var stream = File.OpenRead(path))
                read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);

            if (read < header.Length)
                throw new TrackVerificationException($"{Path.GetFileName(path)} is empty or too short to be audio ({read} bytes).");

            if (header[0] == 'f' && header[1] == 'L' && header[2] == 'a' && header[3] == 'C')
                return true;

            // an ID3v2 tag, or the 11-bit MPEG frame sync
            if ((header[0] == 'I' && header[1] == 'D' && header[2] == '3') || (header[0] == 0xFF && (header[1] & 0xE0) == 0xE0))
                return false;

            throw new TrackVerificationException($"{Path.GetFileName(path)} is not FLAC or MP3 audio (starts with {Convert.ToHexString(header)}). The track may not have decrypted correctly.");
        }

        private static (TimeSpan duration, int kbps) ReadProperties(string path, bool isFlac)
        {
            try
            {
                // the MIME type, not the extension, picks the parser; with fallback the extension can still be wrong here
                using var file = TagLib.File.Create(path, isFlac ? "taglib/flac" : "taglib/mp3", TagLib.ReadStyle.Average);
                return (file.Properties?.Duration ?? TimeSpan.Zero, file.Properties?.AudioBitrate ?? 0);
            }
            catch (Exception ex) when (ex is TagLib.CorruptFileException or TagLib.UnsupportedFormatException)
            {
                throw new TrackVerificationException($"{Path.GetFileName(path)} could not be read as {(isFlac ? "FLAC" : "MP3")}: {ex.Message}", ex);
            }
        }

        private static void CheckDuration(string path, TimeSpan actual, int expectedSeconds, int? musicBrainzSeconds)
        {
            // Deezer leaves the duration out for some tracks; there is nothing to compare against
            if (expectedSeconds <= 0 || IsLongEnough(actual, expectedSeconds))
                return;

            var isPreview = (actual - PreviewLength).Duration() <= TimeSpan.FromSeconds(1);

            // Deezer's listed duration is sometimes wrong: every track of "Best Of Moody Recordings, Vol. 1" is listed
            // about 1.6 times its real length ("So Real" at 806 seconds; the file and MusicBrainz both say 486). A file
            // as long as the MusicBrainz track is complete. A preview is still rejected unless the track itself is that short.
            if (musicBrainzSeconds > 0 && IsLongEnough(actual, musicBrainzSeconds.Value) &&
                (!isPreview || musicBrainzSeconds.Value <= PreviewLength.TotalSeconds + 1))
            {
                return;
            }

            var reason = isPreview ? "Deezer likely served a 30-second preview" : "the track is incomplete";

            throw new TrackVerificationException($"{Path.GetFileName(path)} is {actual.TotalSeconds:0} seconds long but Deezer lists it at {expectedSeconds} seconds; {reason}.");
        }

        private static bool IsLongEnough(TimeSpan actual, int expectedSeconds)
        {
            var expected = TimeSpan.FromSeconds(expectedSeconds);
            return actual >= expected * MinimumDurationRatio || expected - actual <= DurationSlack;
        }
    }
}
