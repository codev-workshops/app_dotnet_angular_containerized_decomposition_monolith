// ---------------------------------------
// Email: quickapp@ebenmonney.com
// Templates: www.ebenmonney.com/templates
// (c) 2024 www.ebenmonney.com/mit-license
// ---------------------------------------

using Shared.Contracts.DTOs;

namespace QuickApp.Core.Services.Shop
{
    public interface IOrdersService
    {
        Task<OrderResponse> CreateOrderAsync(CreateOrderRequest request, CancellationToken cancellationToken = default);
        Task<OrderResponse?> GetOrderByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<PagedResult<OrderResponse>> GetOrdersAsync(int page = 1, int pageSize = 20, int? customerId = null, CancellationToken cancellationToken = default);
        Task<OrderResponse> UpdateOrderStatusAsync(int id, UpdateOrderStatusRequest request, CancellationToken cancellationToken = default);
    }
}
