using System.Net;
using Cqrs.Domain.Features.Ordering.QueryResult;
using System.Net.Http.Json;
using Xunit;
using Xunit.Abstractions;

namespace Cqrs.FlowTests;

public sealed class BalanceFlowTests(ITestOutputHelper output)
{
    [Fact]
    public async Task SimpleFlow()
    {
        await using var api = await WebProcess.StartAsync("Cqrs.Simple");
        try { await VerifyBalanceFlow(api.Client); }
        finally { output.WriteLine(api.Output); }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task NatsFlow()
    {
        var url = Environment.GetEnvironmentVariable("NATS_TEST_URL") ?? "nats://127.0.0.1:4222";
        await using var worker = await WebProcess.StartAsync("Cqrs.Nats", "--Nats:Role=Worker", $"--Nats:Url={url}");
        await using var api = await WebProcess.StartAsync("Cqrs.Nats", "--Nats:Role=Api", $"--Nats:Url={url}");
        Assert.NotEqual(worker.Id, api.Id);
        using var workerResponse = await worker.Client.GetAsync("/user/1/balance");
        Assert.Equal(HttpStatusCode.NotFound, workerResponse.StatusCode);
        using var workerListResponse = await worker.Client.GetAsync("/balances");
        Assert.Equal(HttpStatusCode.NotFound, workerListResponse.StatusCode);
        try { await VerifyBalanceFlow(api.Client); }
        finally
        {
            output.WriteLine(api.Output);
            output.WriteLine(worker.Output);
        }
    }

    [Fact]
    [Trait("Category", "Integration")]
    public async Task NatsCombinedFlow()
    {
        var url = Environment.GetEnvironmentVariable("NATS_TEST_URL") ?? "nats://127.0.0.1:4222";
        await using var api = await WebProcess.StartAsync("Cqrs.Nats", "--Nats:Role=Combined", $"--Nats:Url={url}");
        try { await VerifyBalanceFlow(api.Client); }
        finally { output.WriteLine(api.Output); }
    }

    private static async Task VerifyBalanceFlow(HttpClient api)
    {
        Assert.Equal(0m, await Balance(api, 1));
        Assert.Equal(0m, await Balance(api, 2));
        await Change(api, 1, "125.50", HttpStatusCode.NoContent);
        Assert.Equal(125.50m, await Balance(api, 1));
        await Change(api, 2, "7", HttpStatusCode.NoContent);
        await Change(api, 1, "-25.50", HttpStatusCode.NoContent);
        Assert.Equal(100m, await Balance(api, 1));
        Assert.Equal(7m, await Balance(api, 2));
        await Change(api, 1, "0", HttpStatusCode.BadRequest);
        await Change(api, 0, "9", HttpStatusCode.BadRequest);
        Assert.Equal(100m, await Balance(api, 1));
        Assert.Equal(7m, await Balance(api, 2));
        await VerifyGenericQuery(api);
    }

    private static async Task VerifyGenericQuery(HttpClient api)
    {
        var first = await api.GetFromJsonAsync<BalancePage>("/balances?page=1&pageSize=1");
        Assert.Equal(2, first.TotalCount);
        Assert.Equal(1, first.Page);
        Assert.Equal(1, first.PageSize);
        Assert.Equal(new BalanceItem(1, 100m), Assert.Single(first.Items));

        var second = await api.GetFromJsonAsync<BalancePage>("/balances?page=2&pageSize=1");
        Assert.Equal(2, second.TotalCount);
        Assert.Equal(new BalanceItem(2, 7m), Assert.Single(second.Items));

        var filtered = await api.GetFromJsonAsync<BalancePage>("/balances?minBalance=50");
        Assert.Equal(1, filtered.TotalCount);
        Assert.Equal(new BalanceItem(1, 100m), Assert.Single(filtered.Items));

        var mapped = await api.GetFromJsonAsync<BalancePage>("/balances?mapped=true&pageSize=1");
        Assert.Equal(2, mapped.TotalCount);
        Assert.Equal(new BalanceItem(1, 100m), Assert.Single(mapped.Items));
        var summary = await api.GetFromJsonAsync<BalanceSummary>("/balances/summary");
        Assert.Equal(new BalanceSummary(2, 107m, 7m, 100m, 53.5m), summary);

        var empty = await api.GetFromJsonAsync<BalancePage>("/balances?minBalance=101");
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.TotalCount);
        using var invalid = await api.GetAsync("/balances?page=0&pageSize=101");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    private static Task<decimal> Balance(HttpClient api, int userId) =>
        api.GetFromJsonAsync<decimal>($"/user/{userId}/balance");

    private static async Task Change(HttpClient api, int userId, string amount, HttpStatusCode expected)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["amount"] = amount });
        using var response = await api.PostAsync($"/user/{userId}/balance", content);
        Assert.True(response.StatusCode == expected, $"Expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
    }
}
