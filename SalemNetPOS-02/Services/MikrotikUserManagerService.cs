using System;
using System.Globalization;
using tik4net;

namespace SalemNetPOS_02.Services;

public sealed record MikrotikRechargeRequest(
    string AccountSerial,
    string? CustomerPhone,
    decimal Amount,
    string PosCode);

public sealed record MikrotikRechargeResult(
    string ProfileName,
    double MbAdded,
    int ValidityDays,
    string UserId,
    bool CreatedUser,
    bool Verified,
    int PreviousProfileCount);

public sealed record MikrotikAccountCreationRequest(
    string AccountSerial,
    string? CustomerPhone,
    string PosCode);

public interface IMikrotikUserManagerService
{
    MikrotikRechargeResult CreateAccount(MikrotikAccountCreationRequest request);
    MikrotikRechargeResult Recharge(MikrotikRechargeRequest request);
    bool UserExists(string accountSerial);
}

public sealed class MikrotikUserManagerService : IMikrotikUserManagerService
{
    private const string Customer = "admin";
    private readonly IConfiguration _configuration;

    public MikrotikUserManagerService(IConfiguration configuration) => _configuration = configuration;

    public bool UserExists(string accountSerial)
    {
        using var conn = Open();
        var rows = conn.CreateCommand("/tool/user-manager/user/print", conn.CreateParameter("?username", accountSerial)).ExecuteList();
        return rows != null && rows.Any();
    }

    public MikrotikRechargeResult CreateAccount(MikrotikAccountCreationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.AccountSerial))
            throw new InvalidOperationException("رقم الحساب مطلوب.");

        try
        {
            using var conn = Open();
            var userPrint = conn.CreateCommand("/tool/user-manager/user/print", conn.CreateParameter("?username", request.AccountSerial));
            if (userPrint.ExecuteList()?.Any() == true)
                throw new InvalidOperationException("الحساب موجود مسبقاً في User Manager.");

            var addUser = conn.CreateCommand(
                "/tool/user-manager/user/add",
                conn.CreateParameter("customer", Customer),
                conn.CreateParameter("username", request.AccountSerial),
                conn.CreateParameter("password", request.AccountSerial),
                conn.CreateParameter("comment", BuildComment(request.CustomerPhone, request.PosCode)));
            addUser.ExecuteNonQuery();

            var idCommand = conn.CreateCommand("/tool/user-manager/user/print", conn.CreateParameter("?username", request.AccountSerial));
            var userId = idCommand.ExecuteScalar(".id")?.ToString();
            if (string.IsNullOrWhiteSpace(userId))
                throw new InvalidOperationException("تعذر الحصول على معرف حساب User Manager.");

            return new MikrotikRechargeResult(string.Empty, 0, 0, userId, true, true, 0);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"خطأ تفصيلي من المايكروتيك: {ex.Message}", ex);
        }
    }

    public MikrotikRechargeResult Recharge(MikrotikRechargeRequest request)
    {
        if (request.Amount <= 0 || request.Amount != decimal.Truncate(request.Amount))
            throw new InvalidOperationException("مبلغ الباقة يجب أن يكون رقماً صحيحاً أكبر من صفر.");
        if (request.Amount < 100 || request.Amount > 10000)
            throw new InvalidOperationException("المبلغ يجب أن يطابق باقة جاهزة بين 100 و10000 ريال.");

        try
        {
            var profileName = $"{request.Amount.ToString("0", CultureInfo.InvariantCulture)}R.Y";
            var validityDays = CalculateValidityDays(request.Amount);
            var mbAdded = (double)(request.Amount * 7.5m);

            using var conn = Open();
            var profileCheck = conn.CreateCommand("/tool/user-manager/profile/print", conn.CreateParameter("?name", profileName));
            if (!(profileCheck.ExecuteList()?.Any() ?? false))
                throw new InvalidOperationException($"الباقة الجاهزة {profileName} غير موجودة في User Manager.");

            var userPrint = conn.CreateCommand("/tool/user-manager/user/print", conn.CreateParameter("?username", request.AccountSerial));
            var existingUsers = userPrint.ExecuteList();
            var createdUser = existingUsers == null || !existingUsers.Any();

            if (createdUser)
            {
                var addUser = conn.CreateCommand(
                    "/tool/user-manager/user/add",
                    conn.CreateParameter("customer", Customer),
                    conn.CreateParameter("username", request.AccountSerial),
                    conn.CreateParameter("password", request.AccountSerial),
                    conn.CreateParameter("comment", BuildComment(request.CustomerPhone, request.PosCode)));
                addUser.ExecuteNonQuery();
            }

            var idCommand = conn.CreateCommand("/tool/user-manager/user/print", conn.CreateParameter("?username", request.AccountSerial));
            var userId = idCommand.ExecuteScalar(".id")?.ToString();
            if (string.IsNullOrWhiteSpace(userId))
                throw new InvalidOperationException("تعذر الحصول على معرف حساب User Manager.");

            var activate = conn.CreateCommand(
                "/tool/user-manager/user/create-and-activate-profile",
                conn.CreateParameter("numbers", userId),
                conn.CreateParameter("customer", Customer),
                conn.CreateParameter("profile", profileName));
            activate.ExecuteNonQuery();

            return new MikrotikRechargeResult(profileName, mbAdded, validityDays, userId, createdUser, true, 0);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"خطأ تفصيلي من المايكروتيك: {ex.Message}", ex);
        }
    }


    private ITikConnection Open()
    {
        var ip = Required("Mikrotik:Ip", "Mikrotik__Ip");
        var user = Required("Mikrotik:User", "Mikrotik__User");
        var password = Required("Mikrotik:Password", "Mikrotik__Password");
        var conn = ConnectionFactory.CreateConnection(TikConnectionType.Api);
        conn.Open(ip, user, password);
        return conn;
    }

    private string Required(string key, string environmentKey)
    {
        var value = _configuration[key] ?? Environment.GetEnvironmentVariable(environmentKey);
        if (string.IsNullOrWhiteSpace(value)) throw new InvalidOperationException($"إعداد MikroTik مفقود: {key}");
        return value.Trim();
    }

    private static int CalculateValidityDays(decimal amount)
    {
        return Math.Min(30, Math.Max(1, (int)Math.Ceiling(((double)amount / 100.0 + 1.0) / 2.0)));
    }

    private static string BuildComment(string? phone, string posCode) =>
        string.IsNullOrWhiteSpace(phone) ? $"POS:{posCode}" : $"Phone:{phone.Trim()} | POS:{posCode}";

}
