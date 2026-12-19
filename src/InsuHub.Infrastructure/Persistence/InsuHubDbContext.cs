using InsuHub.Application.Billing;
using InsuHub.Application.Common;
using InsuHub.Domain.Auditing;
using InsuHub.Domain.Billing;
using InsuHub.Domain.Identity;
using InsuHub.Domain.Orders;
using InsuHub.Domain.Landing;
using InsuHub.Domain.Pricing;
using InsuHub.Domain.Tenancy;
using InsuHub.Application.Security;
using Microsoft.EntityFrameworkCore;

namespace InsuHub.Infrastructure.Persistence;

/// <summary>
/// DbContext. staff audit Sprint 0 tenant
/// RLS PostgreSQL.
/// </summary>
public sealed class InsuHubDbContext(
    DbContextOptions<InsuHubDbContext> options,
    ITenantContext tenantContext,
    IEncryptionService? encryptionService = null) : DbContext(options)
{
    private readonly IEncryptionService? _encryption = encryptionService;
    public DbSet<Tenant> Tenants => Set<Tenant>();

    public DbSet<TenantConfig> TenantConfigs => Set<TenantConfig>();

    public DbSet<ConfigKeySchema> ConfigKeySchemas => Set<ConfigKeySchema>();

    public DbSet<PaymentLinkReason> PaymentLinkReasons => Set<PaymentLinkReason>();

    public DbSet<OrderStatusDefinition> OrderStatusDefinitions => Set<OrderStatusDefinition>();

    public DbSet<OrderTransitionDefinition> OrderTransitionDefinitions => Set<OrderTransitionDefinition>();

    public DbSet<OrderTransition> OrderTransitions => Set<OrderTransition>();

    public DbSet<OrderComment> OrderComments => Set<OrderComment>();

    public DbSet<OrderDocument> OrderDocuments => Set<OrderDocument>();

    public DbSet<SupportPool> SupportPools => Set<SupportPool>();

    public DbSet<PoolMember> PoolMembers => Set<PoolMember>();

    public DbSet<PriceProposal> PriceProposals => Set<PriceProposal>();

    public DbSet<PaymentLink> PaymentLinks => Set<PaymentLink>();

    public DbSet<StaffUser> StaffUsers => Set<StaffUser>();

    public DbSet<IssuerMembership> IssuerMemberships => Set<IssuerMembership>();

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    public DbSet<StaffInvitation> StaffInvitations => Set<StaffInvitation>();

    public DbSet<InsuranceCompany> InsuranceCompanies => Set<InsuranceCompany>();

    public DbSet<InsuranceType> InsuranceTypes => Set<InsuranceType>();

    public DbSet<Tariff> Tariffs => Set<Tariff>();

    public DbSet<InsuranceCompanyRule> InsuranceCompanyRules => Set<InsuranceCompanyRule>();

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

    public DbSet<LandingContentBlock> LandingContentBlocks => Set<LandingContentBlock>();

    public DbSet<LandingLead> LandingLeads => Set<LandingLead>();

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

    private static void ApplyEncryptedConverters(ModelBuilder modelBuilder, IEncryptionService encryption)
    {
        var enc = EncryptedNonNullableStringConverter.Create(encryption);
        var encN = EncryptedStringConverter.Create(encryption);

        // Aggregate (business) records: encrypt the JSON payload (contains customer PII, tokens, orders, payments, etc.).
        modelBuilder.Entity<AggregateRecord>()
            .Property(record => record.Payload)
            .HasConversion(enc);

        // Background jobs: encrypt payload and last error (may contain PII/identifiers).
        modelBuilder.Entity<BackgroundJobRecord>()
            .Property(job => job.Payload)
            .HasConversion(enc);
        modelBuilder.Entity<BackgroundJobRecord>()
            .Property(job => job.LastError)
            .HasConversion(encN);

        // Outbox messages: encrypt recipient/subject/body/last error.
        modelBuilder.Entity<OutboxRecord>()
            .Property(message => message.Recipient)
            .HasConversion(enc);
        modelBuilder.Entity<OutboxRecord>()
            .Property(message => message.Subject)
            .HasConversion(encN);
        modelBuilder.Entity<OutboxRecord>()
            .Property(message => message.Body)
            .HasConversion(enc);
        modelBuilder.Entity<OutboxRecord>()
            .Property(message => message.LastError)
            .HasConversion(encN);

        // Staff users: encrypt sensitive secrets and PII. Email is kept plaintext for login/lookup/index.
        modelBuilder.Entity<StaffUser>()
            .Property(user => user.DisplayName)
            .HasConversion(enc);
        modelBuilder.Entity<StaffUser>()
            .Property(user => user.PasswordHash)
            .HasConversion(enc);
        modelBuilder.Entity<StaffUser>()
            .Property(user => user.TotpSecret)
            .HasConversion(enc);
        modelBuilder.Entity<StaffUser>()
            .Property(user => user.TotpRecoveryCodeHashes)
            .HasConversion(enc);

        // Audit logs: encrypt PII-bearing fields.
        modelBuilder.Entity<AuditLog>()
            .Property(log => log.Summary)
            .HasConversion(enc);
        modelBuilder.Entity<AuditLog>()
            .Property(log => log.IpAddress)
            .HasConversion(encN);
        modelBuilder.Entity<AuditLog>()
            .Property(log => log.ActorEmail)
            .HasConversion(encN);

        // Tenant onboarding: encrypt PII.
        modelBuilder.Entity<TenantOnboardingRecord>()
            .Property(row => row.LegalName)
            .HasConversion(encN);
        modelBuilder.Entity<TenantOnboardingRecord>()
            .Property(row => row.NationalId)
            .HasConversion(encN);
        modelBuilder.Entity<TenantOnboardingRecord>()
            .Property(row => row.InvitedAdminEmail)
            .HasConversion(encN);
        modelBuilder.Entity<TenantOnboardingRecord>()
            .Property(row => row.SandboxTestNote)
            .HasConversion(encN);

        // Tenant branding owned type: encrypt PII/contact fields.
        modelBuilder.Entity<Tenant>().OwnsOne(tenant => tenant.Branding, branding =>
        {
            branding.Property(item => item.DisplayName).HasConversion(enc);
            branding.Property(item => item.SupportPhone).HasConversion(encN);
            branding.Property(item => item.LogoUrl).HasConversion(encN);
        });

        // Subscription invoices: encrypt failure reason (can contain provider details).
        modelBuilder.Entity<SubscriptionInvoice>()
            .Property(invoice => invoice.FailureReason)
            .HasConversion(encN);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InsuHubDbContext).Assembly);

        if (_encryption is not null)
        {
            ApplyEncryptedConverters(modelBuilder, _encryption);
        }

        modelBuilder.Entity<StaffUser>()
            .HasQueryFilter(user =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && user.TenantCode == CurrentTenantCode));

        modelBuilder.Entity<TenantConfig>()
            .HasQueryFilter(config =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && config.TenantCode == CurrentTenantCode));

        modelBuilder.Entity<PaymentLinkReason>()
            .HasQueryFilter(reason =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && reason.TenantCode == CurrentTenantCode));

        modelBuilder.Entity<IssuerMembership>()
            .HasQueryFilter(membership =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && membership.TenantCode == CurrentTenantCode));

        modelBuilder.Entity<OrderStatusDefinition>()
            .HasQueryFilter(item =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && item.TenantCode == CurrentTenantCode));

        modelBuilder.Entity<OrderTransitionDefinition>()
            .HasQueryFilter(item =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && item.TenantCode == CurrentTenantCode));

        modelBuilder.Entity<OrderTransition>()
            .HasQueryFilter(item =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && item.TenantCode == CurrentTenantCode));

        modelBuilder.Entity<OrderComment>()
            .HasQueryFilter(item =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && item.TenantCode == CurrentTenantCode));

        modelBuilder.Entity<OrderDocument>()
            .HasQueryFilter(item =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && item.TenantCode == CurrentTenantCode));

        modelBuilder.Entity<SupportPool>()
            .HasQueryFilter(item =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && item.TenantCode == CurrentTenantCode));

        modelBuilder.Entity<PriceProposal>()
            .HasQueryFilter(item =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && item.TenantCode == CurrentTenantCode));

        modelBuilder.Entity<PaymentLink>()
            .HasQueryFilter(item =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && item.TenantCode == CurrentTenantCode));

        // audit tenant- insert tenant SELECT.
        modelBuilder.Entity<AuditLog>()
            .HasQueryFilter(log =>
                IsPlatformAdmin
                || (CurrentTenantCode != null && log.TenantCode == CurrentTenantCode));
    }
}
