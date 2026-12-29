using System.Net;
using System.Security.Authentication;
using System.Text.Json;
using In.Common.Exceptions;
using In.Web.Middlerwares;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Xunit;

namespace In.Web.Tests;

public sealed class ErrorHandlingTests
{
    [Fact]
    public async Task DefaultErrorFormatAndStatusArePreserved()
    {
        await using var host = await WebHost.StartAsync(app =>
        {
            app.MapGet("/validation", () => Task.FromException(new InvalidOperationException("invalid value")));
            app.MapGet("/unauthorized", () => Task.FromException(new AuthException("invalid key")));
            app.MapGet("/failure", () => Task.FromException(new Exception("secret connection string")));
        });

        await AssertError(host.Client, "/validation", HttpStatusCode.BadRequest, "invalid value");
        await AssertError(host.Client, "/unauthorized", HttpStatusCode.Unauthorized, "invalid key");
        await AssertError(host.Client, "/failure", HttpStatusCode.InternalServerError, "An unexpected error occurred.");
    }

    [Fact]
    public void DefaultMappingSupportsLegacyExceptionsAndHttpRequestFailures()
    {
        Assert.Equal(400, ErrorResponse.FromException(new ArgumentNullException("value")).StatusCode);
        Assert.Equal(400, ErrorResponse.FromException(new BadRequestException("invalid")).StatusCode);
        Assert.Equal(401, ErrorResponse.FromException(new UnauthorizedAccessException()).StatusCode);
        Assert.Equal(401, ErrorResponse.FromException(new AuthenticationException()).StatusCode);
        Assert.Equal(413, ErrorResponse.FromException(new BadHttpRequestException("too large", 413)).StatusCode);
    }

    [Fact]
    public async Task CustomErrorMappingCanSetStatusBodyContentTypeAndNaming()
    {
        await using var host = await WebHost.StartAsync(app =>
        {
            app.MapGet("/conflict", (HttpContext context) =>
            {
                context.TraceIdentifier = "trace-123";
                context.Response.StatusCode = 202;
                context.Response.ContentType = "text/plain";
                context.Response.ContentLength = 999;
                context.Response.Headers["X-Stale"] = "stale";
                throw new InvalidOperationException("private details");
            });
            app.MapGet("/unknown", () => Task.FromException(new Exception("private details")));
        }, options =>
        {
            options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
            options.MapException = (context, exception) => exception is InvalidOperationException
                ? new ErrorResponse(409, new { ErrorCode = "conflict", TraceId = context.TraceIdentifier }, "application/problem+json")
                : ErrorResponse.FromException(exception);
        });

        using var response = await host.Client.GetAsync("/conflict");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.False(response.Headers.Contains("X-Stale"));
        Assert.NotEqual(999L, response.Content.Headers.ContentLength);
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("conflict", document.RootElement.GetProperty("error_code").GetString());
        Assert.Equal("trace-123", document.RootElement.GetProperty("trace_id").GetString());
        await AssertError(host.Client, "/unknown", HttpStatusCode.InternalServerError, "An unexpected error occurred.");
    }

    [Fact]
    public async Task RequestSizeLimitCanBeSetInsideEndpoint()
    {
        await using var host = await WebHost.StartAsync(app =>
        {
            app.MapPost("/limited", async context =>
            {
                context.Features.Get<IHttpMaxRequestBodySizeFeature>()!.MaxRequestBodySize = 4;
                await context.Request.Body.CopyToAsync(Stream.Null, context.RequestAborted);
            });
        });

        using var content = new StringContent("12345678", System.Text.Encoding.UTF8, "application/json");
        using var response = await host.Client.PostAsync("/limited", content);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task AbortedRequestDoesNotInvokeErrorFormatterOrWriteResponse()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        using var output = new MemoryStream();
        context.Response.Body = output;
        var middleware = new ErrorHandlingMiddleware(_ => Task.FromCanceled(cancellation.Token),
            new ErrorHandlingOptions { MapException = (_, _) => throw new InvalidOperationException("formatter must not run") },
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ErrorHandlingMiddleware>.Instance);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => middleware.Invoke(context));
        Assert.Equal(0, output.Length);
        Assert.Equal(200, context.Response.StatusCode);
    }

    private static async Task AssertError(HttpClient client, string path, HttpStatusCode status, string message)
    {
        using var response = await client.GetAsync(path);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(message, document.RootElement.GetProperty("message").GetString());
    }
}
