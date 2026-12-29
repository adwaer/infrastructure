using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace In.Web.Middlerwares
{
    public class ErrorHandlingMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ErrorHandlingOptions _options;
        private readonly ILogger<ErrorHandlingMiddleware> _logger;

        public ErrorHandlingMiddleware(RequestDelegate next)
            : this(next, new ErrorHandlingOptions(), NullLogger<ErrorHandlingMiddleware>.Instance)
        {
        }

        public ErrorHandlingMiddleware(RequestDelegate next, ErrorHandlingOptions options,
            ILogger<ErrorHandlingMiddleware> logger)
        {
            _next = next;
            _options = options;
            _logger = logger;
        }

        public async Task Invoke(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            // Kestrel owns a started response or an aborted connection. Re-throw the
            // original exception so the host can terminate the stream correctly.
            catch (Exception exception) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
            {
                var error = _options.MapException(context, exception);
                if (error.StatusCode >= StatusCodes.Status500InternalServerError)
                    _logger.LogError(exception, "Request failed with status {StatusCode}", error.StatusCode);

                context.Response.Clear();
                context.Response.StatusCode = error.StatusCode;
                context.Response.Headers.CacheControl = "no-store";
                await context.Response.WriteAsJsonAsync(error.Body, _options.SerializerOptions,
                    error.ContentType, context.RequestAborted);
            }
        }
    }
}
