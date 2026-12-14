using System.Net;
using Shared.Contracts.DTOs;

namespace QuickApp.Core.Services.Shop;

public class OrderServiceException : Exception
{
    public HttpStatusCode? StatusCode { get; }
    public string ErrorCode { get; }
    public ApiErrorResponse? ErrorResponse { get; }

    public OrderServiceException(
        string errorCode,
        string message,
        HttpStatusCode? statusCode = null,
        ApiErrorResponse? errorResponse = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
        StatusCode = statusCode;
        ErrorResponse = errorResponse;
    }
}
