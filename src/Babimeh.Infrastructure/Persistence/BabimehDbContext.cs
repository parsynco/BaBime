using Babimeh.Application.Billing;
using Babimeh.Application.Common;
using Babimeh.Domain.Auditing;
using Babimeh.Domain.Billing;
using Babimeh.Domain.Identity;
using Babimeh.Domain.Pricing;
using Babimeh.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Babimeh.Infrastructure.Persistence;

/// <summary>
/// DbContext. staff audit Sprint 0 tenant
/// RLS PostgreSQL.
/// </summary>
public sealed class BabimehDbContext(
    DbContextOptions<BabimehDbContext> options,
    ITenantContext tenantContext) : DbContext(options)
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<StaffUser> StaffUsers => Set<StaffUser>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<StaffInvitation> StaffInvitations => Set<StaffInvitation>();

    public DbSet<InsuranceCompany> InsuranceCompanies => Set<InsuranceCompany>();

    public DbSet<Tariff> Tariffs => Set<Tariff>();

    public DbSet<RuleSetVersion> RuleSetVersions => Set<RuleSetVersion>();

    public DbSet<SubscriptionPlan> SubscriptionPlans => Set<SubscriptionPlan>();

    public DbSet<TenantSubscription> TenantSubscriptions => Set<TenantSubscription>();

    public DbSet<TenantOnboardingRecord> TenantOnboardings => Set<TenantOnboardingRecord>();

    public DbSet<SubscriptionInvoice> SubscriptionInvoices => Set<SubscriptionInvoice>();

    public DbSet<TenantReferral> TenantReferrals => Set<TenantReferral>();

    public DbSet<TenantConsumption> TenantConsumptions => Set<TenantConsumption>();

    public DbSet<AggregateRecord> BusinessRecords => Set<AggregateRecord>();

    public DbSet<BackgroundJobRecord> BackgroundJobs => Set<BackgroundJobRecord>();

    public DbSet<BusinessCounter> BusinessCounters => Set<BusinessCounter>();

    public DbSet<OutboxRecord> OutboxMessages => Set<OutboxRecord>();

    /// <summary> EF scoped context.</summary>
    private string? CurrentTenantCode => tenantContext.TenantCode;

    private bool IsPlatformAdmin => tenantContext.IsPlatformAdmin;

    public override int SaveChanges()
    {
        GuardAuditAppendOnly();
        return base.SaveChanges();
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardAuditAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        GuardAuditAppendOnly();
        return base.SaveChangesAsync(cancellationToken);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        GuardAuditAppendOnly();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>Enforces the append-only audit guarantee (NFR-SEC-013 / §6.5).</summary>
    private void GuardAuditAppendOnly()
    {
        foreach (var entry in ChangeTracker.Entries<AuditLog>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                throw new InvalidOperationException(
                    "Audit records are append-only; updates and deletes are not permitted.");
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BabimehDbContext).Assembly);

        modelBuilder.Entity<StaffUser>()
            .HasQueryFilter(user =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && user.TenantCode == CurrentTenantCode));

        // audit tenant- insert tenant SELECT.
        modelBuilder.Entity<AuditLog>()
            .HasQueryFilter(log =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && log.TenantCode == CurrentTenantCode));
    }
}
