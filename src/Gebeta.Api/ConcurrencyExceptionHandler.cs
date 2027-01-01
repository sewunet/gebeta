using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gebeta.Api;

/// <summary>
/// Turns a write over a newer version of a record (someone else saved it in the meantime) into a 409 Problem Details response, so nothing is
/// overwritten and the person reloads the record and tries again.
/// </summary>
internal sealed class ConcurrencyExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public const string Code = "concurrency.changed";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DbUpdateConcurrencyException)
        {
            return false;
        }

        httpContext.Response.StatusCode = StatusCodes.Status409Conflict;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Someone else changed this record at the same moment, so nothing was saved. Reload it and try again.",
                Type = $"https://gebeta.app/errors/{Code}",
                Extensions = { ["code"] = Code },
            },
        }).ConfigureAwait(false);
    }
}
