using System.Net;
using System.Net.Http.Headers;
using FitzLauncher.Core.Artwork;

namespace FitzLauncher.Core.Tests;

public class ArtworkDownloadTests
{
    private sealed class Handler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var content = new ByteArrayContent([1, 2, 3]);
            content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }

    [Fact]
    public async Task An_unwritable_cache_file_means_no_artwork_not_a_crash()
    {
        var dir = Directory.CreateTempSubdirectory("art").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(dir, "k.jpg")); // something is already in the way
            using var http = new HttpClient(new Handler());
            var service = new ArtworkService(http, dir);

            Assert.Null(await service.DownloadFirstAsync(["https://example.invalid/a.jpg"], "k", default));
            Assert.Empty(Directory.GetFiles(dir));
        }
        finally { Directory.Delete(dir, true); }
    }
}
