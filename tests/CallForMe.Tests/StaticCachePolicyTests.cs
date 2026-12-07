using Xunit;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.Http;

namespace CallForMe.Tests;

public sealed class StaticCachePolicyTests
{
    [Theory]
    [InlineData("/assets/index-BZ4Zsv-V.js", StaticCachePolicy.Immutable)]
    [InlineData("/index.html", StaticCachePolicy.Revalidate)]
    [InlineData("/", StaticCachePolicy.Revalidate)]
    [InlineData("/ru/", StaticCachePolicy.Revalidate)]
    [InlineData("/service-worker.js", StaticCachePolicy.Revalidate)]
    [InlineData("/manifest.webmanifest", StaticCachePolicy.Revalidate)]
    [InlineData("/sitemap.xml", StaticCachePolicy.Revalidate)]
    [InlineData("/icon-192.png", StaticCachePolicy.Week)]
    [InlineData("/voice-samples/abc.mp3", StaticCachePolicy.Week)]
    [InlineData("/vendor/signalr.min.js", StaticCachePolicy.Week)]
    public void PicksPolicyByPath(string path, string expected) =>
        Assert.Equal(expected, StaticCachePolicy.For(new PathString(path)));

    [Fact]
    public void A_versioned_file_is_kept_for_a_year()
    {
        Assert.Equal(StaticCachePolicy.Immutable, StaticCachePolicy.For(new PathString("/icon-192.png"), new QueryString("?v=3")));
        Assert.Equal(StaticCachePolicy.Week, StaticCachePolicy.For(new PathString("/icon-192.png"), new QueryString("?x=1")));
        Assert.Equal(StaticCachePolicy.Revalidate, StaticCachePolicy.For(new PathString("/manifest.webmanifest"), new QueryString("?v=3")));
    }
}
