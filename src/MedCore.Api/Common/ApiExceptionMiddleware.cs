using System.Net;
using System.Text.Json;
using FluentValidation;
using MedCore.Api.Common;
using MedCore.Domain.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedCore.Api.Common;

/// <summary>
/// One place that turns exceptions into the PRD's error envelope. Nothing else
/// in the pipeline invents an error shape.
/// </summary>
public class ApiExceptionMiddleware(RequestDelegate next, ILogger<ApiExceptionMiddleware> logger, IWebHostEnvironment environment)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (DomainException ex)
        {
            await WriteAsync(context, ex.StatusCode, new ApiError(ex.Code, ex.Message));
        }
        catch (ValidationException ex)
        {
            var details = ex.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
            await WriteAsync(context, (int)HttpStatusCode.UnprocessableEntity,
                new ApiError("VALIDATION_FAILED", "One or more fields are not valid.", details));
        }
        catch (DbUpdateConcurrencyException ex)
        {
            if (environment.IsDevelopment())
            {
                var entities = string.Join(",", ex.Entries.Select(e => $"{e.Entity.GetType().Name}:{e.State}"));
                await WriteAsync(context, (int)HttpStatusCode.Conflict,
                    new ApiError("CONCURRENCY_CONFLICT", $"Conflict on {entities}."));
                return;
            }

            await WriteAsync(context, (int)HttpStatusCode.Conflict,
                new ApiError("CONCURRENCY_CONFLICT", "This record changed while you were editing it. Reload and try again."));
        }
        catch (BadHttpRequestException ex)
        {
            await WriteAsync(context, (int)HttpStatusCode.BadRequest, new ApiError("BAD_REQUEST", ex.Message));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
            var detail = environment.IsDevelopment()
                ? $"Something went wrong on our side. The incident has been logged. [{ex.GetType().Name}: {ex.Message}]"
                : "Something went wrong on our side. The incident has been logged.";
            await WriteAsync(context, (int)HttpStatusCode.InternalServerError, new ApiError("INTERNAL_ERROR", detail));
        }
    }

    private static async Task WriteAsync(HttpContext context, int statusCode, ApiError error)
    {
        if (context.Response.HasStarted) return;

        context.Response.Clear();
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.WriteAsync(JsonSerializer.Serialize(new ApiFailure { Error = error }, Options));
    }
}
