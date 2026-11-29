using System.Diagnostics;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Recommendations.Api.Metrics;

/// <summary>
/// Вимірює тривалість кожної дії контролера для ВСІХ виконань, включно з невдалими (інакше картина продуктивності викривлена).
/// Тег operation = «Controller.Action»: фіксований набір значень, тому кардинальність низька.
/// </summary>
public sealed class MetricsActionFilter(RecommendationMetrics metrics) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var route = context.ActionDescriptor.RouteValues;
        route.TryGetValue("controller", out var controller);
        route.TryGetValue("action", out var action);
        var operation = $"{controller}.{action}";

        metrics.RequestStarted();
        var sw = Stopwatch.StartNew();
        var success = false;
        try
        {
            var executed = await next();
            success = executed.Exception is null;
        }
        finally
        {
            metrics.RequestFinished(operation, success, sw.Elapsed.TotalMilliseconds);
        }
    }
}
