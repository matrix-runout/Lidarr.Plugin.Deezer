using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DeezNET.Exceptions;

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

        // onRetry runs before each new attempt with the failure and the number of the attempt that failed
        public static async Task<T> RunAsync<T>(
            Func<Task<T>> download,
            Action<Exception, int> onRetry,
            Func<int, TimeSpan> delay,
            CancellationToken cancellation)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await download();
                }
                catch (Exception ex) when (attempt < MaxAttempts && IsTransient(ex, cancellation))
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

                // a download path that is missing or too long is still that on the next attempt
                DirectoryNotFoundException or DriveNotFoundException or FileNotFoundException or PathTooLongException => false,
                IOException => true,

                // HttpClient reports its own timeout as a cancellation; a real one was ruled out above
                OperationCanceledException => true,

                _ => false
            };
        }

        // longer before each attempt, with jitter so retries from several downloads don't line up
        internal static TimeSpan GetDelay(int failedAttempt, int downloadDelayMs, Random random)
        {
            var baseMs = Math.Max(downloadDelayMs, MinDelayMs) * failedAttempt;
            return TimeSpan.FromMilliseconds(baseMs + random.Next(0, (baseMs / 2) + 1));
        }
    }
}
