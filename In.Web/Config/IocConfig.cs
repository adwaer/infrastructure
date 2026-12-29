using System;
using In.Web.Middlerwares;
using Microsoft.AspNetCore.Builder;

namespace In.Web.Config
{
    public static class IocConfig
    {
        public static IApplicationBuilder UseErrorsMiddleware(this IApplicationBuilder app) =>
            app.UseErrorsMiddleware(_ => { });

        public static IApplicationBuilder UseErrorsMiddleware(this IApplicationBuilder app,
            Action<ErrorHandlingOptions> configure)
        {
            ArgumentNullException.ThrowIfNull(configure);
            var options = new ErrorHandlingOptions();
            configure(options);
            ArgumentNullException.ThrowIfNull(options.MapException);
            ArgumentNullException.ThrowIfNull(options.SerializerOptions);
            return app.UseMiddleware<ErrorHandlingMiddleware>(options);
        }
    }
}
