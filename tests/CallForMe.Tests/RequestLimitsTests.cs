using System.Net;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace CallForMe.Tests;

public sealed class RequestLimitsTests
{
    private static HttpContext Request(string remote, string? forwarded = null)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        if (forwarded is not null) context.Request.Headers["X-Forwarded-For"] = forwarded;
        return context;
    }

    [Fact]
    public void A_direct_visitor_is_counted_by_their_own_address_whatever_header_they_send()
    {
        Assert.Equal("203.0.113.7", RequestLimits.ClientIp(Request("203.0.113.7", "1.2.3.4")));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("10.0.0.5")]
    [InlineData("192.168.1.10")]
    [InlineData("172.20.0.2")]
    public void Behind_a_local_proxy_the_proxy_s_last_forwarded_entry_is_the_visitor(string proxy)
    {
        // The first entry can be anything the visitor typed; the last one is what the proxy saw.
        Assert.Equal("198.51.100.9", RequestLimits.ClientIp(Request(proxy, "6.6.6.6, 198.51.100.9")));
    }

    [Fact]
    public void A_local_request_without_the_header_uses_the_connection_address()
    {
        Assert.Equal("127.0.0.1", RequestLimits.ClientIp(Request("127.0.0.1")));
    }
}
