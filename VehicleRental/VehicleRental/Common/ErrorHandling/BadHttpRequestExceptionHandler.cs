using Microsoft.AspNetCore.Diagnostics;

namespace VehicleRental.Common.ErrorHandling;

internal sealed class BadHttpRequestExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception,
        CancellationToken cancellationToken)
    {
        if (exception is not BadHttpRequestException badHttpRequestException) return false;

        httpContext.Response.StatusCode = badHttpRequestException.StatusCode;
        await httpContext.Response.WriteAsJsonAsync(exception.Message, cancellationToken);

        return true;
    }
}
