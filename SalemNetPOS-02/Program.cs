using Microsoft.EntityFrameworkCore;
using SalemNetPOS_02.Models;
using SalemNetPOS_02.Services;
using tik4net;


var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorPages();
builder.Services.AddControllers(); // لتفعيل المتحكمات (API)
builder.Services.AddSingleton<IMikrotikUserManagerService, MikrotikUserManagerService>();
builder.Services.AddHttpClient<IWhatsAppCloudApiService, WhatsAppCloudApiService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
});

// ربط قاعدة البيانات بـ SQL Server
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

var app = builder.Build();

// إنشاء قاعدة البيانات والجداول تلقائياً عند أول تشغيل للمشروع
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
    db.Database.ExecuteSqlRaw("IF COL_LENGTH('Transactions', 'CustomerPhone') IS NULL ALTER TABLE [Transactions] ADD [CustomerPhone] nvarchar(max) NULL;");
    db.Database.ExecuteSqlRaw("IF COL_LENGTH('CustomerAccounts', 'CustomerName') IS NULL ALTER TABLE [CustomerAccounts] ADD [CustomerName] nvarchar(160) NULL;");
    db.Database.ExecuteSqlRaw("IF COL_LENGTH('Transactions', 'Source') IS NULL ALTER TABLE [Transactions] ADD [Source] nvarchar(40) NOT NULL CONSTRAINT DF_Transactions_Source DEFAULT 'POS';");
    db.Database.ExecuteSqlRaw("IF COL_LENGTH('Transactions', 'BankDepositReference') IS NULL ALTER TABLE [Transactions] ADD [BankDepositReference] nvarchar(120) NULL;");
    db.Database.ExecuteSqlRaw("IF OBJECT_ID('BankDeposits', 'U') IS NOT NULL AND COL_LENGTH('BankDeposits', 'DepositorName') IS NULL ALTER TABLE [BankDeposits] ADD [DepositorName] nvarchar(160) NULL;");
    db.Database.ExecuteSqlRaw(@"IF OBJECT_ID('CustomerAccounts', 'U') IS NULL
        CREATE TABLE [CustomerAccounts] (
            [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT PK_CustomerAccounts PRIMARY KEY,
            [AccountSerial] nvarchar(64) NOT NULL,
            [CustomerName] nvarchar(160) NULL,
            [CustomerPhone] nvarchar(32) NULL,
            [PosCode] nvarchar(64) NOT NULL,
            [MikrotikUserId] nvarchar(64) NULL,
            [LastProfileName] nvarchar(64) NULL,
            [IsActive] bit NOT NULL,
            [CreatedAt] datetime2 NOT NULL,
            [UpdatedAt] datetime2 NOT NULL,
            CONSTRAINT UQ_CustomerAccounts_AccountSerial UNIQUE ([AccountSerial])
        );");
    db.Database.ExecuteSqlRaw(@"IF OBJECT_ID('BankDeposits', 'U') IS NULL
        CREATE TABLE [BankDeposits] (
            [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT PK_BankDeposits PRIMARY KEY,
            [Reference] nvarchar(120) NOT NULL,
            [Amount] decimal(18,2) NOT NULL,
            [Notes] nvarchar(max) NOT NULL,
            [DepositorName] nvarchar(160) NULL,
            [MatchedIdentifier] nvarchar(40) NULL,
            [Status] nvarchar(40) NOT NULL,
            [FailureReason] nvarchar(max) NULL,
            [AutoTransactionId] int NULL,
            [IsDryRun] bit NOT NULL,
            [ReceivedAt] datetime2 NOT NULL,
            [CreatedAt] datetime2 NOT NULL,
            [ProcessedAt] datetime2 NULL,
            CONSTRAINT UQ_BankDeposits_Reference UNIQUE ([Reference])
        );");
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthorization();

app.MapRazorPages();
app.MapControllers(); // لتفعيل مسارات الـ API

app.Run();
