using System;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace In.Web.Middlerwares
{
    public sealed class ErrorHandlingOptions
    {
        /// <summary>Maps a failure to its HTTP status, JSON body and content type.</summary>
        public Func<HttpContext, Exception, ErrorResponse> MapException { get; set; } =
            (_, exception) => ErrorResponse.FromException(exception);

        public JsonSerializerOptions SerializerOptions { get; set; } = new(JsonSerializerDefaults.Web);
    }
}
