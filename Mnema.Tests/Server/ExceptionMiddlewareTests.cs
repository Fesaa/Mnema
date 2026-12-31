using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Mnema.API.Localization;
using Mnema.Common.Exceptions;
using Mnema.Server.Middleware;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Mnema.Tests.Server;

public class ExceptionMiddlewareTests
{
    private readonly ILocalizationService _localizationService = Substitute.For<ILocalizationService>();

    public ExceptionMiddlewareTests()
    {
        var localizer = Substitute.For<IStringLocalizer>();
        localizer[Arg.Any<string>()].Returns(c => new LocalizedString(c.Arg<string>(), $"translated {c.Arg<string>()}"));
        localizer[Arg.Any<string>(), Arg.Any<object[]>()]
            .Returns(c => new LocalizedString(c.Arg<string>(), $"translated {c.Arg<string>()} {string.Join(',', c.Arg<object[]>())}"));

        _localizationService.GetLocalizerAsync().ReturnsForAnyArgs(localizer);
    }

    [Fact]
    public async Task LocalizedException_IsTranslated()
    {
        var response = await Handle(new BadRequestException("errors.file-not-found", "a.cbz"));

        Assert.Equal((400, "translated errors.file-not-found a.cbz"), response);
    }

    [Fact]
    public async Task NotFound_IsTranslated()
    {
        Assert.Equal((404, "translated errors.not-found"), await Handle(new NotFoundException()));
    }

    [Fact]
    public async Task OtherException_KeepsItsMessage()
    {
        Assert.Equal((500, "boom"), await Handle(new InvalidOperationException("boom")));
    }

    [Fact]
    public async Task EmptyMessage_IsReplaced()
    {
        Assert.Equal((500, "translated errors.internal"), await Handle(new InvalidOperationException(string.Empty)));
    }

    [Fact]
    public async Task UnknownLanguage_FallsBackToTheDefaultLanguage()
    {
        _localizationService.GetLocalizerAsync().ThrowsAsyncForAnyArgs(new InvalidOperationException("database is down"));

        var response = await Handle(new BadRequestException("errors.file-not-found", "a.cbz"));

        Assert.Equal((400, "File not found: a.cbz"), response);
    }

    private async Task<(int Status, string? Message)> Handle(Exception exception)
    {
        var context = new DefaultHttpContext();
        using var body = new MemoryStream();
        context.Response.Body = body;

        var middleware = new ExceptionMiddleware(_ => Task.FromException(exception),
            NullLogger<ExceptionMiddleware>.Instance, _localizationService);
        await middleware.InvokeAsync(context);

        using var json = JsonDocument.Parse(body.ToArray());
        return (context.Response.StatusCode, json.RootElement.GetProperty("message").GetString());
    }
}
