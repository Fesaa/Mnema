using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Common.Exceptions;
using Mnema.Integrations.QBittorrent;

namespace Mnema.Tests.Integrations;

public class QBitClientTests
{
    private sealed class StubHandler(HttpStatusCode status = HttpStatusCode.OK, bool throwConnectionError = false, string body = "[]") : HttpMessageHandler
    {
        public int Requests { get; private set; }
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            Request = request;
            if (throwConnectionError) throw new HttpRequestException("connection refused");

            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    [Fact]
    public async Task SendsTheApiKeyAsBearer()
    {
        var handler = new StubHandler(body: "2.14.1");
        using var client = new QBitClient(new HttpClient(handler), "http://qbit.example:8080", "qbt_key");

        await client.GetWebApiVersionAsync();

        Assert.Equal("Bearer", handler.Request!.Headers.Authorization!.Scheme);
        Assert.Equal("qbt_key", handler.Request.Headers.Authorization.Parameter);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task ConnectionFailures_LockTheIntegration(HttpStatusCode status)
    {
        var messages = new List<string>();
        using var client = new QBitClient(new HttpClient(new StubHandler(status)), "http://qbit.example", "key",
            message => { messages.Add(message); return Task.CompletedTask; });

        var ex = await Assert.ThrowsAsync<MnemaException>(() => client.GetTorrentsAsync());

        Assert.Equal(ex.Message, Assert.Single(messages));
        Assert.True(client.IsLocked);
    }

    [Fact]
    public async Task Unreachable_LocksTheIntegration_AndRefusesFurtherRequests()
    {
        var locked = 0;
        var handler = new StubHandler(throwConnectionError: true);
        using var client = new QBitClient(new HttpClient(handler), "http://qbit.example", "key",
            _ => { locked++; return Task.CompletedTask; });

        await Assert.ThrowsAsync<MnemaException>(() => client.GetTorrentsAsync());
        var requests = handler.Requests;
        var ex = await Assert.ThrowsAsync<MnemaException>(() => client.GetTorrentsAsync());

        Assert.Equal(1, locked);
        Assert.Contains("locked", ex.Message);
        Assert.Equal(requests, handler.Requests);
    }

    [Fact]
    public async Task GetTorrentContents_UnknownTorrent_ReturnsNoFiles()
    {
        using var client = new QBitClient(new HttpClient(new StubHandler(HttpStatusCode.NotFound)), "http://qbit.example", "key",
            _ => Task.CompletedTask);

        Assert.Empty(await client.GetTorrentContentsAsync("hash"));
        Assert.False(client.IsLocked);
    }

    [Fact]
    public async Task WithoutLockCallback_NeverLocks()
    {
        using var client = new QBitClient(new HttpClient(new StubHandler(HttpStatusCode.Unauthorized)), "http://qbit.example", "key");

        await Assert.ThrowsAsync<MnemaException>(() => client.GetTorrentsAsync());

        Assert.False(client.IsLocked);
    }
}
