using System.Data.Common;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Shared.Application.Constants;
using Shared.Application.Exceptions;
using Shared.Application.Models;
using Shared.Web.Extensions;

namespace Shared.Web.Middleware
{
    public class GlobalExceptionMiddleware
    {
        private readonly RequestDelegate _next;
        private readonly ILogger<GlobalExceptionMiddleware> _logger;

        public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
        {
            _next = next;
            _logger = logger;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            try
            {
                await _next(context);
            }
            catch (Exception ex) when (!context.Response.HasStarted)
            {
                await HandleExceptionAsync(context, ex);
            }
        }

        private async Task HandleExceptionAsync(HttpContext context, Exception exception)
        {
            var (statusCode, errorCode, message) = MapExceptionToResponse(exception);

            if (statusCode >= StatusCodes.Status500InternalServerError)
            {
                _logger.LogError(exception, "An exception occurred: {Message}. ErrorCode: {ErrorCode}, StatusCode: {StatusCode}",
                    exception.Message, errorCode, statusCode);
            }
            else
            {
                _logger.LogWarning(exception, "Request failed: {Message}. ErrorCode: {ErrorCode}, StatusCode: {StatusCode}",
                    exception.Message, errorCode, statusCode);
            }

            var response = ApiResponse<object>.ErrorResponse(message, errorCode);

            context.Response.ContentType = "application/json";
            context.Response.StatusCode = statusCode;

            var json = JsonSerializer.Serialize(response, ServiceDefaultsExtensions.JsonOptions);
            await context.Response.WriteAsync(json, Encoding.UTF8);
        }

        private static (int statusCode, string errorCode, string message) MapExceptionToResponse(Exception exception)
        {
            return exception switch
            {
                BusinessLogicException => (
                    StatusCodes.Status409Conflict,
                    ErrorCodes.BUSINESS_LOGIC_ERROR,
                    exception.Message
                ),
                RequestValidationException => (
                    StatusCodes.Status400BadRequest,
                    ErrorCodes.VALIDATION_FAILED,
                    exception.Message
                ),
                ExternalServiceUnavailableException => (
                    StatusCodes.Status503ServiceUnavailable,
                    ErrorCodes.SERVICE_UNAVAILABLE,
                    exception.Message
                ),
                DbUpdateConcurrencyException => (
                    StatusCodes.Status409Conflict,
                    ErrorCodes.BUSINESS_LOGIC_ERROR,
                    "The data was changed by another request. Please retry."
                ),
                DbUpdateException or DbException => (
                    StatusCodes.Status500InternalServerError,
                    ErrorCodes.DATABASE_ERROR,
                    "Database operation failed"
                ),
                NullReferenceException => (
                    StatusCodes.Status500InternalServerError,
                    ErrorCodes.NULL_REFERENCE_ERROR,
                    "Null reference error occurred"
                ),
                IndexOutOfRangeException => (
                    StatusCodes.Status500InternalServerError,
                    ErrorCodes.INDEX_OUT_OF_RANGE_ERROR,
                    "Index out of range error occurred"
                ),
                ArgumentException => (
                    StatusCodes.Status400BadRequest,
                    ErrorCodes.INVALID_ARGUMENT,
                    exception is ArgumentNullException ? "Required argument is null" : "Invalid argument provided"
                ),
                InvalidOperationException => (
                    StatusCodes.Status400BadRequest,
                    ErrorCodes.INVALID_OPERATION,
                    "Invalid operation"
                ),
                KeyNotFoundException => (
                    StatusCodes.Status404NotFound,
                    ErrorCodes.ENTITY_NOT_FOUND,
                    "Requested entity not found"
                ),
                UnauthorizedAccessException => (
                    StatusCodes.Status401Unauthorized,
                    ErrorCodes.UNAUTHORIZED_ACCESS,
                    "Unauthorized access"
                ),
                _ => (
                    StatusCodes.Status500InternalServerError,
                    ErrorCodes.INTERNAL_SERVER_ERROR,
                    "An unexpected error occurred"
                )
            };
        }
    }
}
