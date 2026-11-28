using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;

namespace SalemNetPOS_02.Controllers;

[ApiController]
[Route("api/whatsapp/webhook")]
public sealed class WhatsAppWebhookController : ControllerBase
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<WhatsAppWebhookController> _logger;

    public WhatsAppWebhookController(IConfiguration configuration, ILogger<WhatsAppWebhookController> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    [HttpGet]
    public IActionResult Verify([FromQuery(Name = "hub.mode")] string? mode,
        [FromQuery(Name = "hub.verify_token")] string? verifyToken,
        [FromQuery(Name = "hub.challenge")] string? challenge)
    {
        var expected = Get("WhatsApp:VerifyToken", "WhatsApp__VerifyToken");
        if (mode == "subscribe" && !string.IsNullOrWhiteSpace(expected) &&
            CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(verifyToken ?? string.Empty)))
            return Content(challenge ?? string.Empty, "text/plain");
        return Unauthorized();
    }

    [HttpPost]
    public async Task<IActionResult> Receive(CancellationToken cancellationToken)
    {
        Request.EnableBuffering();
        using var reader = new StreamReader(Request.Body, Encoding.UTF8, leaveOpen: true);
        var payload = await reader.ReadToEndAsync(cancellationToken);
        Request.Body.Position = 0;

        if (!ValidateSignature(payload)) return Unauthorized();
        _logger.LogInformation("Received WhatsApp webhook payload: {Payload}", payload);
        return Ok();
    }

    private bool ValidateSignature(string payload)
    {
        var appSecret = Get("WhatsApp:AppSecret", "WhatsApp__AppSecret");
        if (string.IsNullOrWhiteSpace(appSecret)) return false;
        var header = Request.Headers["X-Hub-Signature-256"].ToString();
        if (!header.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase)) return false;
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(appSecret));
        var expected = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
        var received = header[7..];
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(received));
    }

    private string? Get(string key, string environmentKey) => _configuration[key] ?? Environment.GetEnvironmentVariable(environmentKey);
}
