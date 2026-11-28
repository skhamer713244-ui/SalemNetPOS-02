using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SalemNetPOS_02.Controllers;

const string verifyToken = "ci-verify-token";
const string appSecret = "ci-app-secret";

Run("Verify accepts the correct token", () =>
{
    var controller = CreateController(out _);
    var result = controller.Verify("subscribe", verifyToken, "ci-challenge");
    var response = Require<ContentResult>(result);
    Check(response.Content == "ci-challenge", "challenge body mismatch");
    Check(response.ContentType == "text/plain", "content type mismatch");
});

Run("Verify rejects the wrong token", () =>
{
    var controller = CreateController(out _);
    var result = controller.Verify("subscribe", "wrong-token", "ci-challenge");
    Require<UnauthorizedResult>(result);
});

await RunAsync("Receive accepts a valid HMAC signature", async () =>
{
    const string payload = "{\"object\":\"whatsapp_business_account\"}";
    var controller = CreateController(out var context);
    context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(payload));
    context.Request.Headers["X-Hub-Signature-256"] = "sha256=" + Sign(payload, appSecret);
    var result = await controller.Receive(CancellationToken.None);
    Require<OkResult>(result);
});

await RunAsync("Receive rejects an invalid HMAC signature", async () =>
{
    var controller = CreateController(out var context);
    context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("{}"));
    context.Request.Headers["X-Hub-Signature-256"] = "sha256=invalid";
    var result = await controller.Receive(CancellationToken.None);
    Require<UnauthorizedResult>(result);
});

await RunAsync("Receive rejects a missing App Secret", async () =>
{
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["WhatsApp:VerifyToken"] = verifyToken })
        .Build();
    var controller = new WhatsAppWebhookController(configuration, NullLogger<WhatsAppWebhookController>.Instance);
    var context = new DefaultHttpContext
    {
        Request = { Body = new MemoryStream(Encoding.UTF8.GetBytes("{}")) }
    };
    controller.ControllerContext = new ControllerContext { HttpContext = context };
    var result = await controller.Receive(CancellationToken.None);
    Require<UnauthorizedResult>(result);
});

Console.WriteLine("Webhook CI checks passed.");

void Run(string name, Action test)
{
    try
    {
        test();
        Console.WriteLine($"PASS: {name}");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"FAIL: {name}: {ex.Message}");
        Environment.ExitCode = 1;
    }
}

async Task RunAsync(string name, Func<Task> test)
{
    try
    {
        await test();
        Console.WriteLine($"PASS: {name}");
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"FAIL: {name}: {ex.Message}");
        Environment.ExitCode = 1;
    }
}

WhatsAppWebhookController CreateController(out DefaultHttpContext context)
{
    var configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WhatsApp:VerifyToken"] = verifyToken,
            ["WhatsApp:AppSecret"] = appSecret
        })
        .Build();
    var controller = new WhatsAppWebhookController(configuration, NullLogger<WhatsAppWebhookController>.Instance);
    context = new DefaultHttpContext();
    controller.ControllerContext = new ControllerContext { HttpContext = context };
    return controller;
}

string Sign(string payload, string secret)
{
    using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
    return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
}

T Require<T>(IActionResult result) where T : IActionResult
{
    return result is T expected ? expected : throw new InvalidOperationException($"Expected {typeof(T).Name}, got {result.GetType().Name}");
}

void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
