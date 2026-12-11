using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SwInventreeAddin.InvenTree;
using SwInventreeAddin.Tests.Stubs;

namespace SwInventreeAddin.Tests
{
    // ---------------------------------------------------------------------------
    // Issue #387: a fetched part's thumbnail skips InvenTree's blank placeholder
    // and falls back to the full-size image; download failures are logged.
    // ---------------------------------------------------------------------------
    [TestFixture]
    public class InventreeHttpClientThumbnailTests
    {
        private const string BaseUrl = "https://inventree.example.com";
        private const string ApiKey = "test-api-key";
        private const string ListJson = @"[{ ""pk"": 42, ""IPN"": ""R-10K-0402"" }]";

        private const string BlankThumb = "/static/img/blank_image.thumbnail.png";
        private const string BlankImage = "/static/img/blank_image.png";
        private const string RealThumb = "/media/part_images/widget.thumbnail.png";
        private const string RealImage = "/media/part_images/widget.png";

        private static string DetailJson(string? thumbnail, string? image) =>
            "{ \"pk\": 42, \"name\": \"R\", \"IPN\": \"R-10K-0402\", " +
            $"\"thumbnail\": {JsonSerializer.Serialize(thumbnail)}, " +
            $"\"image\": {JsonSerializer.Serialize(image)} }}";

        private static async Task<string?> FetchedThumbnailUrl(string? thumbnail, string? image)
        {
            var handler = new MultiResponseStubHttpHandler(ListJson, DetailJson(thumbnail, image));
            var http = new HttpClient(handler) { BaseAddress = new Uri(BaseUrl) };
            var part = await new InventreeHttpClient(http, ApiKey).GetPartByIpnAsync("R-10K-0402");
            return part!.ThumbnailUrl;
        }

        [TestCase(RealThumb, RealImage, RealThumb, TestName = "Real thumbnail is used")]
        [TestCase(BlankThumb, RealImage, RealImage, TestName = "Blank placeholder thumbnail falls back to image")]
        [TestCase(BaseUrl + BlankThumb, RealImage, RealImage, TestName = "Absolute blank placeholder thumbnail falls back to image")]
        [TestCase(null, RealImage, RealImage, TestName = "Null thumbnail falls back to image")]
        [TestCase("", RealImage, RealImage, TestName = "Empty thumbnail falls back to image")]
        [TestCase(BlankThumb, null, null, TestName = "Blank placeholder and no image gives no thumbnail")]
        [TestCase(BlankThumb, BlankImage, null, TestName = "Blank placeholder thumbnail and image gives no thumbnail")]
        [TestCase(null, null, null, TestName = "No thumbnail and no image gives no thumbnail")]
        public async Task GetPartByIpnAsync_ChoosesThumbnailUrl(string? thumbnail, string? image, string? expected)
        {
            Assert.That(await FetchedThumbnailUrl(thumbnail, image), Is.EqualTo(expected));
        }

        // --- download failures name the URL and the reason in the log ---

        private static async Task<(byte[]? Bytes, StubAddinLogger Log)> Download(
            HttpMessageHandler handler, string url)
        {
            var log = new StubAddinLogger();
            var http = new HttpClient(handler) { BaseAddress = new Uri(BaseUrl) };
            var bytes = await new InventreeHttpClient(http, ApiKey, log).DownloadImageAsync(url);
            return (bytes, log);
        }

        private static void AssertLoggedFailure(StubAddinLogger log, string url, string reason)
        {
            var entry = log.Entries.SingleOrDefault(e => e.Level == "Error");
            Assert.That(entry, Is.Not.Null, "A failed image download must be logged");
            Assert.That(entry!.Message, Does.Contain(url));
            Assert.That(entry.Message, Does.Contain(reason));
        }

        [Test]
        public async Task DownloadImageAsync_ErrorStatus_LogsUrlAndStatus()
        {
            var (bytes, log) = await Download(
                new StubHttpMessageHandler(HttpStatusCode.InternalServerError, ""), RealThumb);

            Assert.That(bytes, Is.Null);
            AssertLoggedFailure(log, RealThumb, "500");
        }

        [Test]
        public async Task DownloadImageAsync_NotFound_LogsUrlAndStatus()
        {
            var (bytes, log) = await Download(
                new StubHttpMessageHandler(HttpStatusCode.NotFound, ""), RealThumb);

            Assert.That(bytes, Is.Null);
            AssertLoggedFailure(log, RealThumb, "404");
        }

        [Test]
        public async Task DownloadImageAsync_ForeignHost_LogsUrlAndOriginRejection()
        {
            const string foreign = "https://attacker.example.net/x.png";
            var handler = new StubHttpMessageHandler(HttpStatusCode.OK, "png-bytes");
            var (bytes, log) = await Download(handler, foreign);

            Assert.That(bytes, Is.Null);
            Assert.That(handler.LastRequest, Is.Null, "No request may be sent to a foreign host");
            AssertLoggedFailure(log, foreign, "configured InvenTree server");
        }

        [Test]
        public async Task DownloadImageAsync_Oversize_LogsUrlAndTransferFailure()
        {
            var oversized = new string('x', checked((int)InventreeHttpClient.MaxResponseContentBytes) + 1);
            var (bytes, log) = await Download(
                new StubHttpMessageHandler(HttpStatusCode.OK, oversized), RealThumb);

            Assert.That(bytes, Is.Null);
            AssertLoggedFailure(log, RealThumb, "too large or the connection failed");
        }

        [Test]
        public async Task DownloadImageAsync_TransportFailure_LogsUrlAndTransferFailure()
        {
            var (bytes, log) = await Download(new FailingHttpHandler(), RealThumb);

            Assert.That(bytes, Is.Null);
            AssertLoggedFailure(log, RealThumb, "too large or the connection failed");
        }

        [Test]
        public async Task DownloadImageAsync_Timeout_LogsUrlAndTimeout()
        {
            var (bytes, log) = await Download(new TimingOutHttpHandler(), RealThumb);

            Assert.That(bytes, Is.Null);
            AssertLoggedFailure(log, RealThumb, "timed out");
        }

        [Test]
        public async Task DownloadImageAsync_Success_LogsNoError()
        {
            var (bytes, log) = await Download(
                new StubHttpMessageHandler(HttpStatusCode.OK, "png-bytes"), RealThumb);

            Assert.That(bytes, Is.Not.Null);
            Assert.That(log.Entries.Where(e => e.Level == "Error"), Is.Empty);
        }

        private sealed class TimingOutHttpHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken) =>
                throw new TaskCanceledException("HttpClient.Timeout elapsed");
        }

        private sealed class FailingHttpHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken) =>
                throw new HttpRequestException("connection refused");
        }
    }
}
