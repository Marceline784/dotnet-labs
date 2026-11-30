using Microsoft.AspNetCore.Mvc;
using Platform.ServiceDefaults.Security;

namespace Payments.Api.Controllers;

public sealed record ProcessPaymentRequest(long UserId, decimal Amount, string Currency = "UAH");
public sealed record RefundRequest(Guid PaymentId, decimal Amount);

/// <summary>
/// Демонстраційний сервіс платежів (заглушки): найчутливіший ресурс, доступ лише в admin (матриця Лаб. 09, таблиця 10).
/// Кожен endpoint перевіряє свій permission локально з JWT.
/// </summary>
[ApiController]
[Route("api/payments")]
[Produces("application/json")]
public sealed class PaymentsController(ILogger<PaymentsController> logger) : ControllerBase
{
    [HttpGet]
    [RequirePermission("payments:read")]
    public IActionResult List() =>
        Ok(new[] { new { id = Guid.Parse("11111111-1111-1111-1111-111111111111"), userId = 1, amount = 199.00m, currency = "UAH", status = "Completed" } });

    [HttpPost("process")]
    [RequirePermission("payments:process")]
    public IActionResult Process(ProcessPaymentRequest request)
    {
        var id = Guid.NewGuid();
        logger.LogInformation("Payment {PaymentId} processed for user {UserId}: {Amount} {Currency}", id, request.UserId, request.Amount, request.Currency);
        return Ok(new { id, status = "Completed" });
    }

    [HttpPost("refund")]
    [RequirePermission("payments:refund")]
    public IActionResult Refund(RefundRequest request)
    {
        logger.LogInformation("Payment {PaymentId} refunded: {Amount}", request.PaymentId, request.Amount);
        return Ok(new { id = request.PaymentId, status = "Refunded" });
    }
}
