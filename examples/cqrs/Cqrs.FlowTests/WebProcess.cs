using System.Collections.Concurrent;
using System.Diagnostics;

namespace Cqrs.FlowTests;

internal sealed class WebProcess : IAsyncDisposable
{
    private readonly Process process;
    private readonly ConcurrentQueue<string> output = new();
    private readonly TaskCompletionSource<Uri> listening = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public HttpClient Client { get; private set; }
    public int Id => process.Id;
    public string Output => string.Join(Environment.NewLine, output);

    private WebProcess(string assembly, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, assembly + ".dll"));
        start.ArgumentList.Add("--urls=http://127.0.0.1:0");
        start.ArgumentList.Add("--Logging:LogLevel:Microsoft.Hosting.Lifetime=Information");
        start.ArgumentList.Add("--ConnectionStrings:DefaultConnection=");
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        process = new Process { StartInfo = start, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => ReadLine(e.Data);
        process.ErrorDataReceived += (_, e) => ReadLine(e.Data);
        process.Exited += (_, _) => listening.TrySetException(new InvalidOperationException("Web host exited"));
        if (!process.Start()) throw new InvalidOperationException("Unable to start web host");
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
    }

    private void ReadLine(string line)
    {
        if (line == null) return;
        output.Enqueue(line);
        const string prefix = "Now listening on: ";
        var index = line.IndexOf(prefix, StringComparison.Ordinal);
        if (index >= 0 && Uri.TryCreate(line[(index + prefix.Length)..].Trim(), UriKind.Absolute, out var address))
            listening.TrySetResult(address);
    }

    public static async Task<WebProcess> StartAsync(string assembly, params string[] arguments)
    {
        var host = new WebProcess(assembly, arguments);
        try
        {
            var address = await host.listening.Task.WaitAsync(TimeSpan.FromSeconds(30));
            host.Client = new HttpClient { BaseAddress = address, Timeout = TimeSpan.FromSeconds(15) };
            using var response = await host.Client.GetAsync("/");
            response.EnsureSuccessStatusCode();
            return host;
        }
        catch (Exception ex)
        {
            await host.DisposeAsync();
            throw new InvalidOperationException($"{assembly} failed to start:{Environment.NewLine}{string.Join(Environment.NewLine, host.output)}", ex);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Client?.Dispose();
        if (!process.HasExited) process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync();
        process.Dispose();
    }
}
