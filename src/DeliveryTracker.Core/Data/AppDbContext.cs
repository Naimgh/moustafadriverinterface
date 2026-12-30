using DeliveryTracker.Core.Data.Entities;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace DeliveryTracker.Core.Data;

/// <summary>
/// قاعدة البيانات. بتورث من IdentityDbContext حتى جداول المستخدمين والصلاحيات (AspNet...) تكون بنفس القاعدة.
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options), IDataProtectionKeyContext
{
    public DbSet<AppSetting> Settings => Set<AppSetting>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<Area> Areas => Set<Area>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Settlement> Settlements => Set<Settlement>();
    public DbSet<ImportAlias> ImportAliases => Set<ImportAlias>();
    public DbSet<AuditEntry> AuditLog => Set<AuditEntry>();
    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    /// <summary>Keys that protect the login cookie (API on AWS: shared by all Lambda instances).</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<AppUser>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(100).IsRequired();

            // MySQL ما عندو نوع DateTimeOffset: منحفظ وقت القفل كـ datetime بتوقيت UTC
            e.Property(x => x.LockoutEnd).HasConversion(
                v => v.HasValue ? v.Value.UtcDateTime : (DateTime?)null,
                v => v.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)) : (DateTimeOffset?)null);
        });

        modelBuilder.Entity<AppSetting>(e =>
        {
            e.ToTable("Settings");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(100);
            e.Property(x => x.Value).HasMaxLength(500).IsRequired();
            e.Property(x => x.Description).HasMaxLength(250);

            // القيم الافتراضية - بتتعدّل من شاشة الإعدادات
            e.HasData(
                new AppSetting { Key = SettingKeys.CompanyName, Value = "شركة التوصيل", Description = "اسم الشركة على الواجهة والتقارير" },
                new AppSetting { Key = SettingKeys.CurrencyCode, Value = "USD", Description = "رمز العملة الأساسية" },
                new AppSetting { Key = SettingKeys.CurrencySymbol, Value = "$", Description = "الرمز اللي بيطلع جنب المبالغ" },
                new AppSetting { Key = SettingKeys.DefaultDeliveryFee, Value = "1.5", Description = "عمولة الدرايفر الافتراضية عن كل طلبية واصلة" }
            );
        });

        modelBuilder.Entity<Driver>(e =>
        {
            e.ToTable("Drivers");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(30).IsRequired();
            e.Property(x => x.Notes).HasMaxLength(250);
            e.Property(x => x.CommissionPerOrder).HasPrecision(10, 2);

            // ما في درايفرين بنفس الرقم
            e.HasIndex(x => x.Phone).IsUnique();
        });

        modelBuilder.Entity<Area>(e =>
        {
            e.ToTable("Areas");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<Order>(e =>
        {
            e.ToTable("Orders");
            e.HasKey(x => x.Id);
            e.Property(x => x.OrderDate).HasColumnType("date");
            e.Property(x => x.Reference).HasMaxLength(50);
            e.Property(x => x.CustomerName).HasMaxLength(100);
            e.Property(x => x.CustomerPhone).HasMaxLength(30).IsRequired();
            e.Property(x => x.Address).HasMaxLength(250);
            e.Property(x => x.Notes).HasMaxLength(250);
            e.Property(x => x.Amount).HasPrecision(10, 2);
            e.Property(x => x.Commission).HasPrecision(10, 2);
            e.Property(x => x.Status).HasConversion<int>();
            e.Property(x => x.Version).IsConcurrencyToken().HasDefaultValue(1);

            // ما فيك تحذف درايفر أو منطقة إلهم طلبيات: بتوقّفهم بدالها
            e.HasOne(x => x.Area).WithMany().HasForeignKey(x => x.AreaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);

            // للبحث السريع وللتسكير اليومي
            e.HasIndex(x => x.OrderDate);
            e.HasIndex(x => x.CustomerPhone);
            e.HasIndex(x => new { x.DriverId, x.OrderDate });
        });

        modelBuilder.Entity<Settlement>(e =>
        {
            e.ToTable("Settlements");
            e.HasKey(x => x.Id);
            e.Property(x => x.Day).HasColumnType("date");
            e.Property(x => x.CollectedAmount).HasPrecision(12, 2);
            e.Property(x => x.Commission).HasPrecision(12, 2);
            e.Property(x => x.PreviousBalance).HasPrecision(12, 2);
            e.Property(x => x.AmountDue).HasPrecision(12, 2);
            e.Property(x => x.AmountReceived).HasPrecision(12, 2);
            e.Property(x => x.Balance).HasPrecision(12, 2);
            e.Property(x => x.Notes).HasMaxLength(250);
            e.Property(x => x.SettledBy).HasMaxLength(100).IsRequired();

            e.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);

            // تسكير واحد لكل درايفر بكل يوم
            e.HasIndex(x => new { x.DriverId, x.Day }).IsUnique();
        });

        modelBuilder.Entity<ImportAlias>(e =>
        {
            e.ToTable("ImportAliases");
            e.HasKey(x => x.Id);
            e.Property(x => x.Kind).HasMaxLength(20).IsRequired();
            e.Property(x => x.Text).HasMaxLength(150).IsRequired();
            e.HasIndex(x => new { x.Kind, x.Text }).IsUnique();
        });

        modelBuilder.Entity<AuditEntry>(e =>
        {
            e.ToTable("AuditLog");
            e.HasKey(x => x.Id);
            e.Property(x => x.UserName).HasMaxLength(128).IsRequired();
            e.Property(x => x.Action).HasMaxLength(30).IsRequired();
            e.Property(x => x.Entity).HasMaxLength(30).IsRequired();
            e.Property(x => x.EntityId).HasMaxLength(50).IsRequired();
            e.Property(x => x.Changes).HasMaxLength(4000);
            e.HasIndex(x => x.At);
            e.HasIndex(x => new { x.Entity, x.EntityId });
        });

        modelBuilder.Entity<IdempotencyRecord>(e =>
        {
            e.ToTable("IdempotencyRecords");
            e.HasKey(x => new { x.UserName, x.Key });
            e.Property(x => x.UserName).HasMaxLength(128);
            e.Property(x => x.Key).HasMaxLength(100);
            e.Property(x => x.RequestHash).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.CreatedAt);
        });

        if (Database.ProviderName == "Npgsql.EntityFrameworkCore.PostgreSQL")
            ApplyPostgresRules(modelBuilder);
    }

    /// <summary>
    /// PostgreSQL / Aurora DSQL only (MySQL is not affected). Aurora DSQL rules found by the P3 spike:
    /// * auto-numbered (identity) columns must be bigint: int ids are stored as bigint, the C# code keeps int;
    /// * identity columns need an explicit CACHE (1, or 65536 and more): see <see cref="DsqlSql.Adapt"/>.
    /// </summary>
    private static void ApplyPostgresRules(ModelBuilder modelBuilder)
    {
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entity.GetProperties())
            {
                if (property.ClrType == typeof(int) && property.IsPrimaryKey() && property.FindContainingPrimaryKey()!.Properties.Count == 1)
                {
                    property.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<int, long>(v => v, v => (int)v));
                    property.SetColumnType("bigint");
                }
            }
        }

        // Columns that point at those ids must be bigint too (foreign keys need the same type)
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var foreignKey in entity.GetForeignKeys())
            {
                for (var i = 0; i < foreignKey.Properties.Count; i++)
                {
                    var principal = foreignKey.PrincipalKey.Properties[i];
                    var dependent = foreignKey.Properties[i];
                    if (principal.GetColumnType() == "bigint" && dependent.ClrType == typeof(int))
                    {
                        dependent.SetValueConverter(new Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<int, long>(v => v, v => (int)v));
                        dependent.SetColumnType("bigint");
                    }
                }
            }
        }
    }
}
