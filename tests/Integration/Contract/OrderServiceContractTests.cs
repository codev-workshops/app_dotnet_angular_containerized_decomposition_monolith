using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using QuickApp.Core.Services.Shop;
using QuickApp.IntegrationTests.Fixtures;
using Shared.Contracts.DTOs;

namespace QuickApp.IntegrationTests.Contract;

[Collection(ComposeStackCollection.Name)]
[Trait("Category", "Integration")]
public class OrderServiceContractTests(ComposeStackFixture stack)
{
    private static readonly JsonSerializerOptions JsonOptions = OrdersService.JsonOptions;

    #region POST /orders

    [Fact]
    [Trait("Endpoint", "POST /orders")]
    [Trait("Outcome", "Success")]
    public async Task PostOrders_ValidRequest_Returns201AndMatchesOrderResponseSchema()
    {
        var request = new CreateOrderRequest(
            CustomerId: 1001,
            Comments: "Contract test order",
            Discount: 5.00m,
            Items:
            [
                new CreateOrderItemRequest(1001, "Contract Widget", 50.00m, 2, 0m)
            ]);

        using var response = await stack.OrderServiceClient.PostAsJsonAsync("/orders", request, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().NotBeNull();

        var rawJson = await response.Content.ReadAsStringAsync();
        AssertOrderResponseJsonSchema(rawJson);

        var dto = JsonSerializer.Deserialize<OrderResponse>(rawJson, JsonOptions);
        dto.Should().NotBeNull();
        dto!.Id.Should().BeGreaterThan(0);
        dto.CustomerId.Should().Be(1001);
        dto.Status.Should().Be(OrderStatus.Pending);
        dto.Discount.Should().Be(5.00m);
        dto.TotalAmount.Should().Be(95.00m);
        dto.Comments.Should().Be("Contract test order");
        dto.Items.Should().HaveCount(1);
        dto.Items[0].LineTotal.Should().Be(100.00m);
    }

    [Fact]
    [Trait("Endpoint", "POST /orders")]
    [Trait("Outcome", "400")]
    public async Task PostOrders_InvalidBody_Returns400WithValidationErrorSchema()
    {
        var invalidRequest = new CreateOrderRequest(
            CustomerId: 0,
            Comments: null,
            Discount: -10m,
            Items: []);

        using var response = await stack.OrderServiceClient.PostAsJsonAsync("/orders", invalidRequest, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var rawJson = await response.Content.ReadAsStringAsync();
        AssertApiErrorResponseJsonSchema(rawJson, expectValidationErrors: true);

        var error = JsonSerializer.Deserialize<ApiErrorResponse>(rawJson, JsonOptions);
        error.Should().NotBeNull();
        error!.Code.Should().Be("VALIDATION_ERROR");
        error.StatusCode.Should().Be(400);
        error.Errors.Should().ContainKey("customerId");
        error.Errors.Should().ContainKey("discount");
        error.Errors.Should().ContainKey("items");
    }

    [Fact]
    [Trait("Endpoint", "POST /orders")]
    [Trait("Outcome", "500/timeout")]
    [Trait("FailureMode", "Timeout")]
    public async Task PostOrders_WhenOrderServiceTimesOut_MapsToGatewayTimeout()
    {
        var client = CreateOrdersServiceWithStub(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.Created);
        }, timeout: TimeSpan.FromMilliseconds(50));

        var request = new CreateOrderRequest(1001, null, 0m,
            [new CreateOrderItemRequest(1001, "Item", 10m, 1)]);

        var act = () => client.CreateOrderAsync(request);

        var ex = await act.Should().ThrowAsync<OrderServiceException>();
        ex.Which.ErrorCode.Should().Be("ORDER_SERVICE_TIMEOUT");
        ex.Which.StatusCode.Should().Be(HttpStatusCode.GatewayTimeout);
    }

    #endregion

    #region GET /orders/{id}

    [Fact]
    [Trait("Endpoint", "GET /orders/{id}")]
    [Trait("Outcome", "Success")]
    public async Task GetOrderById_SeededOrder_Returns200AndMatchesOrderResponseSchema()
    {
        using var response = await stack.OrderServiceClient.GetAsync("/orders/1001");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var rawJson = await response.Content.ReadAsStringAsync();
        AssertOrderResponseJsonSchema(rawJson);

        var dto = JsonSerializer.Deserialize<OrderResponse>(rawJson, JsonOptions);
        dto.Should().NotBeNull();
        dto!.Id.Should().Be(1001);
        dto.CustomerId.Should().Be(1001);
        dto.Items.Should().NotBeEmpty();
    }

