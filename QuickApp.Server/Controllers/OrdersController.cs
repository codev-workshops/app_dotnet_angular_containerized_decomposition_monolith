using System.Net;
using Microsoft.AspNetCore.Mvc;
using QuickApp.Core.Services.Shop;
using Shared.Contracts.DTOs;

namespace QuickApp.Server.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Produces("application/json")]
    public class OrdersController(IOrdersService ordersService) : ControllerBase
    {
        [HttpGet]
        [ProducesResponseType(typeof(PagedResult<OrderResponse>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetAll(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] int? customerId = null,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var result = await ordersService.GetOrdersAsync(page, pageSize, customerId, cancellationToken);
                return Ok(result);
            }
            catch (OrderServiceException ex)
            {
                return MapOrderServiceException(ex);
            }
        }

        [HttpGet("{id:int}")]
        [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
        public async Task<IActionResult> GetById(int id, CancellationToken cancellationToken = default)
        {
            try
            {
                var order = await ordersService.GetOrderByIdAsync(id, cancellationToken);
                if (order is null)
                {
                    return NotFound(new ApiErrorResponse(
                        Code: "ORDER_NOT_FOUND",
                        Message: $"Order {id} was not found.",
                        StatusCode: StatusCodes.Status404NotFound,
                        TraceId: HttpContext.TraceIdentifier));
                }

                return Ok(order);
            }
            catch (OrderServiceException ex)
            {
                return MapOrderServiceException(ex);
            }
        }

        [HttpPost]
        [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status201Created)]
        [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> Create(
            [FromBody] CreateOrderRequest request,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var created = await ordersService.CreateOrderAsync(request, cancellationToken);
                return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
            }
            catch (OrderServiceException ex)
            {
                return MapOrderServiceException(ex);
            }
        }

        [HttpPut("{id:int}/status")]
        [ProducesResponseType(typeof(OrderResponse), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
        public async Task<IActionResult> UpdateStatus(
            int id,
            [FromBody] UpdateOrderStatusRequest request,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var updated = await ordersService.UpdateOrderStatusAsync(id, request, cancellationToken);
                return Ok(updated);
            }
            catch (OrderServiceException ex)
            {
                return MapOrderServiceException(ex);
            }
        }

        private IActionResult MapOrderServiceException(OrderServiceException ex)
        {
            var statusCode = (int)(ex.StatusCode ?? HttpStatusCode.BadGateway);
            var payload = ex.ErrorResponse ?? new ApiErrorResponse(
                Code: ex.ErrorCode,
                Message: ex.Message,
                StatusCode: statusCode,
                TraceId: HttpContext.TraceIdentifier);

            return StatusCode(statusCode, payload);
        }
    }
}
