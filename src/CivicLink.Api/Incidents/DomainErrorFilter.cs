using CivicLink.Domain;
using Microsoft.EntityFrameworkCore;

namespace CivicLink.Api.Incidents;

/// <summary>Translates domain rule violations into HTTP problem responses.</summary>
public sealed class DomainErrorFilter : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        try
        {
            return await next(context);
        }
        catch (DomainException e)
        {
            return Results.Problem(
                title: e.Message,
                statusCode: StatusFor(e.Code),
                extensions: new Dictionary<string, object?> { ["code"] = e.Code });
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Problem(
                title: "The incident was changed by someone else. Reload it and try again.",
                statusCode: StatusCodes.Status409Conflict,
                extensions: new Dictionary<string, object?> { ["code"] = "concurrent_update" });
        }
    }

    private static int StatusFor(string code) => code switch
    {
        "forbidden" => StatusCodes.Status403Forbidden,
        "invalid_state" or "own_report" or "not_independent" or "incident_merged" or "incident_hidden"
            => StatusCodes.Status409Conflict,
        _ => StatusCodes.Status400BadRequest
    };
}
