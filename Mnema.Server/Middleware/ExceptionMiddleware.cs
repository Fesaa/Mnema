using System;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Mnema.API.Localization;
using Mnema.Common.Exceptions;
using Mnema.Common.Localization;

namespace Mnema.Server.Middleware;

public record ApiException(int Status, string? Message = null, string? Details = null);

public class ExceptionMiddleware(RequestDelegate next, ILogger<ExceptionMiddleware> logger, ILocalizationService localizationService)
{
    private static readonly JsonSerializerOptions JsonSerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly LocalizedText InternalError = new("errors.internal");

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (OperationCanceledException ex)
        {
            context.Response.StatusCode = (int) HttpStatusCode.InternalServerError;
            logger.LogTrace(ex, "An operation was cancelled");
        }
        catch (Exception ex)
        {
            var errorMessage = await GetMessage(ex);
            var statusCode = ex switch
            {
                BadRequestException => HttpStatusCode.BadRequest,
                MnemaException => HttpStatusCode.InternalServerError,
                NotImplementedException => HttpStatusCode.NotImplemented,
                UnauthorizedAccessException => HttpStatusCode.Unauthorized,
                ForbiddenException => HttpStatusCode.Forbidden,
                NotFoundException => HttpStatusCode.NotFound,
                _ => HttpStatusCode.InternalServerError
            };

            if (statusCode == HttpStatusCode.InternalServerError)
                logger.LogError(ex, "An exception occurred while handling an http request.");

            context.Response.ContentType = "application/json";
            context.Response.StatusCode = (int)statusCode;

            var details = context.User.Identity?.IsAuthenticated ?? false ? ex.StackTrace : null;

            var response = new ApiException(context.Response.StatusCode, errorMessage, details);
            var json = JsonSerializer.Serialize(response, JsonSerializerOptions);

            await context.Response.WriteAsync(json);
        }
    }

    private async Task<string> GetMessage(Exception ex)
    {
        try
        {
            if (ex is LocalizedException localized)
                return localized.Localize(await localizationService.GetLocalizerAsync());

            if (string.IsNullOrEmpty(ex.Message))
                return InternalError.Localize(await localizationService.GetLocalizerAsync());
        }
        catch (Exception localizationException)
        {
            logger.LogWarning(localizationException, "Failed to translate an error message, using the default language");
        }

        return string.IsNullOrEmpty(ex.Message) ? InternalError.ToDefaultLanguage() : ex.Message;
    }
}
