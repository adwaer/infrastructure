using System;
using System.Net.Mime;
using System.Security.Authentication;
using In.Common.Exceptions;
using Microsoft.AspNetCore.Http;

namespace In.Web.Middlerwares
{
    public sealed record ErrorResponse(int StatusCode, object Body, string ContentType = MediaTypeNames.Application.Json)
    {
        /// <summary>
        /// The default mapping preserves existing client error statuses and the message envelope.
        /// Server errors return a generic message; applications can explicitly customize the mapping.
        /// </summary>
        public static ErrorResponse FromException(Exception exception)
        {
            var statusCode = exception switch
            {
                BadHttpRequestException badRequest => badRequest.StatusCode,
                ArgumentNullException or InvalidOperationException or BadRequestException => StatusCodes.Status400BadRequest,
                UnauthorizedAccessException or AuthenticationException or AuthException => StatusCodes.Status401Unauthorized,
                _ => StatusCodes.Status500InternalServerError
            };

            var message = statusCode >= StatusCodes.Status500InternalServerError
                ? "An unexpected error occurred."
                : exception.Message;
            return new ErrorResponse(statusCode, new MiddlewareExceptionWrapper(message));
        }
    }
}
