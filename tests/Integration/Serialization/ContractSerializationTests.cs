extern alias OrderApi;

using System.Text.Json;
using FluentAssertions;
using QuickApp.Core.Services.Shop;
using Shared.Contracts.DTOs;

namespace QuickApp.IntegrationTests.Serialization;

[Trait("Category", "Integration")]
public class ContractSerializationTests
{
    private static readonly JsonSerializerOptions MonolithOptions = OrdersService.CreateJsonOptions();
    private static readonly JsonSerializerOptions OrderServiceOptions = OrderApi::Order.API.OrderServiceJsonOptions.Create();

    [Fact]
    public void CreateOrderRequest_RoundTripsBetweenMonolithAndOrderService_WithoutDataLoss()
    {
        var original = new CreateOrderRequest(
            CustomerId: 42,
            Comments: "Leave at front desk",
            Discount: 12.50m,
            Items:
            [
                new CreateOrderItemRequest(10, "Mechanical Keyboard", 149.99m, 2, 5.00m),
                new CreateOrderItemRequest(11, "USB-C Cable", 19.95m, 1, 0m)
            ]);

        // Monolith -> OrderService
        var fromMonolith = JsonSerializer.Serialize(original, MonolithOptions);
        fromMonolith.Should().Contain("\"customerId\":42");
        fromMonolith.Should().Contain("\"productName\":\"Mechanical Keyboard\"");
        var inOrderService = JsonSerializer.Deserialize<CreateOrderRequest>(fromMonolith, OrderServiceOptions);
        inOrderService.Should().BeEquivalentTo(original);

        // OrderService -> Monolith
        var fromOrderService = JsonSerializer.Serialize(inOrderService, OrderServiceOptions);
        var backInMonolith = JsonSerializer.Deserialize<CreateOrderRequest>(fromOrderService, MonolithOptions);
        backInMonolith.Should().BeEquivalentTo(original);
    }

    [Fact]
    public void CreateOrderRequest_WithNullComments_PreservesNullAcrossBothSides()
    {
        var original = new CreateOrderRequest(
            CustomerId: 7,
            Comments: null,
            Discount: 0m,
            Items: [new CreateOrderItemRequest(1, "Mouse", 29.99m, 1)]);

        var json = JsonSerializer.Serialize(original, MonolithOptions);
        json.Should().Contain("\"comments\":null");

        var roundTripped = JsonSerializer.Deserialize<CreateOrderRequest>(json, OrderServiceOptions);
        roundTripped.Should().BeEquivalentTo(original);
        roundTripped!.Comments.Should().BeNull();
    }

    [Theory]
    [InlineData(OrderStatus.Pending)]
    [InlineData(OrderStatus.Confirmed)]
    [InlineData(OrderStatus.Processing)]
    [InlineData(OrderStatus.Shipped)]
    [InlineData(OrderStatus.Delivered)]
    [InlineData(OrderStatus.Cancelled)]
    public void OrderResponse_AllEnumValuesAndNullables_RoundTripAcrossBothSettings(OrderStatus status)
    {
        var createdAt = new DateTime(2026, 12, 14, 10, 30, 0, DateTimeKind.Utc);
        var original = new OrderResponse(
            Id: 501,
            CustomerId: 42,
            Status: status,
            Discount: 5.00m,
            TotalAmount: 195.00m,
            Comments: null,
            CreatedAt: createdAt,
            UpdatedAt: status == OrderStatus.Pending ? null : createdAt.AddMinutes(15),
            Items:
            [
                new OrderItemResponse(1, 10, "Keyboard", 100.00m, 2, 0m, 200.00m)
            ]);

        // OrderService -> Monolith
        var fromOrderService = JsonSerializer.Serialize(original, OrderServiceOptions);
        fromOrderService.Should().Contain($"\"status\":\"{status}\"");
        var inMonolith = JsonSerializer.Deserialize<OrderResponse>(fromOrderService, MonolithOptions);
        inMonolith.Should().BeEquivalentTo(original);

        // Monolith -> OrderService
        var fromMonolith = JsonSerializer.Serialize(inMonolith, MonolithOptions);
        var backInOrderService = JsonSerializer.Deserialize<OrderResponse>(fromMonolith, OrderServiceOptions);
        backInOrderService.Should().BeEquivalentTo(original);
    }

    [Fact]
    public void ApiErrorResponse_WithAndWithoutValidationErrors_RoundTripsAcrossBothSettings()
    {
        var withErrors = new ApiErrorResponse(
            Code: "VALIDATION_ERROR",
            Message: "One or more validation errors occurred.",
            StatusCode: 400,
            Errors: new Dictionary<string, string[]>
            {
                ["customerId"] = ["CustomerId must be greater than 0."],
                ["items"] = ["At least one order item is required."]
            },
            TraceId: "trace-abc-123");

        var json1 = JsonSerializer.Serialize(withErrors, OrderServiceOptions);
        var inMonolith = JsonSerializer.Deserialize<ApiErrorResponse>(json1, MonolithOptions);
        inMonolith.Should().BeEquivalentTo(withErrors);

        var withoutErrors = new ApiErrorResponse(
            Code: "ORDER_NOT_FOUND",
            Message: "Order 999 was not found.",
            StatusCode: 404,
            Errors: null,
            TraceId: null);

        var json2 = JsonSerializer.Serialize(withoutErrors, MonolithOptions);
        var inOrderService = JsonSerializer.Deserialize<ApiErrorResponse>(json2, OrderServiceOptions);
        inOrderService.Should().BeEquivalentTo(withoutErrors);
        inOrderService!.Errors.Should().BeNull();
        inOrderService.TraceId.Should().BeNull();
    }

    [Theory]
    [InlineData("{invalid json")]
    [InlineData("""{"id":1,"customerId":"not-a-number","status":"Pending","discount":0,"totalAmount":10,"createdAt":"2026-12-14T00:00:00Z","items":[]}""")]
    [InlineData("""{"id":1,"customerId":1,"status":"UnknownStatusValue","discount":0,"totalAmount":10,"createdAt":"2026-12-14T00:00:00Z","items":[]}""")]
    public void MalformedOrderResponsePayload_FailsDeserializationPredictably_OnBothSides(string malformedJson)
    {
        var monolithAct = () => JsonSerializer.Deserialize<OrderResponse>(malformedJson, MonolithOptions);
        var orderServiceAct = () => JsonSerializer.Deserialize<OrderResponse>(malformedJson, OrderServiceOptions);

        monolithAct.Should().Throw<JsonException>();
        orderServiceAct.Should().Throw<JsonException>();
    }
}