    [Fact]
    [Trait("Endpoint", "GET /orders/{id}")]
    [Trait("Outcome", "404")]
    public async Task GetOrderById_UnknownId_Returns404WithApiErrorSchema()
    {
        using var response = await stack.OrderServiceClient.GetAsync("/orders/999999");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var rawJson = await response.Content.ReadAsStringAsync();
        AssertApiErrorResponseJsonSchema(rawJson, expectValidationErrors: false);

        var error = JsonSerializer.Deserialize<ApiErrorResponse>(rawJson, JsonOptions);
        error.Should().NotBeNull();
        error!.Code.Should().Be("ORDER_NOT_FOUND");
        error.StatusCode.Should().Be(404);
        error.Message.Should().Contain("999999");
    }

    [Fact]
    [Trait("Endpoint", "GET /orders/{id}")]
    [Trait("Outcome", "500/timeout")]
    [Trait("FailureMode", "ServerError")]
    public async Task GetOrderById_WhenOrderServiceReturns500_ThrowsOrderServiceException()
    {
        var errorPayload = new ApiErrorResponse("INTERNAL_ERROR", "Database unavailable", 500, null, "trace-500");
        var client = CreateOrdersServiceWithStub((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new StringContent(JsonSerializer.Serialize(errorPayload, JsonOptions), Encoding.UTF8, "application/json")
        }));

        var act = () => client.GetOrderByIdAsync(1001);

