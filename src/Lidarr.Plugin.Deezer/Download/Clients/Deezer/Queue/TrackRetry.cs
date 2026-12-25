using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DeezNET.Exceptions;
using Newtonsoft.Json;

namespace NzbDrone.Core.Download.Clients.Deezer.Queue
{
    // A track download can fail for a reason that has nothing to do with the track: the connection to Deezer's CDN stalls,
    // resets, or closes partway. One such failure used to fail the track, which failed the album, and Lidarr blocklisted a
    // release that would have downloaded on the next try. Those failures get a few attempts before the track counts as failed.
    internal static class TrackRetry
    {
        public const int MaxAttempts = 3;

        // the pause before the first retry, when the Download Delay setting is shorter
        private const int MinDelayMs = 2000;

        // the longest pause before jitter, however long the Download Delay setting is
        private const int MaxDelayMs = 60000;

        // "not enough space on the disk" and "the disk is full" on Windows; ENOSPC on Linux and macOS, where .NET puts
        // the error number in HResult
        private static readonly int[] DiskFullCodes = { unchecked((int)0x80070070), unchecked((int)0x80070027), 28 };

        // onRetry runs before each new attempt with the failure and the number of the attempt that failed.
        // canRetry, when given, can refuse a failure that IsTransient would try again.
        public static async Task<T> RunAsync<T>(
            Func<Task<T>> download,
            Action<Exception, int> onRetry,
            Func<int, TimeSpan> delay,
            CancellationToken cancellation,
            Func<Exception, bool> canRetry = null)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await download();
                }
                catch (Exception ex) when (attempt < MaxAttempts && IsTransient(ex, cancellation) && (canRetry == null || canRetry(ex)))
                {
                    onRetry?.Invoke(ex, attempt);
                    await Task.Delay(delay(attempt), cancellation);
                }
            }
        }

        // Only failures of the connection. A rejected ARL, a track Deezer has no source for, and a file that fails the audio
        // check fail the same way every time, and asking again only adds requests against the ARL.
        internal static bool IsTransient(Exception ex, CancellationToken cancellation)
        {
            if (cancellation.IsCancellationRequested)
                return false;

            return ex switch
            {
                // no data arrived for DeezNET's read timeout
                TimeoutException => true,

                // the CDN closed the connection before the whole track arrived
                IncompleteTrackException => true,

                // a failed or reset connection; HttpClient reports a reset while reading the body as an IOException
                HttpRequestException => true,

                // a download path that is missing or too long is still that on the next attempt, and so is a full disk
                DirectoryNotFoundException or DriveNotFoundException or FileNotFoundException or PathTooLongException => false,
                IOException io when Array.IndexOf(DiskFullCodes, io.HResult) >= 0 => false,

                // an empty file read back after the download; the audio check reports the same file as a failed track
                EndOfStreamException => false,
                IOException => true,

                // Deezer answered with an error page instead of JSON, as its gateway does with a 502 or 503
                JsonReaderException => true,

                // HttpClient reports its own timeout as a cancellation; a real one was ruled out above
                OperationCanceledException => true,

                _ => false
            };
        }

        // An IOException from a file rather than from the connection. HttpClient reports a connection that fails while a
        // response is read as an HttpIOException or an HttpRequestException.
        internal static bool IsLocalFileError(Exception ex) => ex is IOException and not HttpIOException;

        // longer before each attempt, up to a minute, with jitter so retries from several downloads don't line up
        internal static TimeSpan GetDelay(int failedAttempt, int downloadDelayMs, Random random)
        {
            var baseMs = (int)Math.Min((long)Math.Max(downloadDelayMs, MinDelayMs) * failedAttempt, MaxDelayMs);
            return TimeSpan.FromMilliseconds(baseMs + random.Next(0, (baseMs / 2) + 1));
        }
    }
}
