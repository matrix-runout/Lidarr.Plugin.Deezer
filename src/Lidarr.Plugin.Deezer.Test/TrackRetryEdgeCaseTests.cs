using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NzbDrone.Core.Download.Clients.Deezer.Queue;
using Shouldly;
using Xunit;

namespace Lidarr.Plugin.Deezer.Test
{
    // the less likely cases of retrying a track: extreme settings, failures of the disk, and what a real HttpClient
    // throws against a local socket
    public class TrackRetryEdgeCaseTests
    {
        // ---- delay arithmetic ----

        [Theory]
        [InlineData(2, 800_000_000)]   // base 1.6e9 fits, base + jitter does not
        [InlineData(2, 1_200_000_000)] // base itself wraps negative
        [InlineData(1, 1_500_000_000)] // base + jitter wraps on the first retry
        [InlineData(2, int.MaxValue)]
        public void ALargeDownloadDelayStillGivesAUsableWait(int failedAttempt, int downloadDelay)
        {
            var random = new Random(1);
            for (var i = 0; i < 200; i++)
            {
                var delay = TrackRetry.GetDelay(failedAttempt, downloadDelay, random);
                delay.ShouldBeGreaterThanOrEqualTo(TimeSpan.Zero);

                // a minute, plus up to half of it as jitter
                delay.ShouldBeLessThanOrEqualTo(TimeSpan.FromSeconds(90));
            }
        }

        // ---- classification ----

        [Fact]
        public void AnEmptyFileFromCorrectExtensionIsNotTriedAgain()
        {
            // DownloadItem.CorrectExtension does stream.ReadExactly(4 bytes) on the written file. A zero-byte body
            // (Content-Length: 0, or chunked and empty) passes Decryption.EnsureComplete and lands here.
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".flac");
            File.WriteAllBytes(path, Array.Empty<byte>());
            try
            {
                Exception caught = null;
                try
                {
                    using var stream = File.OpenRead(path);
                    stream.ReadExactly(new byte[4]);
                }
                catch (Exception ex)
                {
                    caught = ex;
                }

                caught.ShouldBeOfType<EndOfStreamException>();

                // with Fall Back to Lower Quality off, the same empty file is a TrackVerificationException and is not
                // retried; with it on, it is an IOException subclass and is retried
                TrackRetry.IsTransient(caught, CancellationToken.None).ShouldBeFalse();
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void AFullDiskIsNotTriedAgain()
        {
            // what FileStream.WriteAsync throws on Windows (ERROR_DISK_FULL) and Linux (ENOSPC) is a plain IOException
            var diskFull = new IOException("There is not enough space on the disk.", unchecked((int)0x80070070));

            TrackRetry.IsTransient(diskFull, CancellationToken.None).ShouldBeFalse();
        }

        [Fact]
        public void AGatewayErrorPageIsTriedAgain()
        {
            // GWApi.Call and Downloader.GetTrackUrl do JObject.Parse on the body without checking the status code, so a
            // 502/503 HTML page from Deezer's gateway surfaces as a JsonReaderException
            Exception caught = null;
            try
            {
                JObject.Parse("<html><body><h1>502 Bad Gateway</h1></body></html>");
            }
            catch (Exception ex)
            {
                caught = ex;
            }

            caught.ShouldNotBeNull();
            TrackRetry.IsTransient(caught, CancellationToken.None).ShouldBeTrue();
        }

        // ---- the real HttpClient, against a local socket ----

        private static async Task<Exception> Catch(Func<Task> action)
        {
            try
            {
                await action();
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        private static (TcpListener listener, string url) Listen()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return (listener, $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/");
        }

        private static async Task ReadRequest(NetworkStream stream)
        {
            var buffer = new byte[4096];
            var text = new StringBuilder();
            while (!text.ToString().Contains("\r\n\r\n"))
            {
                var read = await stream.ReadAsync(buffer);
                if (read == 0)
                    break;
                text.Append(Encoding.ASCII.GetString(buffer, 0, read));
            }
        }

        [Fact]
        public async Task ABodyCutShortWhileStreamingIsTriedAgain()
        {
            var (listener, url) = Listen();
            try
            {
                var server = Task.Run(async () =>
                {
                    using var socket = await listener.AcceptTcpClientAsync();
                    var stream = socket.GetStream();
                    await ReadRequest(stream);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 100000\r\n\r\nabcdef"));
                    await stream.FlushAsync();
                });

                using var client = new HttpClient();
                var ex = await Catch(async () =>
                {
                    // the same shape as Downloader.GetEncryptedTrackData + Decryption.ReadBlockAsync
                    using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Get, url), HttpCompletionOption.ResponseHeadersRead);
                    await using var body = await response.Content.ReadAsStreamAsync();
                    var buffer = new byte[6144];
                    while (await body.ReadAsync(buffer) > 0)
                    {
                    }
                });

                await server;
                ex.ShouldNotBeNull();
                ex.ShouldBeAssignableTo<IOException>();
                TrackRetry.IsTransient(ex, CancellationToken.None).ShouldBeTrue();
            }
            finally
            {
                listener.Stop();
            }
        }

        [Fact]
        public async Task ABufferedBodyCutShortIsTriedAgain()
        {
            var (listener, url) = Listen();
            try
            {
                var server = Task.Run(async () =>
                {
                    using var socket = await listener.AcceptTcpClientAsync();
                    var stream = socket.GetStream();
                    await ReadRequest(stream);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 100000\r\n\r\n{\"results\":"));
                    await stream.FlushAsync();
                });

                using var client = new HttpClient();

                // the same shape as GWApi.Call
                var ex = await Catch(async () =>
                {
                    using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, url));
                    JObject.Parse(await response.Content.ReadAsStringAsync());
                });