        var ex = await act.Should().ThrowAsync<OrderServiceException>();
        ex.Which.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
        ex.Which.ErrorCode.Should().Be("INTERNAL_ERROR");
        ex.Which.ErrorResponse.Should().NotBeNull();
    }

    #endregion

    #region GET /orders

    [Fact]
    [Trait("Endpoint", "GET /orders")]
    [Trait("Outcome", "Success")]
    public async Task GetOrders_Returns200WithPaginationShape()
    {
        using var response = await stack.OrderServiceClient.GetAsync("/orders?page=1&pageSize=10");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var rawJson = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;

        root.ValueKind.Should().Be(JsonValueKind.Object);
        root.TryGetProperty("items", out var itemsProp).Should().BeTrue();
        itemsProp.ValueKind.Should().Be(JsonValueKind.Array);
        root.TryGetProperty("page", out var pageProp).Should().BeTrue();
        pageProp.GetInt32().Should().Be(1);
        root.TryGetProperty("pageSize", out var pageSizeProp).Should().BeTrue();
        pageSizeProp.GetInt32().Should().Be(10);
        root.TryGetProperty("totalCount", out var totalCountProp).Should().BeTrue();
        totalCountProp.GetInt32().Should().BeGreaterOrEqualTo(2);
        root.TryGetProperty("totalPages", out var totalPagesProp).Should().BeTrue();
        totalPagesProp.GetInt32().Should().BeGreaterOrEqualTo(1);

        var paged = JsonSerializer.Deserialize<PagedResult<OrderResponse>>(rawJson, JsonOptions);
        paged.Should().NotBeNull();
        paged!.Items.Should().NotBeEmpty();
    }

    [Fact]
    [Trait("Endpoint", "GET /orders")]
    [Trait("Outcome", "500/timeout")]
    [Trait("FailureMode", "NetworkError")]
    public async Task GetOrders_WhenNetworkFails_MapsToBadGateway()
    {
        var client = CreateOrdersServiceWithStub((_, _) =>
            throw new HttpRequestException("Connection refused"));

        var act = () => client.GetOrdersAsync(1, 10, customerId: 1001);

        var ex = await act.Should().ThrowAsync<OrderServiceException>();
        ex.Which.ErrorCode.Should().Be("ORDER_SERVICE_UNAVAILABLE");
        ex.Which.StatusCode.Should().Be(HttpStatusCode.BadGateway);
    }

    #endregion

    #region PUT /orders/{id}/status

    [Fact]
    [Trait("Endpoint", "PUT /orders/{id}/status")]
    [Trait("Outcome", "Success")]
    public async Task PutOrderStatus_ValidStatus_Returns200WithUpdatedOrder()
    {
        // Create a fresh order so we don't mutate seeded rows unexpectedly
        var created = await CreateOrderViaApiAsync(1002);
        var update = new UpdateOrderStatusRequest(OrderStatus.Processing, "Packed for shipping");

        using var response = await stack.OrderServiceClient.PutAsJsonAsync(
            $"/orders/{created.Id}/status", update, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        var rawJson = await response.Content.ReadAsStringAsync();
        AssertOrderResponseJsonSchema(rawJson);

        var updated = JsonSerializer.Deserialize<OrderResponse>(rawJson, JsonOptions);
        updated.Should().NotBeNull();
        updated!.Id.Should().Be(created.Id);
        updated.Status.Should().Be(OrderStatus.Processing);
        updated.UpdatedAt.Should().NotBeNull();
    }

    [Fact]
    [Trait("Endpoint", "PUT /orders/{id}/status")]
    [Trait("Outcome", "400")]
    public async Task PutOrderStatus_InvalidStatus_Returns400WithValidationErrorSchema()
    {
        var invalidPayload = new StringContent("""{"status":"NotAValidStatus"}""", Encoding.UTF8, "application/json");

        using var response = await stack.OrderServiceClient.PutAsync("/orders/1001/status", invalidPayload);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var rawJson = await response.Content.ReadAsStringAsync();
        AssertApiErrorResponseJsonSchema(rawJson, expectValidationErrors: true);
    }

    [Fact]
    [Trait("Endpoint", "PUT /orders/{id}/status")]
    [Trait("Outcome", "404")]
    public async Task PutOrderStatus_UnknownId_Returns404WithApiErrorSchema()
    {
        var update = new UpdateOrderStatusRequest(OrderStatus.Shipped);

        using var response = await stack.OrderServiceClient.PutAsJsonAsync("/orders/999999/status", update, JsonOptions);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var rawJson = await response.Content.ReadAsStringAsync();
        AssertApiErrorResponseJsonSchema(rawJson, expectValidationErrors: false);

        var error = JsonSerializer.Deserialize<ApiErrorResponse>(rawJson, JsonOptions);
        error.Should().NotBeNull();
        error!.Code.Should().Be("ORDER_NOT_FOUND");
        error.StatusCode.Should().Be(404);
    }

    [Fact]
    [Trait("Endpoint", "PUT /orders/{id}/status")]
    [Trait("Outcome", "500/timeout")]
    [Trait("FailureMode", "MalformedResponse")]
    public async Task PutOrderStatus_WhenOrderServiceReturnsMalformedJson_ThrowsMalformedResponseException()
    {
        var client = CreateOrdersServiceWithStub((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{not-valid-json", Encoding.UTF8, "application/json")
        }));

        var act = () => client.UpdateOrderStatusAsync(1001, new UpdateOrderStatusRequest(OrderStatus.Shipped));

        var ex = await act.Should().ThrowAsync<OrderServiceException>();
        ex.Which.ErrorCode.Should().Be("ORDER_SERVICE_MALFORMED_RESPONSE");
        ex.Which.StatusCode.Should().Be(HttpStatusCode.BadGateway);
    }

    #endregion

    #region HTTP Client Error-Handling Branch Coverage

    [Fact]
    [Trait("FailureMode", "MalformedResponse")]
    public async Task OrdersService_NullJsonBody_ThrowsMalformedResponseException()
    {
        var client = CreateOrdersServiceWithStub((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("null", Encoding.UTF8, "application/json")
        }));

        var act = () => client.GetOrdersAsync();

        var ex = await act.Should().ThrowAsync<OrderServiceException>();
        ex.Which.ErrorCode.Should().Be("ORDER_SERVICE_MALFORMED_RESPONSE");
        ex.Which.StatusCode.Should().Be(HttpStatusCode.BadGateway);
    }

    [Fact]
    [Trait("FailureMode", "ServerError")]
    public async Task OrdersService_NonJsonErrorBodies_FallbackStatusMappingCovered()
    {
        var badRequestClient = CreateOrdersServiceWithStub((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("", Encoding.UTF8, "text/plain")
        }));
        var ex400 = await FluentActions.Awaiting(() => badRequestClient.CreateOrderAsync(
            new CreateOrderRequest(1, null, 0m, []))).Should().ThrowAsync<OrderServiceException>();
        ex400.Which.ErrorCode.Should().Be("VALIDATION_ERROR");

        var notFoundOnUpdateClient = CreateOrdersServiceWithStub((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("not-json-404", Encoding.UTF8, "text/plain")
        }));
        var ex404 = await FluentActions.Awaiting(() => notFoundOnUpdateClient.UpdateOrderStatusAsync(
            999, new UpdateOrderStatusRequest(OrderStatus.Cancelled))).Should().ThrowAsync<OrderServiceException>();
        ex404.Which.ErrorCode.Should().Be("ORDER_NOT_FOUND");

        var serverErrorClient = CreateOrdersServiceWithStub((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Content = new StringContent("upstream down", Encoding.UTF8, "text/plain")
        }));
        var ex503 = await FluentActions.Awaiting(() => serverErrorClient.GetOrdersAsync()).Should().ThrowAsync<OrderServiceException>();
        ex503.Which.ErrorCode.Should().Be("ORDER_SERVICE_ERROR");
        ex503.Which.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task OrdersService_DirectClient_CoversHappyPathsAnd404Null()
    {
        var directClient = new OrdersService(
            new HttpClient { BaseAddress = stack.OrderServiceBaseUri },
            NullLogger<OrdersService>.Instance);

        var created = await directClient.CreateOrderAsync(new CreateOrderRequest(
            1001, "Direct client test", 0m,
            [new CreateOrderItemRequest(1001, "Direct Item", 25m, 1)]));
        created.Id.Should().BeGreaterThan(0);

        var fetched = await directClient.GetOrderByIdAsync(created.Id);
        fetched.Should().NotBeNull();
        fetched!.Id.Should().Be(created.Id);

        var missing = await directClient.GetOrderByIdAsync(999998);
        missing.Should().BeNull();

        var list = await directClient.GetOrdersAsync(1, 5, customerId: 1001);
        list.Items.Should().Contain(o => o.Id == created.Id);

        var allList = await directClient.GetOrdersAsync(1, 5);
        allList.TotalCount.Should().BeGreaterOrEqualTo(1);

        var updated = await directClient.UpdateOrderStatusAsync(
            created.Id, new UpdateOrderStatusRequest(OrderStatus.Confirmed));
        updated.Status.Should().Be(OrderStatus.Confirmed);
    }

    #endregion

    private async Task<OrderResponse> CreateOrderViaApiAsync(int customerId)
    {
        var req = new CreateOrderRequest(
            customerId,
            "Helper order",
            0m,
            [new CreateOrderItemRequest(1001, "Helper Product", 19.99m, 1)]);

        using var response = await stack.OrderServiceClient.PostAsJsonAsync("/orders", req, JsonOptions);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<OrderResponse>(JsonOptions))!;
    }

    private static OrdersService CreateOrdersServiceWithStub(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler,
        TimeSpan? timeout = null)
    {
        var httpClient = new HttpClient(new StubHttpMessageHandler(handler))
        {
            BaseAddress = new Uri("http://order-service.test/"),
            Timeout = timeout ?? TimeSpan.FromSeconds(5)
        };
        return new OrdersService(httpClient, NullLogger<OrdersService>.Instance);
    }

    private static void AssertOrderResponseJsonSchema(string rawJson)
    {
        using var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;

        root.ValueKind.Should().Be(JsonValueKind.Object);
        root.GetProperty("id").ValueKind.Should().Be(JsonValueKind.Number);
        root.GetProperty("customerId").ValueKind.Should().Be(JsonValueKind.Number);
        root.GetProperty("status").ValueKind.Should().Be(JsonValueKind.String);
        root.GetProperty("discount").ValueKind.Should().Be(JsonValueKind.Number);
        root.GetProperty("totalAmount").ValueKind.Should().Be(JsonValueKind.Number);
        root.TryGetProperty("comments", out _).Should().BeTrue();
        root.GetProperty("createdAt").ValueKind.Should().Be(JsonValueKind.String);
        root.TryGetProperty("updatedAt", out _).Should().BeTrue();

        var items = root.GetProperty("items");
        items.ValueKind.Should().Be(JsonValueKind.Array);
        foreach (var item in items.EnumerateArray())
        {
            item.GetProperty("id").ValueKind.Should().Be(JsonValueKind.Number);
            item.GetProperty("productId").ValueKind.Should().Be(JsonValueKind.Number);
            item.GetProperty("productName").ValueKind.Should().Be(JsonValueKind.String);
            item.GetProperty("unitPrice").ValueKind.Should().Be(JsonValueKind.Number);
            item.GetProperty("quantity").ValueKind.Should().Be(JsonValueKind.Number);
            item.GetProperty("discount").ValueKind.Should().Be(JsonValueKind.Number);
            item.GetProperty("lineTotal").ValueKind.Should().Be(JsonValueKind.Number);
        }
    }

    private static void AssertApiErrorResponseJsonSchema(string rawJson, bool expectValidationErrors)
    {
        using var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;

        root.ValueKind.Should().Be(JsonValueKind.Object);
        root.GetProperty("code").ValueKind.Should().Be(JsonValueKind.String);
        root.GetProperty("message").ValueKind.Should().Be(JsonValueKind.String);
        root.GetProperty("statusCode").ValueKind.Should().Be(JsonValueKind.Number);
        root.TryGetProperty("traceId", out _).Should().BeTrue();
        root.TryGetProperty("errors", out var errorsProp).Should().BeTrue();

        if (expectValidationErrors)
        {
            errorsProp.ValueKind.Should().Be(JsonValueKind.Object);
            errorsProp.EnumerateObject().Should().NotBeEmpty();
        }
    }
}
