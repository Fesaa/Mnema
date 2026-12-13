using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Mnema.Integrations.Kavita;

namespace Mnema.Tests.Integrations;

public class KavitaClientHttpTests
{
    private sealed class CapturingHandler(HttpStatusCode status = HttpStatusCode.OK, bool throwConnectionError = false) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        public void Reset() => Request = null;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            if (throwConnectionError) throw new HttpRequestException("connection refused");

            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent("[]", System.Text.Encoding.UTF8, "application/json"),
            });
        }
    }

    [Fact]
    public async Task Http_IsAllowed_AndSendsTheKey()
    {
        var handler = new CapturingHandler();
        var client = new KavitaApiClient(new HttpClient(handler), "http://kavita.example:5000", "secret");

        await client.GetLibrariesAsync(CancellationToken.None);

        Assert.NotNull(handler.Request);
        Assert.Equal("http", handler.Request!.RequestUri!.Scheme);
        Assert.Contains("secret", handler.Request.Headers.GetValues(Mnema.Common.Headers.KavitaAuthKey));
    }

    [Theory]
    [InlineData("kavita.example")]
    [InlineData("ftp://kavita.example")]
    [InlineData("file:///etc/passwd")]
    [InlineData("")]
    public void NonHttpUrls_AreRefused(string url)
    {
        Assert.Throws<KavitaApiException>(() => new KavitaApiClient(new HttpClient(new CapturingHandler()), url, "key"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "API key")]
    [InlineData(HttpStatusCode.Forbidden, "API key")]
    [InlineData(HttpStatusCode.NotFound, "not found")]
    [InlineData(HttpStatusCode.InternalServerError, "500")]
    public async Task Failures_AreExplainedToTheUser(HttpStatusCode status, string expected)
    {
        var client = new KavitaApiClient(new HttpClient(new CapturingHandler(status)), "http://kavita.example", "key");

        var ex = await Assert.ThrowsAsync<KavitaApiException>(() => client.GetLibrariesAsync(CancellationToken.None));

        Assert.Contains(expected, ex.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, true)]
    [InlineData(HttpStatusCode.InternalServerError, true)]
    [InlineData(HttpStatusCode.BadRequest, false)]
    public async Task ConnectionFailures_LockTheIntegration(HttpStatusCode status, bool locks)
    {
        var locked = 0;
        var client = new KavitaApiClient(new HttpClient(new CapturingHandler(status)), "http://kavita.example", "key",
            lockIntegration: () => { locked++; return Task.CompletedTask; });

        await Assert.ThrowsAsync<KavitaApiException>(() => client.GetLibrariesAsync(CancellationToken.None));

        Assert.Equal(locks ? 1 : 0, locked);
    }

    [Fact]
    public async Task Unreachable_LocksTheIntegration_AndRefusesFurtherRequests()
    {
        var locked = 0;
        var handler = new CapturingHandler(throwConnectionError: true);
        var client = new KavitaApiClient(new HttpClient(handler), "http://kavita.example", "key",
            lockIntegration: () => { locked++; return Task.CompletedTask; });

        await Assert.ThrowsAsync<KavitaApiException>(() => client.GetLibrariesAsync(CancellationToken.None));
        handler.Reset();
        var ex = await Assert.ThrowsAsync<KavitaApiException>(() => client.GetLibrariesAsync(CancellationToken.None));

        Assert.Equal(1, locked);
        Assert.Contains("locked", ex.Message);
        Assert.Null(handler.Request);
    }

    [Fact]
    public async Task Unreachable_IsExplainedToTheUser()
    {
        var client = new KavitaApiClient(new HttpClient(new CapturingHandler(throwConnectionError: true)), "http://kavita.example", "key");

        var ex = await Assert.ThrowsAsync<KavitaApiException>(() => client.GetLibrariesAsync(CancellationToken.None));

        Assert.Contains("Could not reach", ex.Message);
    }

    [Fact]
    public void KavitaFailures_AreBadRequests()
    {
        Assert.IsAssignableFrom<Mnema.Common.Exceptions.BadRequestException>(new KavitaApiException("x"));
    }
}
