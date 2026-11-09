using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Eleven.Api.Middleware;

public class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger, IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An unhandled exception occurred: {Message}", ex.Message);
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        context.Response.ContentType = "application/problem+json";

        ProblemDetails problemDetails;

        if (exception is DbUpdateConcurrencyException)
        {
            context.Response.StatusCode = (int)HttpStatusCode.Conflict;
            problemDetails = new ProblemDetails
            {
                Status = (int)HttpStatusCode.Conflict,
                Title = "Concurrency Conflict",
                Type = "https://datatracker.ietf.org/doc/html/rfc7807",
                Detail = "The record has been modified or deleted by another operation. Please refresh and try again.",
                Instance = context.Request.Path
            };
        }
        else if (exception is BadHttpRequestException badHttpEx)
        {
            context.Response.StatusCode = badHttpEx.StatusCode;
            problemDetails = new ProblemDetails
            {
                Status = badHttpEx.StatusCode,
                Title = badHttpEx.StatusCode == StatusCodes.Status413PayloadTooLarge ? "Payload Too Large" : "Bad Request",
                Type = "https://datatracker.ietf.org/doc/html/rfc7807",
                Detail = badHttpEx.Message,
                Instance = context.Request.Path
            };
        }
        else if (exception is InvalidDataException && exception.Message.Contains("limit", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            problemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status413PayloadTooLarge,
                Title = "Payload Too Large",
                Type = "https://datatracker.ietf.org/doc/html/rfc7807",
                Detail = "The uploaded file exceeds the maximum allowed size.",
                Instance = context.Request.Path
            };
        }
        else
        {
            context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;
            problemDetails = new ProblemDetails
            {
                Status = (int)HttpStatusCode.InternalServerError,
                Title = "An unexpected error occurred",
                Type = "https://datatracker.ietf.org/doc/html/rfc7807",
                Detail = _env.IsDevelopment() ? exception.ToString() : "An error occurred while processing your request.",
                Instance = context.Request.Path
            };
        }

        var json = JsonSerializer.Serialize(problemDetails, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        await context.Response.WriteAsync(json);
    }
}