                await server;
                ex.ShouldNotBeNull();
                TrackRetry.IsTransient(ex, CancellationToken.None).ShouldBeTrue();
            }
            finally
            {
                listener.Stop();
            }
        }

        [Fact]
        public async Task ARefusedConnectionIsTriedAgain()
        {
            var (listener, url) = Listen();
            listener.Stop();

            using var client = new HttpClient();
            var ex = await Catch(() => client.GetAsync(url));

            ex.ShouldBeOfType<HttpRequestException>();
            TrackRetry.IsTransient(ex, CancellationToken.None).ShouldBeTrue();
        }

        [Fact]
        public async Task HttpClientsOwnTimeoutIsTriedAgainButARemoveIsNot()
        {
            var (listener, url) = Listen();
            try
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromMilliseconds(300) };

                // the server accepts and never answers
                var timedOut = await Catch(() => client.GetAsync(url, CancellationToken.None));
                timedOut.ShouldBeAssignableTo<OperationCanceledException>();
                TrackRetry.IsTransient(timedOut, CancellationToken.None).ShouldBeTrue();

                using var removed = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
                using var patient = new HttpClient();
                var cancelled = await Catch(() => patient.GetAsync(url, removed.Token));
                cancelled.ShouldBeAssignableTo<OperationCanceledException>();
                TrackRetry.IsTransient(cancelled, removed.Token).ShouldBeFalse();
            }
            finally
            {
                listener.Stop();
            }
        }

        [Fact]
        public async Task ARemoveDuringARealWaitStopsWithinTheSecond()
        {
            using var cancellation = new CancellationTokenSource();
            var attempts = 0;
            var started = DateTime.UtcNow;

            var run = TrackRetry.RunAsync(
                () =>
                {
                    attempts++;
                    return Task.FromException<string>(new TimeoutException());
                },
                (_, _) => { },
                attempt => TrackRetry.GetDelay(attempt, 60000, Random.Shared),
                cancellation.Token);

            cancellation.CancelAfter(200);
            await Should.ThrowAsync<OperationCanceledException>(() => run);

            attempts.ShouldBe(1);
            (DateTime.UtcNow - started).ShouldBeLessThan(TimeSpan.FromSeconds(5));
        }
    }
}
