using System.Diagnostics;
using Npgsql;

namespace QuickApp.IntegrationTests.Fixtures;

[CollectionDefinition(Name)]
public class ComposeStackCollection : ICollectionFixture<ComposeStackFixture>
{
    public const string Name = "ComposeStack";
}

public sealed class ComposeStackFixture : IAsyncLifetime
{
    public Uri MonolithBaseUri { get; } = new(
        Environment.GetEnvironmentVariable("MONOLITH_BASE_URL") ?? "http://localhost:5000");

    public Uri OrderServiceBaseUri { get; } = new(
        Environment.GetEnvironmentVariable("ORDER_SERVICE_BASE_URL") ?? "http://localhost:5003");

    public string OrderDbConnectionString { get; } =
        Environment.GetEnvironmentVariable("ORDER_DB_CONNECTION_STRING")
        ?? "Host=localhost;Port=5433;Database=orderdb;Username=postgres;Password=postgres";

    public string MonolithDbConnectionString { get; } =
        Environment.GetEnvironmentVariable("MONOLITH_DB_CONNECTION_STRING")
        ?? "Host=localhost;Port=5433;Database=quickappdb;Username=postgres;Password=postgres";

    public HttpClient MonolithClient { get; private set; } = null!;
    public HttpClient OrderServiceClient { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        MonolithClient = new HttpClient { BaseAddress = MonolithBaseUri, Timeout = TimeSpan.FromSeconds(15) };
        OrderServiceClient = new HttpClient { BaseAddress = OrderServiceBaseUri, Timeout = TimeSpan.FromSeconds(15) };

        await WaitForHealthyAsync(OrderServiceClient, "order-service");
        await WaitForHealthyAsync(MonolithClient, "monolith");
    }

    public Task DisposeAsync()
    {
        MonolithClient?.Dispose();
        OrderServiceClient?.Dispose();
        return Task.CompletedTask;
    }

    public async Task<NpgsqlConnection> OpenOrderDbConnectionAsync()
    {
        var conn = new NpgsqlConnection(OrderDbConnectionString);
        await conn.OpenAsync();
        return conn;
    }

    public static async Task<string> ReadOrderServiceDockerLogsAsync(int tailLines = 200)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "docker",
            Arguments = $"logs --tail {tailLines} quickapp-test-order-service",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to start docker logs process.");

        var stdout = await process.StandardOutput.ReadToEndAsync();
        var stderr = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        return stdout + Environment.NewLine + stderr;
    }

    private static async Task WaitForHealthyAsync(HttpClient client, string serviceName)
    {
        var deadline = DateTime.UtcNow.AddSeconds(45);
        Exception? lastError = null;

        while (DateTime.UtcNow < deadline)
        {
            try
            {
                using var response = await client.GetAsync("/healthz");
                if (response.IsSuccessStatusCode)
                {
                    return;
                }

                lastError = new HttpRequestException(
                    $"{serviceName} /healthz returned {(int)response.StatusCode}");
            }
            catch (Exception ex)
            {
                lastError = ex;
            }

            await Task.Delay(500);
        }

        throw new TimeoutException(
            $"Service '{serviceName}' at {client.BaseAddress} did not become healthy in time. " +
            "Ensure `docker compose -f docker-compose.test.yml up -d` is running.",
            lastError);
    }
}
