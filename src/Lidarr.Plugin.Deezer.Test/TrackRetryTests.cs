using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DeezNET.Exceptions;
using NzbDrone.Core.Download.Clients.Deezer.Queue;
using Shouldly;
using Xunit;

namespace Lidarr.Plugin.Deezer.Test
{
    public class TrackRetryTests
    {
        private static readonly Func<int, TimeSpan> NoDelay = _ => TimeSpan.Zero;

        public static IEnumerable<object[]> ConnectionFailures => new[]
        {
            new object[] { new TimeoutException("No data was received for 60 seconds.") },
            new object[] { new IncompleteTrackException("Track ID 1 ended after 10 of 20 bytes.") },
            new object[] { new HttpRequestException("Connection refused") },
            new object[] { new IOException("The response ended prematurely.") },
            new object[] { new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.") },
        };

        public static IEnumerable<object[]> LastingFailures => new[]
        {
            new object[] { new InvalidARLException("Deezer rejected the session.") },
            new object[] { new NoSourcesAvailableException("Track ID 1 has no available media sources.") },
            new object[] { new APIException("The Deezer CDN returned 403 Forbidden.") },
            new object[] { new TrackVerificationException("01 - Intro.flac is 30 seconds long.") },
            new object[] { new DirectoryNotFoundException("Could not find a part of the path.") },
            new object[] { new PathTooLongException() },
            new object[] { new UnauthorizedAccessException() },
        };

        [Theory]
        [MemberData(nameof(ConnectionFailures))]
        public async Task AConnectionFailureIsTriedAgain(Exception failure)
        {
            var attempts = 0;
            var retries = new List<(Exception ex, int attempt)>();

            var result = await TrackRetry.RunAsync(
                () => ++attempts == 1 ? Task.FromException<string>(failure) : Task.FromResult("done"),
                (ex, attempt) => retries.Add((ex, attempt)),
                NoDelay,
                CancellationToken.None);

            result.ShouldBe("done");
            attempts.ShouldBe(2);
            retries.ShouldBe(new[] { (failure, 1) });
        }

        [Theory]
        [MemberData(nameof(LastingFailures))]
        public async Task AFailureThatWouldRepeatIsNotTriedAgain(Exception failure)
        {
            var attempts = 0;

            var thrown = await Should.ThrowAsync<Exception>(() => TrackRetry.RunAsync(
                () =>
                {
                    attempts++;
                    return Task.FromException<string>(failure);
                },
                (_, _) => throw new InvalidOperationException("should not retry"),
                NoDelay,
                CancellationToken.None));

            thrown.ShouldBeSameAs(failure);
            attempts.ShouldBe(1);
        }

        [Fact]
        public async Task AFailureTheCallerRefusesIsNotTriedAgain()
        {
            var attempts = 0;

            await Should.ThrowAsync<IOException>(() => TrackRetry.RunAsync(
                () =>
                {
                    attempts++;
                    return Task.FromException<string>(new IOException("The process cannot access the file."));
                },
                (_, _) => throw new InvalidOperationException("should not retry"),
                NoDelay,
                CancellationToken.None,
                ex => !TrackRetry.IsLocalFileError(ex)));

            attempts.ShouldBe(1);
        }

        [Fact]
        public void OnlyAnIOExceptionFromAFileIsALocalFileError()
        {
            TrackRetry.IsLocalFileError(new IOException("The process cannot access the file.")).ShouldBeTrue();
            TrackRetry.IsLocalFileError(new HttpIOException(HttpRequestError.ResponseEnded)).ShouldBeFalse();
            TrackRetry.IsLocalFileError(new HttpRequestException("Connection reset")).ShouldBeFalse();
            TrackRetry.IsLocalFileError(new TimeoutException()).ShouldBeFalse();
        }

        [Fact]
        public async Task ATrackThatKeepsFailingStopsAfterTheLastAttempt()
        {
            var attempts = 0;
            var delays = new List<int>();

            await Should.ThrowAsync<TimeoutException>(() => TrackRetry.RunAsync(
                () =>
                {
                    attempts++;
                    return Task.FromException<string>(new TimeoutException());
                },
                null,
                attempt =>
                {
                    delays.Add(attempt);
                    return TimeSpan.Zero;
                },
                CancellationToken.None));

            attempts.ShouldBe(TrackRetry.MaxAttempts);
            delays.ShouldBe(new[] { 1, 2 });
        }

        [Fact]
        public async Task ACancelledDownloadIsNotTriedAgain()
        {
            using var cancellation = new CancellationTokenSource();
            var attempts = 0;

            await Should.ThrowAsync<OperationCanceledException>(() => TrackRetry.RunAsync(
                () =>
                {
                    attempts++;
                    cancellation.Cancel();
                    return Task.FromException<string>(new OperationCanceledException(cancellation.Token));
                },
                (_, _) => throw new InvalidOperationException("should not retry"),
                NoDelay,
                cancellation.Token));

            attempts.ShouldBe(1);
        }

        [Fact]
        public async Task ARemoveDuringTheWaitStopsTheRetry()
        {
            using var cancellation = new CancellationTokenSource();
            var attempts = 0;

            await Should.ThrowAsync<OperationCanceledException>(() => TrackRetry.RunAsync(
                () =>
                {
                    attempts++;
                    return Task.FromException<string>(new TimeoutException());
                },
                (_, _) => cancellation.Cancel(),
                _ => TimeSpan.FromMinutes(5),
                cancellation.Token));

            attempts.ShouldBe(1);
        }

        [Theory]
        [InlineData(1, 1500, 2000, 3000)]
        [InlineData(2, 1500, 4000, 6000)]
        [InlineData(1, 0, 2000, 3000)]
        [InlineData(1, 5000, 5000, 7500)]
        [InlineData(2, 5000, 10000, 15000)]
        public void TheWaitGrowsWithEachAttemptAndTheDownloadDelay(int failedAttempt, int downloadDelay, int minMs, int maxMs)
        {
            var random = new Random(1);
            for (var i = 0; i < 200; i++)
            {
                var delay = TrackRetry.GetDelay(failedAttempt, downloadDelay, random).TotalMilliseconds;
                delay.ShouldBeInRange(minMs, maxMs);
            }
        }
    }
}
