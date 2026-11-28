using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SalemNetPOS_02.Models;

namespace SalemNetPOS_02.Services;

public sealed record WhatsAppSendResult(bool Sent, string? MessageId, string? Error);

public interface IWhatsAppCloudApiService
{
    Task<WhatsAppSendResult> SendRechargeConfirmationAsync(CustomerAccount account, decimal amount, double mbAdded, CancellationToken cancellationToken = default);
    Task<WhatsAppSendResult> SendAccountCreatedConfirmationAsync(CustomerAccount account, CancellationToken cancellationToken = default);
    bool IsConfigured { get; }
}

public sealed class WhatsAppCloudApiService : IWhatsAppCloudApiService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<WhatsAppCloudApiService> _logger;

    public WhatsAppCloudApiService(HttpClient httpClient, IConfiguration configuration, ILogger<WhatsAppCloudApiService> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Get("WhatsApp:PhoneNumberId", "WhatsApp__PhoneNumberId")) &&
        !string.IsNullOrWhiteSpace(Get("WhatsApp:AccessToken", "WhatsApp__AccessToken")) &&
        !string.IsNullOrWhiteSpace(Get("WhatsApp:TemplateName", "WhatsApp__TemplateName"));

    public async Task<WhatsAppSendResult> SendRechargeConfirmationAsync(CustomerAccount account, decimal amount, double mbAdded, CancellationToken cancellationToken = default)
    {
        var templateName = Get("WhatsApp:TemplateName", "WhatsApp__TemplateName");
        var language = Get("WhatsApp:TemplateLanguage", "WhatsApp__TemplateLanguage") ?? "ar";
        return await SendTemplateAsync(account, templateName, language,
            new[] { account.CustomerName ?? "المشترك", amount.ToString("0"), mbAdded.ToString("0") }, cancellationToken);
    }

    public async Task<WhatsAppSendResult> SendAccountCreatedConfirmationAsync(CustomerAccount account, CancellationToken cancellationToken = default)
    {
        var templateName = Get("WhatsApp:AccountCreatedTemplateName", "WhatsApp__AccountCreatedTemplateName");
        var language = Get("WhatsApp:AccountCreatedTemplateLanguage", "WhatsApp__AccountCreatedTemplateLanguage") ?? "ar";
        if (string.IsNullOrWhiteSpace(templateName))
            return new WhatsAppSendResult(false, null, "لم يتم إعداد قالب إنشاء الحساب في WhatsApp بعد.");
        return await SendTemplateAsync(account, templateName, language,
            new[] { account.CustomerName ?? "المشترك", account.AccountSerial }, cancellationToken);
    }

    private async Task<WhatsAppSendResult> SendTemplateAsync(CustomerAccount account, string? templateName, string language, string[] parameters, CancellationToken cancellationToken)
    {
        var phoneNumberId = Get("WhatsApp:PhoneNumberId", "WhatsApp__PhoneNumberId");
        var accessToken = Get("WhatsApp:AccessToken", "WhatsApp__AccessToken");
        var recipient = NormalizePhone(account.CustomerPhone);

        if (string.IsNullOrWhiteSpace(phoneNumberId) || string.IsNullOrWhiteSpace(accessToken) || string.IsNullOrWhiteSpace(templateName))
            return new WhatsAppSendResult(false, null, "إعدادات WhatsApp غير مكتملة.");
        if (string.IsNullOrWhiteSpace(recipient))
            return new WhatsAppSendResult(false, null, "رقم هاتف المشترك غير موجود.");

        object templatePayload = string.Equals(templateName, "hello_world", StringComparison.OrdinalIgnoreCase)
            ? new
            {
                name = templateName,
                language = new { code = language }
            }
            : new
            {
                name = templateName,
                language = new { code = language },
                components = new[]
                {
                    new
                        {
                            type = "body",
                            parameters = parameters.Select(value => (object)new { type = "text", text = value }).ToArray()
                        }
                    }
            };

        var payload = new
        {
            messaging_product = "whatsapp",
            recipient_type = "individual",
            to = recipient,
            type = "template",
            template = templatePayload
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://graph.facebook.com/{Get("WhatsApp:GraphApiVersion", "WhatsApp__GraphApiVersion") ?? "v25.0"}/{phoneNumberId}/messages");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("WhatsApp API rejected message: {StatusCode} {ResponseBody}", response.StatusCode, responseBody);
                return new WhatsAppSendResult(false, null, $"HTTP {(int)response.StatusCode}: {responseBody}");
            }

            using var json = JsonDocument.Parse(responseBody);
            var messageId = json.RootElement.TryGetProperty("messages", out var messages) && messages.GetArrayLength() > 0
                ? messages[0].GetProperty("id").GetString()
                : null;
            return new WhatsAppSendResult(true, messageId, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "WhatsApp API request failed");
            return new WhatsAppSendResult(false, null, ex.Message);
        }
    }

    private string? Get(string key, string environmentKey) => _configuration[key] ?? Environment.GetEnvironmentVariable(environmentKey);

    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("00")) digits = digits[2..];
        if (digits.StartsWith("0")) digits = "967" + digits[1..];
        if (!digits.StartsWith("967")) digits = "967" + digits;
        return digits.Length >= 12 ? digits : null;
    }
}
