using EBookStore.Web.Models;
using EBookStore.Web.Service;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Mvc;
using System.Text;

namespace EBookStore.Web.Controllers.Api
{
    [ApiController]
    [Route("api/payment")]
    public class PaymentController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly IPaymentService _paymentService;
        private readonly ILogger<PaymentController> _logger;

        public PaymentController(
            IConfiguration configuration,
            IPaymentService paymentService,
            ILogger<PaymentController> logger)
        {
            _configuration = configuration;
            _paymentService = paymentService;
            _logger = logger;
        }

        // ── POST /api/payment/create ──────────────────────────
        // React se POST bhejo amount + billing info ke saath
        [HttpPost("create")]
        public IActionResult CreatePayment([FromBody] PaymentCreateRequest request)
        {
            // Validation
            if (request.Amount <= 0)
                return BadRequest(new { message = "Amount must be greater than 0" });

            if (string.IsNullOrWhiteSpace(request.Billing.Name))
                return BadRequest(new { message = "Billing name required" });

            if (string.IsNullOrWhiteSpace(request.Billing.Email))
                return BadRequest(new { message = "Billing email required" });

            var accessCode = _configuration["CcAvenue:AccessCode"]
                             ?? throw new InvalidOperationException("CcAvenue:AccessCode missing");

            // Unique order ID — timestamp + random suffix
            string orderId = "ORD" + DateTime.Now.ToString("yyyyMMddHHmmss")
                             + Guid.NewGuid().ToString("N")[..6].ToUpper();

            try
            {
                string encRequest = _paymentService.CreateEncryptedRequest(
                    request.Amount, orderId, request.Billing);

                _logger.LogInformation("Payment created | OrderId={OrderId} | Amount={Amount}",
                    orderId, request.Amount);

                return Ok(new PaymentCreateResponse
                {
                    EncRequest = encRequest,
                    AccessCode = accessCode,
                    OrderId = orderId,
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Payment create failed for OrderId={OrderId}", orderId);
                return StatusCode(500, new { message = "Payment initialization failed" });
            }
        }

        // ── POST /api/payment/success ─────────────────────────
        // CCAvenue yahan redirect karta hai payment success pe
        [HttpPost("success")]
        public IActionResult Success([FromForm] string encResp)
        {
            if (string.IsNullOrWhiteSpace(encResp))
                return BadRequest(new { message = "encResp missing" });

            try
            {
                string decrypted = _paymentService.Decrypt(encResp);
                var data = ParseResponse(decrypted);

                var orderId = data.GetValueOrDefault("order_id", "");
                var trackingId = data.GetValueOrDefault("tracking_id", "");
                var orderStatus = data.GetValueOrDefault("order_status", "");
                var failureMessage = data.GetValueOrDefault("failure_message", "");

                _logger.LogInformation(
                    "Payment success | OrderId={OrderId} | Status={Status} | TrackingId={TrackingId}",
                    orderId, orderStatus, trackingId);

                // TODO: yahan apna database update karo — order status save karo
                // await _orderService.UpdateOrderStatus(orderId, orderStatus, trackingId);

                // React app pe redirect karo result ke saath
                var reactUrl = _configuration["App:ReactBaseUrl"] ?? "http://localhost:3000";
                return Redirect($"{reactUrl}/payment/result?status={orderStatus}&orderId={orderId}&trackingId={trackingId}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Payment success decrypt failed");
                return StatusCode(500, new { message = "Payment response processing failed" });
            }
        }

        // ── POST /api/payment/failure ─────────────────────────
        // CCAvenue yahan redirect karta hai payment fail pe
        [HttpPost("failure")]
        public IActionResult Failure([FromForm] string encResp)
        {
            if (string.IsNullOrWhiteSpace(encResp))
                return BadRequest(new { message = "encResp missing" });

            try
            {
                string decrypted = _paymentService.Decrypt(encResp);
                var data = ParseResponse(decrypted);

                var orderId = data.GetValueOrDefault("order_id", "");
                var orderStatus = data.GetValueOrDefault("order_status", "Failure");
                var failureMessage = data.GetValueOrDefault("failure_message", "Payment failed");

                _logger.LogWarning(
                    "Payment failure | OrderId={OrderId} | Reason={Reason}",
                    orderId, failureMessage);

                var reactUrl = _configuration["App:ReactBaseUrl"] ?? "http://localhost:3000";
                return Redirect($"{reactUrl}/payment/result?status=Failure&orderId={orderId}&reason={Uri.EscapeDataString(failureMessage)}");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Payment failure decrypt failed");
                return StatusCode(500, new { message = "Payment response processing failed" });
            }
        }

        // ── Helper: response string → Dictionary ─────────────
        // Safe parsing — "=" value mein bhi ho sakti hai
        private static Dictionary<string, string> ParseResponse(string decrypted)
        {
            var dict = new Dictionary<string, string>();
            foreach (var item in decrypted.Split('&'))
            {
                var index = item.IndexOf('=');
                if (index > 0)
                {
                    var key = item[..index];
                    var value = item[(index + 1)..];
                    dict[key] = Uri.UnescapeDataString(value);
                }
            }
            return dict;
        }
    }
}