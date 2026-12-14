using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using QuickApp.Core.Services.Shop;
using QuickApp.IntegrationTests.Fixtures;
using Shared.Contracts.DTOs;

namespace QuickApp.IntegrationTests.E2E;

[Collection(ComposeStackCollection.Name)]
[Trait("Category", "Integration")]
public class OrderFlowTests(ComposeStackFixture stack)
{
    private static readonly JsonSerializerOptions JsonOptions = OrdersService.JsonOptions;

    private sealed record CreateCustomerPayload(
        string Name,
        string Email,
        string PhoneNumber,
        string Address,
        string City,
        string Gender);

    private sealed record CustomerResponsePayload(
        int Id,
        string Name,
        string Email,
        string? PhoneNumber,
        string? Address,
        string? City,
        string? Gender);

    [Fact]
    public async Task CreateCustomer_PlaceOrderThroughMonolith_PersistsInOrderServiceDb_AndLogsOutboundRequest()
    {
        // 1. Create a customer via the monolith API
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];
        var createCustomer = new CreateCustomerPayload(
            Name: $"E2E Customer {uniqueSuffix}",
            Email: $"e2e-{uniqueSuffix}@quickapp.test",
            PhoneNumber: "+1-555-9999",
            Address: "42 Integration Ave",
            City: "Colombo",
            Gender: "Female");

        using var customerResponse = await stack.MonolithClient.PostAsJsonAsync("/api/customer", createCustomer, JsonOptions);
        customerResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var createdCustomer = await customerResponse.Content.ReadFromJsonAsync<CustomerResponsePayload>(JsonOptions);
        createdCustomer.Should().NotBeNull();
        createdCustomer!.Id.Should().BeGreaterThan(0);

        // 2. Place an order through the monolith's order endpoint
        var createOrder = new CreateOrderRequest(
            CustomerId: createdCustomer.Id,
            Comments: $"E2E order {uniqueSuffix}",
            Discount: 15.00m,
            Items:
            [
                new CreateOrderItemRequest(1001, "Test Laptop Pro", 1000.00m, 1, 0m),
                new CreateOrderItemRequest(1002, "Test Mechanical Keyboard", 150.00m, 2, 10.00m)
            ]);

        using var orderResponse = await stack.MonolithClient.PostAsJsonAsync("/api/orders", createOrder, JsonOptions);
        orderResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var monolithOrder = await orderResponse.Content.ReadFromJsonAsync<OrderResponse>(JsonOptions);
        monolithOrder.Should().NotBeNull();
        monolithOrder!.Id.Should().BeGreaterThan(0);
        monolithOrder.CustomerId.Should().Be(createdCustomer.Id);
        monolithOrder.Status.Should().Be(OrderStatus.Pending);
        monolithOrder.Discount.Should().Be(15.00m);
        // Line 1: 1000, Line 2: (150*2 - 10) = 290, Subtotal: 1290 - 15 = 1275
        monolithOrder.TotalAmount.Should().Be(1275.00m);
        monolithOrder.Items.Should().HaveCount(2);

        // 3. Verify persistence directly in the order-service PostgreSQL database
        await using (var conn = await stack.OpenOrderDbConnectionAsync())
        {
            await using var cmd = new NpgsqlCommand(
                "SELECT id, customer_id, status, discount, total_amount, comments FROM orders WHERE id = @id",
                conn);
            cmd.Parameters.AddWithValue("id", monolithOrder.Id);

            await using var reader = await cmd.ExecuteReaderAsync();
            (await reader.ReadAsync()).Should().BeTrue("order placed via monolith must exist in order-service database");
            reader.GetInt32(0).Should().Be(monolithOrder.Id);
            reader.GetInt32(1).Should().Be(createdCustomer.Id);
            reader.GetString(2).Should().Be(OrderStatus.Pending.ToString());
            reader.GetDecimal(3).Should().Be(15.00m);
            reader.GetDecimal(4).Should().Be(1275.00m);
            reader.GetString(5).Should().Be($"E2E order {uniqueSuffix}");
        }

        // 4. Verify via order-service GET /orders/{id} and correlate with monolith response
        using var orderServiceGet = await stack.OrderServiceClient.GetAsync($"/orders/{monolithOrder.Id}");
        orderServiceGet.StatusCode.Should().Be(HttpStatusCode.OK);
        var persistedOrder = await orderServiceGet.Content.ReadFromJsonAsync<OrderResponse>(JsonOptions);
        persistedOrder.Should().BeEquivalentTo(monolithOrder, opts => opts
            .Using<DateTime>(ctx => ctx.Subject.Should().BeCloseTo(ctx.Expectation, TimeSpan.FromMilliseconds(1)))
            .WhenTypeIs<DateTime>());

        // 5. Verify via order-service access logs that the monolith issued the outbound HTTP request
        var logs = await ComposeStackFixture.ReadOrderServiceDockerLogsAsync(300);
        logs.Should().Contain("[OrderServiceAccess] POST /orders -> 201",
            "order-service access logs must confirm the monolith issued an outbound POST /orders over HTTP");
    }

    [Fact]
    public async Task PlaceOrderThroughMonolith_WithRecordingDelegatingHandler_ConfirmsOutboundHttpRequest()
    {
        var recorder = new RecordingDelegatingHandler();

        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Test");
                builder.UseSetting("DatabaseProvider", "PostgreSQL");
                builder.UseSetting("ConnectionStrings:DefaultConnection", stack.MonolithDbConnectionString);
                builder.UseSetting("OrderService:BaseUrl", stack.OrderServiceBaseUri.ToString());
                builder.UseSetting("OrderService:TimeoutSeconds", "15");
                builder.ConfigureServices(services =>
                {
                    services.AddSingleton(recorder);
                    services.AddHttpClient<IOrdersService, OrdersService>(client =>
                    {
                        client.BaseAddress = stack.OrderServiceBaseUri;
                        client.Timeout = TimeSpan.FromSeconds(15);
                    }).AddHttpMessageHandler<RecordingDelegatingHandler>();
                });
            });

        using var client = factory.CreateClient();

        var createOrder = new CreateOrderRequest(
            CustomerId: 1001,
            Comments: "DelegatingHandler E2E verification",
            Discount: 0m,
            Items: [new CreateOrderItemRequest(1002, "Test Mechanical Keyboard", 149.50m, 1)]);

        using var response = await client.PostAsJsonAsync("/api/orders", createOrder, JsonOptions);
        response.StatusCode.Should().Be(HttpStatusCode.Created);

        var created = await response.Content.ReadFromJsonAsync<OrderResponse>(JsonOptions);
        created.Should().NotBeNull();
        created!.TotalAmount.Should().Be(149.50m);

        recorder.RecordedCalls.Should().ContainSingle(call =>
            call.Method == HttpMethod.Post
            && call.RequestUri != null
            && call.RequestUri.AbsolutePath == "/orders"
            && !string.IsNullOrWhiteSpace(call.CorrelationId)
            && call.StatusCode == HttpStatusCode.Created);
    }
}
