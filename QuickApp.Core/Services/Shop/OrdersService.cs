// ---------------------------------------
// Email: quickapp@ebenmonney.com
// Templates: www.ebenmonney.com/templates
// (c) 2024 www.ebenmonney.com/mit-license
// ---------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Shared.Contracts.DTOs;

namespace QuickApp.Core.Services.Shop
{
    public class OrdersService(HttpClient httpClient, ILogger<OrdersService> logger) : IOrdersService
    {
        public static JsonSerializerOptions JsonOptions { get; } = CreateJsonOptions();

        public static JsonSerializerOptions CreateJsonOptions()
        {
            var options = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                PropertyNameCaseInsensitive = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.Never
            };
            options.Converters.Add(new JsonStringEnumConverter());
            return options;
        }

        public async Task<OrderResponse> CreateOrderAsync(
            CreateOrderRequest request,
            CancellationToken cancellationToken = default)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, "orders")
            {
                Content = JsonContent.Create(request, options: JsonOptions)
            };

            return (await SendAndDeserializeAsync<OrderResponse>(message, allowNotFoundNull: false, cancellationToken))!;
        }

        public async Task<OrderResponse?> GetOrderByIdAsync(
            int id,
            CancellationToken cancellationToken = default)
        {
            using var message = new HttpRequestMessage(HttpMethod.Get, $"orders/{id}");
            return await SendAndDeserializeAsync<OrderResponse>(message, allowNotFoundNull: true, cancellationToken);
        }

        public async Task<PagedResult<OrderResponse>> GetOrdersAsync(
            int page = 1,
            int pageSize = 20,
            int? customerId = null,
            CancellationToken cancellationToken = default)
        {
            var url = customerId.HasValue
                ? $"orders?page={page}&pageSize={pageSize}&customerId={customerId.Value}"
                : $"orders?page={page}&pageSize={pageSize}";

            using var message = new HttpRequestMessage(HttpMethod.Get, url);
            return (await SendAndDeserializeAsync<PagedResult<OrderResponse>>(message, allowNotFoundNull: false, cancellationToken))!;
        }

        public async Task<OrderResponse> UpdateOrderStatusAsync(
            int id,
            UpdateOrderStatusRequest request,
            CancellationToken cancellationToken = default)
        {
            using var message = new HttpRequestMessage(HttpMethod.Put, $"orders/{id}/status")
            {
                Content = JsonContent.Create(request, options: JsonOptions)
            };

            return (await SendAndDeserializeAsync<OrderResponse>(message, allowNotFoundNull: false, cancellationToken))!;
        }

        private async Task<T?> SendAndDeserializeAsync<T>(
            HttpRequestMessage request,
            bool allowNotFoundNull,
            CancellationToken cancellationToken) where T : class
        {
            request.Headers.TryAddWithoutValidation("X-Correlation-ID", Guid.NewGuid().ToString());

            HttpResponseMessage response;
            try
            {
                logger.LogInformation("Sending {Method} {Uri} to Order service", request.Method, request.RequestUri);
                response = await httpClient.SendAsync(request, cancellationToken);
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Order service request timed out: {Method} {Uri}", request.Method, request.RequestUri);
                throw new OrderServiceException(
                    "ORDER_SERVICE_TIMEOUT",
                    "Order service request timed out.",
                    HttpStatusCode.GatewayTimeout,
                    innerException: ex);
            }
            catch (HttpRequestException ex)
            {
                logger.LogError(ex, "Network error calling Order service: {Method} {Uri}", request.Method, request.RequestUri);
                throw new OrderServiceException(
                    "ORDER_SERVICE_UNAVAILABLE",
                    $"Failed to reach Order service: {ex.Message}",
                    HttpStatusCode.BadGateway,
                    innerException: ex);
            }

            using (response)
            {
                if (allowNotFoundNull && response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }

                var rawBody = await response.Content.ReadAsStringAsync(cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    var errorPayload = TryParseError(rawBody);
                    var errorCode = errorPayload?.Code ?? MapStatusToErrorCode(response.StatusCode);
                    var errorMessage = errorPayload?.Message ?? $"Order service returned HTTP {(int)response.StatusCode}.";

                    logger.LogWarning(
                        "Order service returned {StatusCode} ({ErrorCode}) for {Method} {Uri}",
                        (int)response.StatusCode, errorCode, request.Method, request.RequestUri);

                    throw new OrderServiceException(errorCode, errorMessage, response.StatusCode, errorPayload);
                }

                try
                {
                    var deserialized = JsonSerializer.Deserialize<T>(rawBody, JsonOptions);
                    if (deserialized is null)
                    {
                        throw new OrderServiceException(
                            "ORDER_SERVICE_MALFORMED_RESPONSE",
                            "Order service returned a null JSON payload.",
                            HttpStatusCode.BadGateway);
                    }

                    return deserialized;
                }
                catch (JsonException ex)
                {
                    logger.LogError(ex, "Failed to deserialize Order service response for {Method} {Uri}", request.Method, request.RequestUri);
                    throw new OrderServiceException(
                        "ORDER_SERVICE_MALFORMED_RESPONSE",
                        "Order service returned malformed JSON.",
                        HttpStatusCode.BadGateway,
                        innerException: ex);
                }
            }
        }

        private static ApiErrorResponse? TryParseError(string rawBody)
        {
            if (string.IsNullOrWhiteSpace(rawBody))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<ApiErrorResponse>(rawBody, JsonOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static string MapStatusToErrorCode(HttpStatusCode statusCode) => statusCode switch
        {
            HttpStatusCode.BadRequest => "VALIDATION_ERROR",
            HttpStatusCode.NotFound => "ORDER_NOT_FOUND",
            _ => "ORDER_SERVICE_ERROR"
        };
    }
}
