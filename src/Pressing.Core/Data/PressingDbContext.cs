using Pressing.Core.Entities.Complaints;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Pressing.Core.Entities;

namespace Pressing.Core.Data;

public class PressingDbContext : DbContext
{
    static PressingDbContext()
    {
        // Toute l'application utilise DateTime.Now (heure locale) : on conserve le mapping Npgsql
        // « timestamp without time zone ». Sans ce commutateur, Npgsql 6+ refuse un DateTime Local.
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
    }

    public PressingDbContext(DbContextOptions<PressingDbContext> options) : base(options)
    {
    }

    public DbSet<Client> Clients => Set<Client>();
    public DbSet<StaffUser> StaffUsers => Set<StaffUser>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<CategoryPrice> CategoryPrices => Set<CategoryPrice>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Pickup> Pickups => Set<Pickup>();
    public DbSet<PickupItem> PickupItems => Set<PickupItem>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<LoyaltyTransaction> LoyaltyTransactions => Set<LoyaltyTransaction>();
    public DbSet<EmailMessage> EmailMessages => Set<EmailMessage>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<StaffNotification> StaffNotifications => Set<StaffNotification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<AppSetting> AppSettings => Set<AppSetting>();
    public DbSet<ReminderLog> ReminderLogs => Set<ReminderLog>();
    public DbSet<CashClosing> CashClosings => Set<CashClosing>();
    public DbSet<Feedback> Feedbacks => Set<Feedback>();
    public DbSet<Complaint> Complaints => Set<Complaint>();
public DbSet<ComplaintHistory> ComplaintHistories => Set<ComplaintHistory>();
    public DbSet<OnlinePayment> OnlinePayments => Set<OnlinePayment>();
    public DbSet<ItemPhoto> ItemPhotos => Set<ItemPhoto>();
    public DbSet<Expense> Expenses => Set<Expense>();
    public DbSet<CorporateAccount> CorporateAccounts => Set<CorporateAccount>();
    public DbSet<CorporateInvoice> CorporateInvoices => Set<CorporateInvoice>();
    public DbSet<WalletTransaction> WalletTransactions => Set<WalletTransaction>();
    public DbSet<PrepaidPackage> PrepaidPackages => Set<PrepaidPackage>();
    public DbSet<ClientPackage> ClientPackages => Set<ClientPackage>();
    public DbSet<PackageUsage> PackageUsages => Set<PackageUsage>();
    public DbSet<DeliveryZone> DeliveryZones => Set<DeliveryZone>();
    public DbSet<Courier> Couriers => Set<Courier>();
    public DbSet<DeliveryMission> DeliveryMissions => Set<DeliveryMission>();
    public DbSet<StockItem> StockItems => Set<StockItem>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<UnclaimedDisposal> UnclaimedDisposals => Set<UnclaimedDisposal>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HaveConversion<DecimalToCentsConverter>();
        configurationBuilder.Properties<string>().HaveMaxLength(4000);
    }

    private sealed class DecimalToCentsConverter : ValueConverter<decimal, long>
    {
        public DecimalToCentsConverter()
            : base(
                v => (long)Math.Round(v * 100m, MidpointRounding.AwayFromZero),
                v => v / 100m)
        {
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Client>(entity =>
        {
            entity.HasIndex(c => c.PhoneNormalized).IsUnique();
            entity.HasIndex(c => c.Phone);
            entity.HasIndex(c => c.Email);
            entity.HasIndex(c => c.LastName);
            entity.Property(c => c.FirstName).HasMaxLength(80).IsRequired();
            entity.Property(c => c.LastName).HasMaxLength(80).IsRequired();
            entity.Property(c => c.Phone).HasMaxLength(30).IsRequired();
            entity.Property(c => c.WhatsApp).HasMaxLength(30).IsRequired();
            entity.Property(c => c.NotificationPreference).HasConversion<string>();
            // Simple colonne indexée (pas de clé étrangère) : ajoutée sans reconstruire la table Clients.
            entity.HasIndex(c => c.CorporateAccountId);
        });

        modelBuilder.Entity<StaffUser>(entity =>
        {
            entity.HasIndex(s => s.Username).IsUnique();
            entity.HasIndex(s => s.Email);
            entity.Property(s => s.Role).HasConversion<string>();
            entity.Property(s => s.Username).HasMaxLength(60).IsRequired();
        });

        modelBuilder.Entity<Category>(entity =>
        {
            entity.HasIndex(c => c.Name).IsUnique();
            entity.HasMany(c => c.Prices)
                .WithOne(p => p.Category)
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Property(c => c.Name).HasMaxLength(100).IsRequired();
            entity.Property(c => c.PricingUnit).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<CategoryPrice>(entity =>
        {
            entity.HasIndex(p => new { p.CategoryId, p.ServiceType }).IsUnique();
            entity.Property(p => p.ServiceType).HasConversion<string>();
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasIndex(o => o.TicketNumber).IsUnique();
            entity.HasIndex(o => o.InvoiceNumber).IsUnique();
            entity.HasIndex(o => o.Status);
            entity.HasIndex(o => o.CreatedAt);
            entity.HasIndex(o => o.DueDate);
            entity.HasIndex(o => o.ClientId);
            entity.Property(o => o.Status).HasConversion<string>();
            entity.Property(o => o.DeliveryType).HasConversion<string>();
            entity.HasOne(o => o.Client)
                .WithMany(c => c.Orders)
                .HasForeignKey(o => o.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(o => o.CreatedByStaff)
                .WithMany(s => s.Orders)
                .HasForeignKey(o => o.CreatedByStaffId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasMany(o => o.Items)
                .WithOne(i => i.Order)
                .HasForeignKey(i => i.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(o => o.Payments)
                .WithOne(p => p.Order)
                .HasForeignKey(p => p.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(o => o.Pickups)
                .WithOne(p => p.Order)
                .HasForeignKey(p => p.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
            // Colonnes indexées sans clé étrangère : la migration n'a pas à reconstruire la table Orders ;
            // l'intégrité est garantie par CorporateAccountService.
            entity.HasIndex(o => o.CorporateAccountId);
            entity.HasIndex(o => o.CorporateInvoiceId);
        });

        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.Property(i => i.Status).HasConversion<string>();
            entity.Property(i => i.ServiceType).HasConversion<string>();
            entity.HasOne(i => i.Category)
                .WithMany()
                .HasForeignKey(i => i.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.Property(p => p.Method).HasConversion<string>();
            entity.Property(p => p.Type).HasConversion<string>();
            entity.HasOne(p => p.Client)
                .WithMany(c => c.Payments)
                .HasForeignKey(p => p.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(p => p.StaffUser)
                .WithMany()
                .HasForeignKey(p => p.StaffUserId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(p => p.PaidAt);
        });

        modelBuilder.Entity<Pickup>(entity =>
        {
            entity.HasOne(p => p.Client)
                .WithMany()
                .HasForeignKey(p => p.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(p => p.StaffUser)
                .WithMany()
                .HasForeignKey(p => p.StaffUserId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasMany(p => p.Items)
                .WithOne(i => i.Pickup)
                .HasForeignKey(i => i.PickupId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PickupItem>(entity =>
        {
            entity.HasOne(i => i.OrderItem)
                .WithMany()
                .HasForeignKey(i => i.OrderItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Promotion>(entity =>
        {
            entity.HasIndex(p => p.Code).IsUnique();
            entity.Property(p => p.Type).HasConversion<string>();
            entity.Property(p => p.Code).HasMaxLength(40).IsRequired();
        });

        modelBuilder.Entity<LoyaltyTransaction>(entity =>
        {
            entity.Property(t => t.Type).HasConversion<string>();
            entity.HasOne(t => t.Client)
                .WithMany(c => c.LoyaltyTransactions)
                .HasForeignKey(t => t.ClientId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(t => t.Order)
                .WithMany()
                .HasForeignKey(t => t.OrderId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<EmailMessage>(entity =>
        {
            entity.Property(e => e.Status).HasConversion<string>();
            entity.Property(e => e.HtmlBody).HasMaxLength(200_000);
            entity.Property(e => e.TextBody).HasMaxLength(200_000);
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.CreatedAt);
        });

        modelBuilder.Entity<PasswordResetToken>(entity =>
        {
            entity.HasIndex(t => t.TokenHash);
            entity.HasOne(t => t.Client)
                .WithMany()
                .HasForeignKey(t => t.ClientId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StaffNotification>(entity =>
        {
            entity.Property(n => n.Kind).HasConversion<string>();
            entity.HasIndex(n => new { n.IsRead, n.CreatedAt });
        });

        modelBuilder.Entity<ReminderLog>(entity =>
        {
            entity.HasIndex(r => new { r.OrderId, r.ReminderType }).IsUnique();
            entity.HasIndex(r => r.SentAt);
        });

        modelBuilder.Entity<Complaint>(entity =>
{
    entity.Property(c => c.Type).HasConversion<string>().HasMaxLength(30);
    entity.Property(c => c.Status).HasConversion<string>().HasMaxLength(30);
    entity.Property(c => c.Description).HasMaxLength(2000);
    entity.Property(c => c.Resolution).HasMaxLength(2000);
    entity.HasIndex(c => new { c.Status, c.CreatedAt });
    entity.HasIndex(c => c.OrderId);
    entity.HasIndex(c => c.AssignedStaffId);
    entity.HasOne(c => c.Order).WithMany().HasForeignKey(c => c.OrderId).OnDelete(DeleteBehavior.Restrict);
    entity.HasOne(c => c.OrderItem).WithMany().HasForeignKey(c => c.OrderItemId).OnDelete(DeleteBehavior.Restrict);
    entity.HasOne(c => c.AssignedStaff).WithMany().HasForeignKey(c => c.AssignedStaffId).OnDelete(DeleteBehavior.SetNull);
    entity.HasOne(c => c.CreatedByStaff).WithMany().HasForeignKey(c => c.CreatedByStaffId).OnDelete(DeleteBehavior.SetNull);
});

modelBuilder.Entity<ComplaintHistory>(entity =>
{
    entity.HasIndex(h => new { h.ComplaintId, h.CreatedAt });
    entity.Property(h => h.Comment).HasMaxLength(1000);
    entity.HasOne(h => h.Complaint).WithMany(c => c.History).HasForeignKey(h => h.ComplaintId).OnDelete(DeleteBehavior.Cascade);
    entity.HasOne(h => h.StaffUser).WithMany().HasForeignKey(h => h.StaffUserId).OnDelete(DeleteBehavior.SetNull);
});
modelBuilder.Entity<Feedback>(entity =>
        {
            // Une seule réponse par commande.
            entity.HasIndex(f => f.OrderId).IsUnique();
            entity.HasIndex(f => f.CreatedAt);
            entity.HasOne(f => f.Order)
                .WithMany()
                .HasForeignKey(f => f.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(f => f.Client)
                .WithMany()
                .HasForeignKey(f => f.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Expense>(entity =>
        {
            entity.Property(e => e.Method).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(e => e.Date);
        });

        modelBuilder.Entity<CashClosing>(entity =>
        {
            entity.Property(c => c.Status).HasConversion<string>().HasDefaultValue(CashClosingStatus.Draft);
            // Une seule clôture validée par jour de caisse (les brouillons ne sont pas concernés).
            entity.HasIndex(c => c.BusinessDate)
                .IsUnique()
                .HasDatabaseName("IX_CashClosings_BusinessDate_Validated")
                .HasFilter("\"Status\" = 'Validated'");
            entity.HasOne<StaffUser>()
                .WithMany()
                .HasForeignKey(c => c.CreatedByStaffId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<StaffUser>()
                .WithMany()
                .HasForeignKey(c => c.ValidatedByStaffId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<OnlinePayment>(entity =>
        {
            entity.Property(p => p.Status).HasConversion<string>().HasDefaultValue(OnlinePaymentStatus.Pending);
            entity.Property(p => p.Provider).HasDefaultValue("camerpay");
            entity.HasIndex(p => p.InvoiceId).IsUnique();
            entity.HasIndex(p => p.TransactionUuid).IsUnique();
            // Un paiement en ligne ne produit qu'un seul encaissement.
            entity.HasIndex(p => p.PaymentId).IsUnique();
            entity.HasIndex(p => new { p.Status, p.CreatedAt });
            entity.HasOne(p => p.Order)
                .WithMany()
                .HasForeignKey(p => p.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(p => p.Client)
                .WithMany()
                .HasForeignKey(p => p.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(p => p.Payment)
                .WithMany()
                .HasForeignKey(p => p.PaymentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ItemPhoto>(entity =>
        {
            entity.HasIndex(p => p.OrderItemId);
            entity.HasIndex(p => p.StoredFileName).IsUnique();
            entity.HasOne(p => p.OrderItem)
                .WithMany(i => i.Photos)
                .HasForeignKey(p => p.OrderItemId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(p => p.TakenByStaff)
                .WithMany()
                .HasForeignKey(p => p.TakenByStaffId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<CorporateAccount>(entity =>
        {
            entity.Property(a => a.Name).HasMaxLength(120).IsRequired();
            entity.HasIndex(a => a.Name).IsUnique();
        });

        modelBuilder.Entity<CorporateInvoice>(entity =>
        {
            entity.Property(i => i.Number).HasMaxLength(30).IsRequired();
            entity.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(i => i.Number).IsUnique();
            entity.HasIndex(i => new { i.CorporateAccountId, i.IssuedAt });
            entity.HasOne<CorporateAccount>()
                .WithMany()
                .HasForeignKey(i => i.CorporateAccountId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<WalletTransaction>(entity =>
        {
            entity.Property(t => t.Type).HasConversion<string>().HasMaxLength(20);
            entity.Property(t => t.Method).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(t => new { t.ClientId, t.CreatedAt });
            entity.HasIndex(t => t.CreatedAt);
            entity.HasOne<Client>()
                .WithMany()
                .HasForeignKey(t => t.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PrepaidPackage>(entity =>
        {
            entity.Property(p => p.Name).HasMaxLength(120).IsRequired();
            entity.Property(p => p.ServiceType).HasConversion<string>().HasMaxLength(20);
            entity.HasOne<Category>()
                .WithMany()
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ClientPackage>(entity =>
        {
            entity.Property(p => p.Name).HasMaxLength(120).IsRequired();
            entity.Property(p => p.ServiceType).HasConversion<string>().HasMaxLength(20);
            entity.Property(p => p.Method).HasConversion<string>().HasMaxLength(20);
            entity.Property(p => p.RefundMethod).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(p => new { p.ClientId, p.ExpiresAt });
            entity.HasIndex(p => p.PurchasedAt);
            entity.HasOne<Client>()
                .WithMany()
                .HasForeignKey(p => p.ClientId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PackageUsage>(entity =>
        {
            entity.HasIndex(u => u.OrderId);
            entity.HasIndex(u => u.ClientPackageId);
            entity.HasOne<ClientPackage>()
                .WithMany()
                .HasForeignKey(u => u.ClientPackageId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DeliveryZone>(entity =>
        {
            entity.Property(z => z.Name).HasMaxLength(80).IsRequired();
            entity.HasIndex(z => z.Name).IsUnique();
        });

        modelBuilder.Entity<Courier>(entity =>
        {
            entity.Property(c => c.Name).HasMaxLength(120).IsRequired();
        });

        modelBuilder.Entity<DeliveryMission>(entity =>
        {
            entity.Property(m => m.Kind).HasConversion<string>().HasMaxLength(20);
            entity.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);
            entity.Property(m => m.Source).HasConversion<string>().HasMaxLength(20);
            entity.Property(m => m.Slot).HasConversion<string>().HasMaxLength(20);
            entity.Property(m => m.Address).HasMaxLength(300).IsRequired();
            entity.HasIndex(m => new { m.ScheduledDate, m.Slot });
            entity.HasIndex(m => new { m.Status, m.ScheduledDate });
            entity.HasIndex(m => m.ClientId);
            entity.HasIndex(m => m.OrderId);
            entity.HasOne<Client>().WithMany().HasForeignKey(m => m.ClientId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Order>().WithMany().HasForeignKey(m => m.OrderId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<DeliveryZone>().WithMany().HasForeignKey(m => m.ZoneId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<Courier>().WithMany().HasForeignKey(m => m.CourierId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<StockItem>(entity =>
        {
            entity.Property(i => i.Name).HasMaxLength(120).IsRequired();
            entity.Property(i => i.Category).HasMaxLength(40).IsRequired();
            entity.Property(i => i.Unit).HasMaxLength(20).IsRequired();
            entity.HasIndex(i => i.Name).IsUnique();
        });

        modelBuilder.Entity<StockMovement>(entity =>
        {
            entity.Property(m => m.Type).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(m => new { m.StockItemId, m.CreatedAt });
            entity.HasIndex(m => m.CreatedAt);
            entity.HasOne<StockItem>().WithMany().HasForeignKey(m => m.StockItemId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<UnclaimedDisposal>(entity =>
        {
            entity.Property(d => d.Method).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(d => d.CreatedAt);
            entity.HasIndex(d => d.OrderItemId);
            entity.HasOne<OrderItem>().WithMany().HasForeignKey(d => d.OrderItemId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AppSetting>(entity =>
        {
            entity.HasKey(s => s.Key);
            entity.Property(s => s.Key).HasMaxLength(100);
        });
    }
}

