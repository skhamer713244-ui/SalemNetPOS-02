using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SalemNetPOS_02.Models;
using SalemNetPOS_02.Services;
using System.Text.RegularExpressions;

namespace SalemNetPOS_02.Controllers;

[Route("api/[controller]")]
[ApiController]
public class PosApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IMikrotikUserManagerService _mikrotik;
    private readonly IWhatsAppCloudApiService _whatsapp;
    private readonly IConfiguration _configuration;

    public PosApiController(AppDbContext db, IMikrotikUserManagerService mikrotik, IWhatsAppCloudApiService whatsapp, IConfiguration configuration)
    {
        _db = db;
        _mikrotik = mikrotik;
        _whatsapp = whatsapp;
        _configuration = configuration;
    }

    [HttpPost("setup")]
    public IActionResult SetupTerminal([FromBody] PosTerminal model)
    {
        model.Code = model.Code?.Trim() ?? string.Empty;
        model.TerminalName = model.TerminalName?.Trim() ?? string.Empty;
        model.Username = model.Username?.Trim() ?? string.Empty;
        model.Password = model.Password?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(model.Code) || string.IsNullOrWhiteSpace(model.Username) || string.IsNullOrWhiteSpace(model.Password))
            return BadRequest(new { message = "رمز النقطة واسم المستخدم وكلمة المرور مطلوبة." });
        if (_db.Terminals.Any(t => t.Code == model.Code)) return BadRequest(new { message = "معرف النقطة موجود مسبقاً" });
        model.IsActive = true; model.CreatedAt = DateTime.Now;
        _db.Terminals.Add(model); _db.SaveChanges();
        return Ok(model);
    }

    [HttpPost("login")]
    public IActionResult LoginTerminal(PosLoginRequest login)
    {
        var code = login.Code?.Trim(); var username = login.Username?.Trim(); var password = login.Password?.Trim();
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            return Unauthorized(new { message = "يرجى إدخال رمز النقطة واسم المستخدم وكلمة المرور." });
        var term = _db.Terminals.FirstOrDefault(t => t.Code == code && t.Username == username && t.Password == password);
        if (term == null) return Unauthorized(new { message = "اسم المستخدم أو كلمة المرور غير صحيحة لنقطة البيع المحددة." });
        if (!term.IsActive) return StatusCode(403, new { message = "تم إيقاف نقطة البيع هذه مؤقتاً من قبل الإدارة!" });
        return Ok(term);
    }

    [HttpPost("login-existing")]
    public IActionResult LoginExistingTerminal(PosExistingLoginRequest login)
    {
        var username = login.Username?.Trim();
        var password = login.Password?.Trim();
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            return Unauthorized(new { message = "اسم المستخدم وكلمة المرور مطلوبان." });

        var matches = _db.Terminals
            .Where(t => t.IsActive && t.Username == username && t.Password == password)
            .Take(2)
            .ToList();
        if (matches.Count == 0)
            return Unauthorized(new { message = "بيانات نقطة البيع غير صحيحة أو النقطة غير مفعلة." });
        if (matches.Count > 1)
            return Conflict(new { message = "بيانات الدخول مرتبطة بأكثر من نقطة بيع. استخدم رمز النقطة للدخول." });

        return Ok(matches[0]);
    }

    [HttpGet("check-user/{serial}")]
    public IActionResult CheckUserExists(string serial)
    {
        try { return Ok(new { exists = _mikrotik.UserExists(serial.Trim()) }); }
        catch (Exception ex) { return StatusCode(502, new { message = "خطأ في الاتصال بسيرفر الميكروتيك: " + ex.Message }); }
    }

    [HttpGet("accounts-by-phone")]
    public IActionResult GetAccountsByPhone([FromQuery] string? phone)
    {
        var normalized = NormalizePhoneForSearch(phone);
        if (string.IsNullOrWhiteSpace(normalized))
            return BadRequest(new { message = "أدخل رقم هاتف صحيحاً." });

        var accounts = _db.CustomerAccounts.AsNoTracking().AsEnumerable()
            .Where(x => NormalizePhoneForSearch(x.CustomerPhone) == normalized)
            .OrderBy(x => x.AccountSerial)
            .Select(x => new { x.AccountSerial, x.CustomerName, x.CustomerPhone, x.PosCode, x.LastProfileName })
            .ToList();
        return Ok(accounts);
    }

    [HttpPost("transaction")]
    public async Task<IActionResult> AddTransaction([FromBody] TransactionRequestDto txDto, [FromQuery] bool dryRun = false)
    {
        var term = _db.Terminals.FirstOrDefault(t => t.Code == txDto.PosCode);
        if (term == null || !term.IsActive) return StatusCode(403, new { message = "النقطة موقوفة أو محذوفة من الإدارة" });
        if (string.IsNullOrWhiteSpace(txDto.AccountSerial)) return BadRequest(new { message = "رقم الحساب مطلوب." });
        if (txDto.Amount < 0) return BadRequest(new { message = "المبلغ لا يمكن أن يكون سالباً." });
        if (txDto.Amount != decimal.Truncate(txDto.Amount)) return BadRequest(new { message = "المبلغ يجب أن يكون رقماً صحيحاً." });

        var serial = txDto.AccountSerial.Trim();
        var storedAccount = _db.CustomerAccounts.FirstOrDefault(x => x.AccountSerial == serial);
        var customerPhone = NormalizePhone(txDto.CustomerPhone) ?? storedAccount?.CustomerPhone;
        var customerName = NormalizeCustomerName(txDto.CustomerName) ?? storedAccount?.CustomerName;
        if (txDto.Amount == 0 && (string.IsNullOrWhiteSpace(customerName) || string.IsNullOrWhiteSpace(customerPhone)))
            return BadRequest(new { message = "اسم المشترك ورقم هاتفه مطلوبان لإنشاء حساب جديد." });

        if (dryRun)
        {
            var profile = $"{txDto.Amount:0}R.Y";
            return Ok(new { simulated = true, accountSerial = serial, customerName, customerPhone,
                amount = txDto.Amount, profileName = profile, mbAdded = txDto.Amount * 7.5m,
                operationType = txDto.Amount == 0 ? "Create" : "Recharge",
                validityDays = txDto.Amount == 0 ? 0 : CalculateValidityDays(txDto.Amount), userManagerComment = BuildComment(txDto) });
        }

        try
        {
            if (txDto.Amount == 0)
            {
                var created = _mikrotik.CreateAccount(new MikrotikAccountCreationRequest(serial, customerPhone, txDto.PosCode));
                var createdAccount = UpsertCustomerAccount(txDto, created.UserId, created.ProfileName);
                var createRecord = new TransactionRecord
                {
                    PosCode = txDto.PosCode, PosName = term.TerminalName, AccountSerial = serial,
                    Amount = 0, MbAdded = 0, CustomerPhone = customerPhone,
                    Source = "POS", OperationType = "Create", Date = DateTime.Now
                };
                _db.Transactions.Add(createRecord);
                _db.SaveChanges();
                var accountWhatsapp = await _whatsapp.SendAccountCreatedConfirmationAsync(createdAccount, HttpContext.RequestAborted);
                return Ok(new { transaction = createRecord, whatsappSent = accountWhatsapp.Sent,
                    whatsappMessageId = accountWhatsapp.MessageId, whatsappError = accountWhatsapp.Error, accountCreated = true });
            }

            var result = _mikrotik.Recharge(new MikrotikRechargeRequest(serial, customerPhone, txDto.Amount, txDto.PosCode));
            var account = UpsertCustomerAccount(txDto, result.UserId, result.ProfileName);
            var record = new TransactionRecord
            {
                PosCode = txDto.PosCode, PosName = term.TerminalName, AccountSerial = serial,
                Amount = txDto.Amount, MbAdded = result.MbAdded, CustomerPhone = customerPhone,
                Source = "POS", OperationType = result.CreatedUser ? "Create" : "Recharge", Date = DateTime.Now
            };
            _db.Transactions.Add(record); _db.SaveChanges();
            var whatsapp = await _whatsapp.SendRechargeConfirmationAsync(account, record.Amount, record.MbAdded, HttpContext.RequestAborted);
            return Ok(new { transaction = record, whatsappSent = whatsapp.Sent, whatsappMessageId = whatsapp.MessageId, whatsappError = whatsapp.Error });
        }
        catch (Exception ex) { return StatusCode(502, new { message = "فشل تنفيذ العملية في الميكروتيك: " + ex.Message }); }
    }

    [HttpPost("bank-deposits")]
    [HttpPost("bank-webhook")]
    public async Task<IActionResult> ReceiveBankDeposit([FromBody] BankDepositRequestDto request, [FromHeader(Name = "X-Bank-Webhook-Key")] string? webhookKey, [FromQuery] bool dryRun = false)
    {
        var expected = _configuration["BankWebhook:ApiKey"] ?? Environment.GetEnvironmentVariable("BankWebhook__ApiKey");
        if (string.IsNullOrWhiteSpace(expected)) return StatusCode(503, new { message = "لم يتم إعداد مفتاح Webhook للإيداعات البنكية." });
        if (!string.Equals(webhookKey, expected, StringComparison.Ordinal)) return Unauthorized(new { message = "مفتاح Webhook غير صحيح." });

        var parsed = ParseBankNotification(request);
        if (string.IsNullOrWhiteSpace(parsed.Reference)) return BadRequest(new { message = "مرجع الإيداع مطلوب لمنع التكرار." });
        if (parsed.Amount <= 0 || parsed.Amount != decimal.Truncate(parsed.Amount)) return BadRequest(new { message = "مبلغ الإيداع يجب أن يكون مبلغ باقة صحيحاً." });

        BankDepositRecord deposit;
        try
        {
            deposit = _db.BankDeposits.SingleOrDefault(x => x.Reference == parsed.Reference)!;
            if (deposit != null) return Conflict(new { message = "تمت معالجة مرجع الإيداع مسبقاً.", deposit });

            var candidate = Regex.Matches(DigitsOnly(parsed.Notes), @"\d{9}").Select(x => x.Value).FirstOrDefault();
            var normalizedName = NormalizeForMatching(parsed.DepositorName);
            var account = FindMatchingAccount(candidate, normalizedName);
            deposit = new BankDepositRecord
            {
                Reference = parsed.Reference, Amount = parsed.Amount, Notes = parsed.Notes,
                DepositorName = parsed.DepositorName, MatchedIdentifier = candidate ?? parsed.DepositorName,
                ReceivedAt = parsed.ReceivedAt, IsDryRun = dryRun,
                Status = account == null ? "Unmatched" : (dryRun ? "Simulated" : "Pending")
            };
            _db.BankDeposits.Add(deposit);
            _db.SaveChanges();

            if (account == null || dryRun)
                return Ok(new { deposit, matched = account != null, simulated = dryRun });

            // تم حجز المرجع قبل الاتصال الخارجي. لا يوجد Commit ثانٍ بعده حتى لا تتحول
            // عملية ناجحة إلى Failed بسبب محاولة إغلاق معاملة منتهية.
            var result = _mikrotik.Recharge(new MikrotikRechargeRequest(account.AccountSerial, account.CustomerPhone, parsed.Amount, account.PosCode));
            account.LastProfileName = result.ProfileName; account.UpdatedAt = DateTime.Now;
            var tx = new TransactionRecord
            {
                PosCode = account.PosCode,
                PosName = _db.Terminals.Where(t => t.Code == account.PosCode).Select(t => t.TerminalName).FirstOrDefault() ?? "Bank",
                AccountSerial = account.AccountSerial, Amount = parsed.Amount, MbAdded = result.MbAdded,
                CustomerPhone = account.CustomerPhone, Source = "BankDeposit", OperationType = "Recharge",
                BankDepositReference = parsed.Reference, Date = DateTime.Now
            };
            _db.Transactions.Add(tx);
            deposit.AutoTransactionId = tx.Id;
            deposit.Status = "Processed";
            deposit.ProcessedAt = DateTime.Now;
            _db.SaveChanges();
            var whatsapp = await _whatsapp.SendRechargeConfirmationAsync(account, tx.Amount, tx.MbAdded, HttpContext.RequestAborted);
            return Ok(new { deposit, transaction = tx, matched = true, simulated = false,
                whatsappSent = whatsapp.Sent, whatsappMessageId = whatsapp.MessageId, whatsappError = whatsapp.Error });
        }
        catch (DbUpdateException ex)
        {
            return Conflict(new { message = "تم رفض الإيداع لأنه مكرر أو تعذر حجز مرجعه.", detail = ex.InnerException?.Message ?? ex.Message });
        }
        catch (Exception ex)
        {
            var failed = _db.BankDeposits.SingleOrDefault(x => x.Reference == parsed.Reference);
            if (failed != null)
            {
                failed.Status = "Failed"; failed.FailureReason = ex.Message; _db.SaveChanges();
            }
            return StatusCode(502, new { message = "فشل الشحن التلقائي: " + ex.Message, deposit = failed });
        }
    }

    [HttpGet("bank-deposits")]
    public IActionResult GetBankDeposits(string? status = null)
    {
        var q = _db.BankDeposits.AsQueryable();
        if (!string.IsNullOrWhiteSpace(status) && status != "all") q = q.Where(x => x.Status == status);
        return Ok(q.OrderByDescending(x => x.CreatedAt).Take(200).ToList());
    }

    [HttpGet("pos-transactions/{posCode}")]
    public IActionResult GetPosTransactions(string posCode) => Ok(_db.Transactions.Where(t => t.PosCode == posCode).OrderByDescending(t => t.Date).Take(50).ToList());

    [HttpGet("admin-data")]
    public IActionResult GetAdminData() => Ok(new { terminals = _db.Terminals.OrderByDescending(t => t.Id).ToList(), transactions = _db.Transactions.OrderByDescending(t => t.Date).Take(1000).ToList() });

    [HttpGet("reports")]
    public IActionResult GetReports(string? posCode = null, string? dateFrom = null, string? dateTo = null)
    {
        var q = _db.Transactions.AsQueryable();
        if (!string.IsNullOrWhiteSpace(posCode) && posCode != "all") q = q.Where(t => t.PosCode == posCode);
        if (DateTime.TryParse(dateFrom, out var from)) q = q.Where(t => t.Date >= from.Date);
        if (DateTime.TryParse(dateTo, out var to)) q = q.Where(t => t.Date < to.Date.AddDays(1));
        var list = q.OrderByDescending(t => t.Date).ToList();
        return Ok(new { summary = new { totalRevenue = list.Sum(t => t.Amount), totalMb = list.Sum(t => t.MbAdded), totalTransactions = list.Count, newAccountsCount = list.Count(t => t.OperationType == "Create"), rechargeCount = list.Count(t => t.OperationType == "Recharge") },
            dailySales = list.GroupBy(t => t.Date.Date).Select(g => new { date = g.Key.ToString("yyyy-MM-dd"), revenue = g.Sum(x => x.Amount), count = g.Count(), mb = g.Sum(x => x.MbAdded) }).OrderByDescending(x => x.date), transactions = list });
    }

    [HttpGet("daily-report")]
    public IActionResult GetDailyReport(DateTime? date = null)
    {
        var day = (date ?? DateTime.Now).Date; var next = day.AddDays(1);
        var rows = _db.Transactions.Where(t => t.Date >= day && t.Date < next).ToList();
        var byPos = rows.GroupBy(t => new { t.PosCode, t.PosName }).Select(g => $"- {g.Key.PosName} ({g.Key.PosCode}): {g.Sum(x => x.Amount):N0} ريال / {g.Count()} عملية");
        var message = $"*شبكة السالم نت - التقرير المالي اليومي*\nالتاريخ: {day:yyyy-MM-dd}\nإجمالي المبيعات: {rows.Sum(x => x.Amount):N0} ريال\nعدد العمليات: {rows.Count}\nالرصيد الموزع: {rows.Sum(x => x.MbAdded):N0} ميجابايت\n" + (byPos.Any() ? "\n*حسب نقاط البيع:*\n" + string.Join("\n", byPos) : "\nلا توجد مبيعات اليوم.");
        return Ok(new { date = day.ToString("yyyy-MM-dd"), recipient = "771110930", message, totalRevenue = rows.Sum(x => x.Amount), totalTransactions = rows.Count, totalMb = rows.Sum(x => x.MbAdded) });
    }

    [HttpPost("toggle/{id}")]
    public IActionResult ToggleStatus(int id) { var term = _db.Terminals.Find(id); if (term == null) return NotFound(); term.IsActive = !term.IsActive; _db.SaveChanges(); return Ok(new { isActive = term.IsActive }); }

    [HttpDelete("delete/{id}")]
    public IActionResult DeleteTerminal(int id) { var term = _db.Terminals.Find(id); if (term == null) return NotFound(); _db.Terminals.Remove(term); _db.SaveChanges(); return Ok(); }

    private CustomerAccount UpsertCustomerAccount(TransactionRequestDto dto, string userId, string profile)
    {
        var serial = dto.AccountSerial.Trim();
        var account = _db.CustomerAccounts.SingleOrDefault(x => x.AccountSerial == serial) ?? new CustomerAccount { AccountSerial = serial, CreatedAt = DateTime.Now };
        account.PosCode = dto.PosCode; account.MikrotikUserId = userId; account.LastProfileName = profile;
        account.CustomerName = NormalizeCustomerName(dto.CustomerName) ?? account.CustomerName;
        account.CustomerPhone = NormalizePhone(dto.CustomerPhone) ?? account.CustomerPhone;
        account.UpdatedAt = DateTime.Now; account.IsActive = true;
        if (account.Id == 0) _db.CustomerAccounts.Add(account); return account;
    }

    private CustomerAccount? FindMatchingAccount(string? candidate, string? normalizedName)
    {
        var account = candidate == null ? null : _db.CustomerAccounts.FirstOrDefault(x => x.AccountSerial == candidate);
        if (account == null && candidate != null)
            account = _db.CustomerAccounts.AsEnumerable().FirstOrDefault(x => x.CustomerPhone != null && DigitsOnly(x.CustomerPhone) == candidate);
        if (account != null || string.IsNullOrWhiteSpace(normalizedName)) return account;
        account = _db.CustomerAccounts.AsEnumerable().FirstOrDefault(x => NormalizeForMatching(x.CustomerName) == normalizedName);
        if (account != null) return account;
        var serial = _db.Transactions.AsEnumerable().Where(x => candidate != null && (x.AccountSerial == candidate || DigitsOnly(x.CustomerPhone ?? string.Empty) == candidate)).OrderByDescending(x => x.Date).Select(x => x.AccountSerial).FirstOrDefault();
        return serial == null ? null : _db.CustomerAccounts.FirstOrDefault(x => x.AccountSerial == serial);
    }

    private static ParsedBankNotification ParseBankNotification(BankDepositRequestDto request)
    {
        var notes = (request.Notes ?? request.RawText ?? string.Empty).Trim();
        var name = NormalizeDepositorName(request.DepositorName);
        var amount = request.Amount;
        var match = Regex.Match(notes, @"(?:أودع|اودع)\s+(.+?)\s+([\d٠-٩,]+)\s*ر\.ي", RegexOptions.IgnoreCase);
        if (!match.Success) match = Regex.Match(notes, @"بمبلغ\s+([\d٠-٩,]+)\s*ر\.ي\s+من\s+(.+?)\s+(?:وصل|الرصيد)", RegexOptions.IgnoreCase);
        if (match.Success)
        {
            if (decimal.TryParse(ToLatinDigits(match.Groups[match.Groups[1].Value.Any(char.IsDigit) ? 1 : 2].Value).Replace(",", string.Empty), out var parsedAmount)) amount = parsedAmount;
            name ??= NormalizeDepositorName(match.Groups[match.Groups[1].Value.Any(char.IsDigit) ? 2 : 1].Value);
        }
        return new ParsedBankNotification(request.Reference?.Trim(), amount, notes, name, request.ReceivedAt ?? DateTime.Now);
    }

    private static string? NormalizePhone(string? phone) => string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
    private static string? NormalizePhoneForSearch(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = DigitsOnly(phone);
        if (digits.StartsWith("00")) digits = digits[2..];
        if (digits.StartsWith("967")) digits = digits[3..];
        if (digits.StartsWith("0")) digits = digits[1..];
        return digits.Length == 9 ? digits : null;
    }
    private static string? NormalizeCustomerName(string? name) => string.IsNullOrWhiteSpace(name) ? null : Regex.Replace(name.Trim(), @"\s+", " ");
    private static string? NormalizeDepositorName(string? name) => string.IsNullOrWhiteSpace(name) ? null : Regex.Replace(name.Trim(), @"\s+", " ");
    private static string? NormalizeForMatching(string? value) => string.IsNullOrWhiteSpace(value) ? null : Regex.Replace(value.Trim().ToLowerInvariant(), @"[\s\-_/]+", string.Empty);
    private static string DigitsOnly(string value) => new(value.Where(char.IsDigit).ToArray());
    private static string ToLatinDigits(string value) => value.Replace('٠', '0').Replace('١', '1').Replace('٢', '2').Replace('٣', '3').Replace('٤', '4').Replace('٥', '5').Replace('٦', '6').Replace('٧', '7').Replace('٨', '8').Replace('٩', '9');
    private static string BuildComment(TransactionRequestDto dto) => string.IsNullOrWhiteSpace(dto.CustomerPhone) ? $"POS:{dto.PosCode}" : $"Phone:{dto.CustomerPhone.Trim()} | POS:{dto.PosCode}";
    private static int CalculateValidityDays(decimal amount) => Math.Min(30, Math.Max(1, (int)Math.Ceiling(((double)amount / 100.0 + 1.0) / 2.0)));
    private static string? BuildWhatsAppUrl(string? phone, TransactionRecord tx)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = DigitsOnly(phone); var international = digits.StartsWith("0") ? "967" + digits[1..] : (digits.StartsWith("967") ? digits : "967" + digits);
        var message = $"شبكة السالم نت: تم شحن حسابك {tx.AccountSerial} بمبلغ {tx.Amount:0} ريال، والرصد المضاف {tx.MbAdded:0} ميجابايت.";
        return international.Length >= 12 ? $"https://wa.me/{international}?text={Uri.EscapeDataString(message)}" : null;
    }

    private sealed record ParsedBankNotification(string? Reference, decimal Amount, string Notes, string? DepositorName, DateTime ReceivedAt);
}

public class TransactionRequestDto
{
    public string PosCode { get; set; } = string.Empty;
    public string AccountSerial { get; set; } = string.Empty;
    public string? CustomerName { get; set; }
    public string? CustomerPhone { get; set; }
    public decimal Amount { get; set; }
}

public class PosLoginRequest { public string? Code { get; set; } public string? Username { get; set; } public string? Password { get; set; } }
public class PosExistingLoginRequest { public string? Username { get; set; } public string? Password { get; set; } }
public class BankDepositRequestDto
{
    public string? Reference { get; set; }
    public decimal Amount { get; set; }
    public string? Notes { get; set; }
    public string? RawText { get; set; }
    public string? DepositorName { get; set; }
    public DateTime? ReceivedAt { get; set; }
}
