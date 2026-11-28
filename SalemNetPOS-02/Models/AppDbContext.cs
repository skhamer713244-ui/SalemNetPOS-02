using Microsoft.EntityFrameworkCore;

namespace SalemNetPOS_02.Models;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<PosTerminal> Terminals { get; set; }
    public DbSet<TransactionRecord> Transactions { get; set; }
    public DbSet<BankDepositRecord> BankDeposits { get; set; }
    public DbSet<CustomerAccount> CustomerAccounts { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<TransactionRecord>().Property(t => t.Amount).HasPrecision(18, 2);
        modelBuilder.Entity<BankDepositRecord>().Property(t => t.Amount).HasPrecision(18, 2);
        modelBuilder.Entity<BankDepositRecord>().HasIndex(t => t.Reference).IsUnique();
        modelBuilder.Entity<CustomerAccount>().HasIndex(t => t.AccountSerial).IsUnique();
        modelBuilder.Entity<CustomerAccount>().Property(t => t.AccountSerial).HasMaxLength(64);
        modelBuilder.Entity<CustomerAccount>().Property(t => t.CustomerName).HasMaxLength(160);
        modelBuilder.Entity<CustomerAccount>().Property(t => t.CustomerPhone).HasMaxLength(32);
    }
}
