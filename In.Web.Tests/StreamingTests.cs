using System.Net;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace In.Web.Tests;

public sealed class StreamingTests
{
    [Fact]
    public async Task EndpointReceivesFirstRequestChunkBeforeClientFinishesSending()
    {
        var observed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = await WebHost.StartAsync(app =>
        {
            app.MapPost("/upload", async context =>
            {
                var originalStream = context.Request.Body;
                var first = new byte[5];
                await originalStream.ReadExactlyAsync(first, context.RequestAborted);
                Assert.Equal("first", Encoding.UTF8.GetString(first));
                Assert.False(originalStream.CanSeek);
                observed.TrySetResult();
                var second = new byte[6];
                await originalStream.ReadExactlyAsync(second, context.RequestAborted);
                Assert.Same(originalStream, context.Request.Body);
                await context.Response.WriteAsync(Encoding.UTF8.GetString(first) + Encoding.UTF8.GetString(second));
            });
        });

        using var content = new DeferredContent(observed.Task);
        using var response = await host.Client.PostAsync("/upload", content);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("firstsecond", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ClientReceivesFirstResponseChunkBeforeEndpointCompletes()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = await WebHost.StartAsync(app =>
        {
            app.MapGet("/stream", async context =>
            {
                context.Response.ContentType = "text/event-stream";
                await context.Response.WriteAsync("first", context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);
                await release.Task.WaitAsync(TimeSpan.FromSeconds(10), context.RequestAborted);
                await context.Response.WriteAsync("second", context.RequestAborted);
            });
        });

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var response = await host.Client.GetAsync("/stream", HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await using var body = await response.Content.ReadAsStreamAsync(timeout.Token);
            var first = new byte[5];
            await body.ReadExactlyAsync(first, timeout.Token);
            Assert.Equal("first", Encoding.UTF8.GetString(first));
            release.TrySetResult();
            using var reader = new StreamReader(body);
            Assert.Equal("second", await reader.ReadToEndAsync(timeout.Token));
        }
        finally { release.TrySetResult(); }
    }

    [Fact]
    public async Task ExceptionAfterStartTerminatesStreamWithoutAppendingJson()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var mapperCalls = 0;
        await using var host = await WebHost.StartAsync(app =>
        {
            app.MapGet("/partial", async context =>
            {
                context.Response.ContentType = "text/event-stream";
                await context.Response.WriteAsync("prefix", context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);
                await release.Task.WaitAsync(TimeSpan.FromSeconds(10), context.RequestAborted);
                throw new InvalidOperationException("internal streaming error");
            });
        }, options =>
        {
            options.MapException = (_, error) =>
            {
                Interlocked.Increment(ref mapperCalls);
                return In.Web.Middlerwares.ErrorResponse.FromException(error);
            };
        });

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var response = await host.Client.GetAsync("/partial", HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            await using var body = await response.Content.ReadAsStreamAsync(timeout.Token);
            var prefix = new byte[6];
            await body.ReadExactlyAsync(prefix, timeout.Token);
            Assert.Equal("prefix", Encoding.UTF8.GetString(prefix));
            release.TrySetResult();

            await Assert.ThrowsAnyAsync<IOException>(async () =>
            {
                var remaining = new byte[128];
                await body.ReadAsync(remaining, timeout.Token);
            });
            Assert.Equal(0, Volatile.Read(ref mapperCalls));
        }
        finally { release.TrySetResult(); }
    }

    [Fact]
    public async Task ClientDisconnectCancelsStreamingWithoutFormattingAnError()
    {
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var mapperCalls = 0;
        await using var host = await WebHost.StartAsync(app =>
        {
            app.MapGet("/cancel", async context =>
            {
                context.Response.ContentType = "text/event-stream";
                await context.Response.WriteAsync("prefix", context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
                }
                catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
                {
                    disconnected.TrySetResult();
                    throw;
                }
            });
        }, options =>
        {
            options.MapException = (_, error) =>
            {
                Interlocked.Increment(ref mapperCalls);
                return In.Web.Middlerwares.ErrorResponse.FromException(error);
            };
        });

        using (var response = await host.Client.GetAsync("/cancel", HttpCompletionOption.ResponseHeadersRead))
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var body = await response.Content.ReadAsStreamAsync(timeout.Token);
            var prefix = new byte[6];
            await body.ReadExactlyAsync(prefix, timeout.Token);
            Assert.Equal("prefix", Encoding.UTF8.GetString(prefix));
        }

        await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, Volatile.Read(ref mapperCalls));
    }

    private sealed class DeferredContent : HttpContent
    {
        private readonly Task _observed;

        public DeferredContent(Task observed)
        {
            _observed = observed;
            Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        }

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context)
        {
            await stream.WriteAsync("first"u8.ToArray());
            await stream.FlushAsync();
            await _observed.WaitAsync(TimeSpan.FromSeconds(5));
            await stream.WriteAsync("second"u8.ToArray());
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
