using MedCore.Api.Common;
using MedCore.Application.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MedCore.Api.Common;

/// <summary>
/// Wraps every successful action result in { success, data, meta } so clients
/// never have to special-case an endpoint.
/// </summary>
public class EnvelopeResultFilter : IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ObjectResult { Value: not null } result)
        {
            var value = result.Value;
            var type = value.GetType();

            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(PagedResult<>))
            {
                var items = type.GetProperty("Items")!.GetValue(value);
                var page = (int)type.GetProperty("Page")!.GetValue(value)!;
                var pageSize = (int)type.GetProperty("PageSize")!.GetValue(value)!;
                var total = (int)type.GetProperty("Total")!.GetValue(value)!;
                var totalPages = (int)type.GetProperty("TotalPages")!.GetValue(value)!;

                context.Result = new ObjectResult(new
                {
                    success = true,
                    data = items,
                    meta = new { page, limit = pageSize, total, totalPages },
                    message = "OK"
                })
                { StatusCode = result.StatusCode };
            }
            else
            {
                context.Result = new ObjectResult(new { success = true, data = value, message = "OK" })
                {
                    StatusCode = result.StatusCode
                };
            }
        }

        await next();
    }
}
