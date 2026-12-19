using InsuHub.Application.Auditing;
using InsuHub.Application.Billing;
using InsuHub.Application.Consent;
using InsuHub.Application.DiscountTransfers;
using InsuHub.Application.Customers;
using InsuHub.Application.Experts;
using InsuHub.Application.Files;
using InsuHub.Application.Identity;
using InsuHub.Application.Landing;
using InsuHub.Application.Security;
using InsuHub.Application.Sellers;
using InsuHub.Application.Inquiries;
using InsuHub.Application.Notifications;
using InsuHub.Application.Orders;
using InsuHub.Application.Platform;
using InsuHub.Application.Policies;
using InsuHub.Application.Pricing;
using InsuHub.Application.Reporting;
using InsuHub.Application.Tenancy;
using InsuHub.Infrastructure.Auditing;
using InsuHub.Infrastructure.Billing;
using InsuHub.Infrastructure.Consent;
using InsuHub.Infrastructure.DiscountTransfers;
using InsuHub.Infrastructure.Experts;
using InsuHub.Infrastructure.Files;
using InsuHub.Infrastructure.Identity;
using InsuHub.Infrastructure.Inquiries;
using InsuHub.Infrastructure.Landing;
using InsuHub.Infrastructure.Notifications;
using InsuHub.Infrastructure.Persistence;
using InsuHub.Infrastructure.Platform;
using InsuHub.Infrastructure.Persistence.Aggregates;
using InsuHub.Infrastructure.Orders;
using InsuHub.Infrastructure.Policies;
using InsuHub.Infrastructure.Pricing;
using InsuHub.Infrastructure.Reporting;
using InsuHub.Infrastructure.Security;
using InsuHub.Infrastructure.Sellers;
using InsuHub.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInsuHubInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<TenantSeedOptions>(
            configuration.GetSection(TenantSeedOptions.SectionName));
        services.Configure<StaffSeedOptions>(
            configuration.GetSection(StaffSeedOptions.SectionName));
        services.Configure<CustomerJwtOptions>(
            configuration.GetSection(CustomerJwtOptions.SectionName));

        services.AddSingleton<IStaffPasswordHasher, Argon2idPasswordHasher>();
        services.AddSingleton<IStaffTotpService, StaffTotpService>();
        services.AddSingleton<CustomerJwtIssuer>();
        services.Configure<StaffLoginThrottleOptions>(
            configuration.GetSection(StaffLoginThrottleOptions.SectionName));
        services.Configure<StaffPasswordResetOptions>(
            configuration.GetSection(StaffPasswordResetOptions.SectionName));
        services.Configure<StaffRefreshTokenOptions>(
            configuration.GetSection(StaffRefreshTokenOptions.SectionName));
        services.AddSingleton(provider =>
            provider.GetRequiredService<IOptions<StaffPasswordResetOptions>>().Value);

        services.AddSingleton(provider =>
            provider.GetRequiredService<IOptions<StaffLoginThrottleOptions>>().Value);
        RegisterSmsSender(services, configuration);
        RegisterEncryption(services, configuration);
        RegisterFileSecurity(services, configuration);
        // SQL Server docs/DEVELOPMENT.md.
        // connection string config-driven/in-memory.
        var connectionString = configuration.GetConnectionString("Default");
        var databaseProvider = configuration["Database:Provider"];
        var durableStorage = !string.IsNullOrWhiteSpace(connectionString);
        services.AddSingleton(new BackgroundJobsOptions
        {
            Durable = durableStorage,
            PollInterval = TimeSpan.FromSeconds(Math.Clamp(
                configuration.GetValue("BackgroundJobs:PollIntervalSeconds", 2), 1, 60)),
        });

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            services.AddSingleton<ITenantDirectory, InMemoryTenantDirectory>();
            services.AddSingleton<InMemoryAuditStore>();
            services.AddSingleton<InMemoryStaffStore>();
            services.AddScoped<IStaffDirectory, InMemoryStaffDirectory>();
            services.AddScoped<IAuditLog, InMemoryAuditLog>();
            services.AddSingleton<IStaffInvitationStore, InMemoryStaffInvitationStore>();
            services.AddSingleton<IInsuranceCompanyStore, InMemoryInsuranceCompanyStore>();
            services.AddSingleton<IInsuranceTypeStore, InMemoryInsuranceTypeStore>();
            services.AddSingleton<ITariffStore, InMemoryTariffStore>();
            services.AddSingleton<IRuleSetStore, InMemoryRuleSetStore>();
            services.AddSingleton<ITenantOnboardingStore, InMemoryTenantOnboardingStore>();
            services.AddSingleton<ISubscriptionPlanStore, InMemorySubscriptionPlanStore>();
            services.AddSingleton<ITenantSubscriptionStore, InMemoryTenantSubscriptionStore>();
            services.AddSingleton<IInvoiceStore, InMemoryInvoiceStore>();
            services.AddSingleton<IReferralStore, InMemoryReferralStore>();
            services.AddSingleton<ILandingContentStore, InMemoryLandingContentStore>();
            services.AddSingleton<ILandingLeadStore, InMemoryLandingLeadStore>();
            services.AddSingleton<IConsumptionCounter, InMemoryConsumptionCounter>();
            services.AddSingleton<IQuotaGuard, PlanQuotaGuard>();
        }
        else if (IsSqliteProvider(databaseProvider))
        {
            services.AddDbContextFactory<InsuHubDbContext>(
                (provider, options) =>
                {
                    options.UseSqlite(connectionString);
                    options.ConfigureWarnings(warnings =>
                        warnings.Ignore(RelationalEventId.PendingModelChangesWarning));
                },
                ServiceLifetime.Scoped);

            RegisterEfStores(services);
        }
        else if (IsPostgresProvider(databaseProvider))
        {
            throw new InvalidOperationException(
                "PostgreSQL is not supported by this build. Use Database:Provider=SqlServer (or Sqlite for local development).");
        }
        else
        {
            // SQL Server is the default provider.
            services.AddDbContextFactory<InsuHubDbContext>(
                (provider, options) => options
                    .UseSqlServer(connectionString, sql =>
                    {
                        sql.EnableRetryOnFailure();
                        sql.MigrationsAssembly("InsuHub.Infrastructure.SqlServerMigrations");
                    })
                    .ConfigureWarnings(warnings =>
                        warnings.Ignore(RelationalEventId.PendingModelChangesWarning)),
                ServiceLifetime.Scoped);

            RegisterEfStores(services);
        }

        // OTP S1: in-memory challenge/session store (EF persistence can replace it in S1 hardening).
        if (durableStorage)
        {
            services.AddScoped<ICustomerOtpService, EfCustomerOtpService>();
            services.AddScoped<IStaffDeviceOtpService, EfStaffDeviceOtpService>();
            services.AddScoped<IStaffLoginThrottle, EfStaffLoginThrottle>();
            services.AddScoped<IStaffPasswordResetService, StaffPasswordResetService>();
            services.AddScoped<IStaffRefreshTokenStore, EfStaffRefreshTokenStore>();
        }
        else
        {
            services.AddSingleton<ICustomerOtpService, InMemoryCustomerOtpService>();
            services.AddSingleton<IStaffDeviceOtpService, InMemoryStaffDeviceOtpService>();
            services.AddSingleton<IStaffLoginThrottle, InMemoryStaffLoginThrottle>();
            services.AddSingleton<IStaffLoginHistory, InMemoryStaffLoginHistory>();
            services.AddSingleton<IStaffPasswordResetService, InMemoryStaffPasswordResetService>();
            services.AddSingleton<IStaffRefreshTokenStore, InMemoryStaffRefreshTokenStore>();
        }

        services.AddScoped<IStaffRefreshTokenService, StaffRefreshTokenService>();

        // S3: mock HTTP config + (retry/breaker) +.
        services.AddSingleton(TimeProvider.System);
        services.Configure<VerificationResilienceOptions>(
            configuration.GetSection(VerificationResilienceOptions.SectionName));
        services.AddSingleton(provider =>
            provider.GetRequiredService<IOptions<VerificationResilienceOptions>>().Value);
        services.AddSingleton<CircuitBreakerRegistry>();
        services.AddSingleton<ICircuitBreakerSnapshot>(provider => provider.GetRequiredService<CircuitBreakerRegistry>());
        services.AddSingleton<VerificationInvoker>();
        services.AddHttpClient(HttpVerificationAdapter.HttpVerificationClientName);

        RegisterVerificationProvider(services, configuration, "Identity", () => new MockIdentityAdapter(),
            (factory, options) => new HttpIdentityAdapter(factory, options));
        RegisterVerificationProvider(services, configuration, "PostalCode", () => new MockPostalCodeAdapter(),
            (factory, options) => new HttpPostalCodeAdapter(factory, options));
        RegisterVerificationProvider(services, configuration, "InsuranceHistory", () => new MockInsuranceHistoryAdapter(),
            (factory, options) => new HttpInsuranceHistoryAdapter(factory, options));

        if (!durableStorage)
        {
            services.AddSingleton<InMemoryInquiryStore>();
        }

        // S4: /RuleSet mock.
        services.Configure<PricingOptions>(configuration.GetSection(PricingOptions.SectionName));
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<PricingOptions>>().Value);
        if (durableStorage)
        {
            services.AddScoped<IQuoteStore, EfQuoteStore>();
        }
        else
        {
            services.AddSingleton<IQuoteStore, InMemoryQuoteStore>();
        }
        foreach (var source in MockInsurerQuoteSource.CreateDefaults())
        {
            services.AddSingleton(source);
        }

        services.AddScoped<IQuoteService, QuoteService>();
        services.AddScoped<IPlatformCatalogService, PlatformCatalogService>();

        // S12 () wizard tenant (FR-ADM-001/006 FR-BIZ-001/002).
        services.AddScoped<IPlanService, PlanService>();
        services.AddScoped<ITenantOnboardingService, TenantOnboardingService>();

        // S12 (FR-BIZ-005/007/008/025).
        services.Configure<InvoiceOptions>(configuration.GetSection(InvoiceOptions.SectionName));
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<InvoiceOptions>>().Value);
        services.AddScoped<IInvoiceService, InvoiceService>();
        services.AddScoped<IReferralCreditService, ReferralCreditService>();
        services.Configure<SubscriptionLifecycleOptions>(
            configuration.GetSection(SubscriptionLifecycleOptions.SectionName));
        services.AddSingleton(provider =>
            provider.GetRequiredService<IOptions<SubscriptionLifecycleOptions>>().Value);
        services.AddScoped<ISubscriptionLifecycleService, SubscriptionLifecycleService>();
        if (durableStorage)
        {
            services.AddHostedService<SubscriptionLifecycleWorker>();
        }

        // S13 (FR-REP-001/004/007).
        services.AddScoped<IReportService, ReportService>();

        // S5: / mock.
        services.Configure<OrderOptions>(configuration.GetSection(OrderOptions.SectionName));
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<OrderOptions>>().Value);
        if (durableStorage)
        {
            services.AddScoped<IOrderStore, EfOrderStore>();
            services.AddScoped<IPaymentStore, EfPaymentStore>();
        }
        else
        {
            services.AddSingleton<IOrderStore, InMemoryOrderStore>();
            services.AddSingleton<IPaymentStore, InMemoryPaymentStore>();
        }
        RegisterPaymentGateway(services, configuration);
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IPaymentService, PaymentService>();

        services.Configure<PaymentReconciliationOptions>(
            configuration.GetSection("Payments:Reconciliation"));
        services.AddSingleton(provider =>
            provider.GetRequiredService<IOptions<PaymentReconciliationOptions>>().Value);
        services.AddScoped<IPaymentReconciliationService, PaymentReconciliationService>();
        if (durableStorage)
        {
            services.AddHostedService<PaymentReconciliationWorker>();
        }

        // S6:..
        services.Configure<PolicyOptions>(configuration.GetSection(PolicyOptions.SectionName));
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<PolicyOptions>>().Value);
        if (durableStorage)
        {
            services.AddScoped<IPolicyStore, EfPolicyStore>();
            services.AddScoped<IPolicyDocumentStorage, LocalPolicyDocumentStorage>();
            services.AddScoped<IPolicyDocumentStore, FileSystemPolicyDocumentStore>();
        }
        else
        {
            services.AddSingleton<IPolicyStore, InMemoryPolicyStore>();
            services.AddSingleton<IPolicyDocumentStore, InMemoryPolicyDocumentStore>();
        }
        services.AddSingleton<IPolicyDocumentGenerator, PdfPolicyDocumentGenerator>();
        services.AddSingleton<IDocumentTokenService, HmacDocumentTokenService>();
        services.AddSingleton<ITenantExportLinkService, TenantExportLinkService>();

        services.Configure<EmailOptions>(configuration.GetSection(EmailOptions.SectionName));
        services.AddScoped<ICustomerNotificationService, CustomerNotificationService>();
        services.Configure<OutboxOptions>(configuration.GetSection(OutboxOptions.SectionName));
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<EmailOptions>>().Value);
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<OutboxOptions>>().Value);
        services.AddSingleton<IEmailSender, SmtpEmailSender>();

        if (durableStorage)
        {
            services.AddScoped<IPolicyNotificationSender, OutboxPolicyNotificationSender>();
            services.AddScoped<IPolicyEmailNotifier, OutboxPolicyEmailNotifier>();
            services.AddScoped<IInAppNotificationService, AggregateInAppNotificationService>();
            services.AddScoped<IFeatureFlagService, AggregateFeatureFlagService>();
            services.AddScoped<IInstallmentService, AggregateInstallmentService>();
            services.AddScoped<ISellerService, StaffSellerService>();
            services.AddScoped<ITenantConfigService, TenantConfigService>();
            services.AddScoped<IOrderWorkflowService, OrderWorkflowService>();
            services.AddScoped<IOrderCommentService, OrderCommentService>();
            services.AddScoped<IOrderDocumentService, OrderDocumentService>();
            services.AddScoped<ISupportPoolService, SupportPoolService>();
            services.AddScoped<IAccountantQueueService, AccountantQueueService>();
            services.AddScoped<IPriceProposalService, PriceProposalService>();
            services.AddScoped<IPaymentLinkService, PaymentLinkService>();
            services.AddScoped<IIssuerReassignmentService, IssuerReassignmentService>();
            services.AddScoped<IIssuerMembershipService, IssuerMembershipService>();
            services.AddScoped<ITenantDomainService, TenantDomainService>();
            services.AddScoped<ICustomerConsentService, AggregateCustomerConsentService>();
            services.AddScoped<ISmsBlocklist, AggregateSmsBlocklist>();
            services.AddScoped<ICustomerProfileDirectory, EfCustomerProfileDirectory>();
            services.AddScoped<ICaseNoteStore, EfCaseNoteStore>();
            services.AddScoped<ISavedVehicleStore, EfSavedVehicleStore>();
            services.AddScoped<IRejectionReasonStore, EfRejectionReasonStore>();
            services.AddScoped<INotificationTemplateStore, EfNotificationTemplateStore>();
            services.AddScoped<INotificationTemplateService, NotificationTemplateService>();
            services.AddScoped<INotificationPreferenceStore, EfNotificationPreferenceStore>();
            services.AddScoped<IPreservationCertificateStore, EfPreservationCertificateStore>();
            services.AddScoped<IPreservationCertificateService, PreservationCertificateService>();
            services.AddScoped<IStaffLoginHistory, EfStaffLoginHistory>();
            services.AddScoped<IRefundRequestStore, EfRefundRequestStore>();
            services.AddScoped<IRefundRequestService, EfRefundRequestService>();
            services.AddScoped<IApiKeyStore, EfApiKeyStore>();
            services.AddScoped<ITenantExportStore, EfTenantExportStore>();
            services.AddScoped<IApiKeyService, ApiKeyService>();
            RegisterInsurerStatusSync(services, configuration);
            services.AddSingleton<InsuHub.Infrastructure.Observability.MetricsRegistry>();
            services.AddScoped<IAuditRetention, EfAuditRetention>();
            services.AddHostedService<OutboxWorker>();
        }
        else
        {
            services.AddSingleton<IPolicyNotificationSender, LoggingPolicyNotificationSender>();
            services.AddSingleton<IPolicyEmailNotifier, LoggingPolicyEmailNotifier>();
            services.AddSingleton<IInAppNotificationService, InMemoryInAppNotificationService>();
            services.AddSingleton<IFeatureFlagService, InMemoryFeatureFlagService>();
            services.AddSingleton<IInstallmentService, InMemoryInstallmentService>();
            services.AddScoped<ISellerService, StaffSellerService>();
            services.AddSingleton<ITenantConfigService, InMemoryTenantConfigService>();
            services.AddSingleton<ITenantDomainService, NullTenantDomainService>();
            services.AddSingleton<ICustomerConsentService, InMemoryCustomerConsentService>();
            services.AddSingleton<ISmsBlocklist, InMemorySmsBlocklist>();
            services.AddSingleton<ICustomerProfileDirectory, NullCustomerProfileDirectory>();
            services.AddSingleton<ICaseNoteStore, InMemoryCaseNoteStore>();
            services.AddSingleton<IOrderWorkflowService, InMemoryOrderWorkflowService>();
            services.AddSingleton<IOrderCommentService, InMemoryOrderCommentService>();
            services.AddSingleton<IOrderDocumentService, InMemoryOrderDocumentService>();
            services.AddSingleton<ISupportPoolService, InMemorySupportPoolService>();
            services.AddSingleton<IAccountantQueueService, InMemoryAccountantQueueService>();
            services.AddSingleton<IPriceProposalService, InMemoryPriceProposalService>();
            services.AddSingleton<IPaymentLinkService, InMemoryPaymentLinkService>();
            services.AddSingleton<IIssuerReassignmentService, InMemoryIssuerReassignmentService>();
            services.AddSingleton<IIssuerMembershipService, InMemoryIssuerMembershipService>();
            services.AddSingleton<ISavedVehicleStore, InMemorySavedVehicleStore>();
            services.AddSingleton<IRejectionReasonStore, InMemoryRejectionReasonStore>();
            services.AddSingleton<INotificationTemplateStore, InMemoryNotificationTemplateStore>();
            services.AddScoped<INotificationTemplateService, NotificationTemplateService>();
            services.AddSingleton<INotificationPreferenceStore, InMemoryNotificationPreferenceStore>();
            services.AddSingleton<IPreservationCertificateStore, InMemoryPreservationCertificateStore>();
            services.AddSingleton<IPreservationCertificateService, PreservationCertificateService>();
            services.AddSingleton<IRefundRequestStore, InMemoryRefundRequestStore>();
            services.AddScoped<IRefundRequestService, InMemoryRefundRequestService>();
            services.AddScoped<IApiKeyStore, InMemoryApiKeyStore>();
            services.AddSingleton<ITenantExportStore, InMemoryTenantExportStore>();
            services.AddScoped<IApiKeyService, ApiKeyService>();
            RegisterInsurerStatusSync(services, configuration);
            services.AddSingleton<IAggregateRepository, InMemoryAggregateRepository>();
            services.AddSingleton<InsuHub.Infrastructure.Observability.MetricsRegistry>();
            services.AddSingleton<IAuditRetention>(sp =>
                new InMemoryAuditRetention(sp.GetRequiredService<InMemoryAuditStore>()));
            services.AddSingleton<IOutboxStore, InMemoryOutboxStore>();
        }
        RegisterInsurerIssuers(services, configuration);

        services.AddScoped<IIssuanceService, IssuanceService>();
        services.AddScoped<IPolicyLifecycleService, PolicyLifecycleService>();

        // S7: /.
        services.Configure<ExpertQueueOptions>(configuration.GetSection(ExpertQueueOptions.SectionName));
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<ExpertQueueOptions>>().Value);
        services.AddScoped<IExpertQueueService, ExpertQueueService>();
        services.AddHostedService<ReviewSlaWorker>();
        if (durableStorage)
        {
            services.AddScoped<IInquiryStore, EfInquiryStore>();
        }
        else
        {
            services.AddSingleton<IInquiryStore>(provider => provider.GetRequiredService<InMemoryInquiryStore>());
        }
        services.AddSingleton<InquiryExecutionDispatcher>();
        services.AddSingleton<IInquiryExecutionDispatcher>(provider => provider.GetRequiredService<InquiryExecutionDispatcher>());
        services.AddSingleton<IInquiryRateLimiter>(provider =>
            new Inquiries.InMemoryInquiryRateLimiter(
                provider.GetRequiredService<TimeProvider>(),
                20));
        if (durableStorage)
        {
            services.AddHostedService<DurableInquiryExecutionWorker>();
        }
        else
        {
            services.AddHostedService<InquiryExecutionWorker>();
        }
        services.AddScoped<InquiryExecutor>();
        services.AddScoped<IInquiryService, InquiryService>();
        services.AddScoped<IDataSubjectRequestService, DataSubjectRequestService>();

        // S8: precheck.
        services.Configure<DiscountTransferOptions>(
            configuration.GetSection(DiscountTransferOptions.SectionName));
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<DiscountTransferOptions>>().Value);
        services.AddSingleton<ITransferorDiscountProvider, MockTransferorDiscountProvider>();
        services.AddSingleton<IRelationshipVerifier, MockRelationshipVerifier>();
        services.AddSingleton<IDiscountTransferRuleProvider, DefaultDiscountTransferRuleProvider>();
        if (durableStorage)
        {
            services.AddScoped<IDiscountTransferStore, EfDiscountTransferStore>();
        }
        else
        {
            services.AddSingleton<IDiscountTransferStore, InMemoryDiscountTransferStore>();
        }
        services.AddScoped<IDiscountTransferService, DiscountTransferService>();

        // S9: /OCR.
        services.Configure<DiscountTransferWorkerOptions>(
            configuration.GetSection(DiscountTransferWorkerOptions.SectionName));
        services.AddSingleton(provider =>
            provider.GetRequiredService<IOptions<DiscountTransferWorkerOptions>>().Value);
        if (durableStorage)
        {
            services.AddScoped<IDiscountDocumentStore, EfDiscountDocumentStore>();
        }
        else
        {
            services.AddSingleton<IDiscountDocumentStore, InMemoryDiscountDocumentStore>();
        }
        services.AddSingleton<IDiscountDocumentStorage, LocalDiscountDocumentStorage>();
        services.AddSingleton<IDiscountDocumentScanner, MockDiscountDocumentScanner>();
        services.AddSingleton<IFileMalwareScanner, MockDiscountDocumentScanner>();
        services.AddSingleton<IDiscountDocumentOcr, MockDiscountDocumentOcr>();
        services.AddSingleton<IDiscountDocumentUploadTicketService, SignedDiscountUploadTicketService>();
        services.AddScoped<IDiscountTransferNotifier, CustomerDiscountTransferNotifier>();
        services.Configure<FileRetentionOptions>(
            configuration.GetSection(FileRetentionOptions.SectionName));
        services.AddSingleton(provider =>
            provider.GetRequiredService<IOptions<FileRetentionOptions>>().Value);
        if (durableStorage)
        {
            services.AddScoped<IFileRetentionService, FileRetentionService>();
            services.AddHostedService<FileRetentionWorker>();
        }

        services.AddScoped<IDiscountTransferDocumentService, DiscountTransferDocumentService>();
        services.AddScoped<IDiscountTransferReviewService, DiscountTransferReviewService>();
        services.AddSingleton<DiscountTransferExpiryWorker>();
        services.AddHostedService(provider => provider.GetRequiredService<DiscountTransferExpiryWorker>());

        // tenant S10 (FR-TNT-001/002/006): single-use
        // / /.
        services.AddScoped<ITenantUserService, TenantUserService>();
        services.AddScoped<IPlatformUserService, PlatformUserService>();
        services.AddScoped<ITenantDashboardService, TenantDashboardService>();

        return services;
    }

    /// <summary>
    /// provider HTTP
    /// mock (/).
    /// </summary>
    private static void RegisterVerificationProvider(
        IServiceCollection services,
        IConfiguration configuration,
        string name,
        Func<IVerificationAdapter> mockFactory,
        Func<IHttpClientFactory, VerificationProviderOptions, IVerificationAdapter> httpFactory)
    {
        var options = configuration
            .GetSection($"{VerificationProviderOptions.SectionName}:{name}")
            .Get<VerificationProviderOptions>() ?? new VerificationProviderOptions();

        if (options.IsConfigured)
        {
            services.AddSingleton(options);
            services.AddSingleton<IVerificationAdapter>(provider =>
                httpFactory(provider.GetRequiredService<IHttpClientFactory>(), options));
            return;
        }

        services.AddSingleton<IVerificationAdapter>(_ => mockFactory());
    }

    /// <summary>
    ///
    /// mock.
    /// </summary>
    private static void RegisterPaymentGateway(IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration
            .GetSection(PaymentGatewayOptions.SectionName)
            .Get<PaymentGatewayOptions>() ?? new PaymentGatewayOptions();

        if (options.IsMock)
        {
            services.AddSingleton(options.ZarinPal);
            services.AddSingleton<IPaymentGateway, MockPaymentGateway>();
            return;
        }

        if (!string.Equals(options.Gateway, ZarinPalPaymentGateway.GatewayCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Unsupported payment gateway '{options.Gateway}'.");
        }

        if (string.IsNullOrWhiteSpace(options.ZarinPal.MerchantId))
        {
            throw new InvalidOperationException(
                "Payments:ZarinPal:MerchantId is required when Payments:Gateway is not 'mock'.");
        }

        var zarinPal = options.ZarinPal;
        services.AddSingleton(zarinPal);
        services.AddHttpClient<IPaymentGateway, ZarinPalPaymentGateway>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(zarinPal.TimeoutSeconds, 3, 60));
        });
    }

    private static void RegisterSmsSender(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SmsOptions>(configuration.GetSection(SmsOptions.SectionName));

        // The FarazSMS client is a shared service: expose it independently of the active ISmsSender
        // provider so feature modules can call balance/pattern endpoints when credentials are configured.
        services.AddHttpClient<FarazSmsService>(client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddSingleton<IFarazSmsService>(serviceProvider => serviceProvider.GetRequiredService<FarazSmsService>());

        var provider = (configuration["Sms:Provider"] ?? "mock").Trim();
        if (provider.Equals("mock", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<ISmsSender, MockSmsSender>();
            return;
        }

        var isFarazSms = provider.Equals("farazsms", StringComparison.OrdinalIgnoreCase)
            || provider.Equals("iranpayamak", StringComparison.OrdinalIgnoreCase);

        if (!isFarazSms
            && !provider.Equals("kavenegar", StringComparison.OrdinalIgnoreCase)
            && !provider.Equals("smsir", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"SMS provider '{provider}' is not supported. Use mock, kavenegar, smsir or farazsms.");
        }

        if (string.IsNullOrWhiteSpace(configuration["Sms:ApiKey"])
            || string.IsNullOrWhiteSpace(configuration["Sms:Sender"]))
        {
            throw new InvalidOperationException(
                "Sms:ApiKey and Sms:Sender are required when Sms:Provider is not mock.");
        }

        if (isFarazSms)
        {
            services.AddSingleton<ISmsSender>(serviceProvider => serviceProvider.GetRequiredService<FarazSmsService>());
            return;
        }

        services.AddHttpClient<HttpSmsSender>();
        services.AddSingleton<ISmsSender>(serviceProvider => serviceProvider.GetRequiredService<HttpSmsSender>());
    }

    private static void RegisterEncryption(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<EncryptionOptions>(configuration.GetSection(EncryptionOptions.SectionName));
        services.Configure<PqcOptions>(configuration.GetSection(PqcOptions.SectionName));

        services.AddSingleton<AesGcmEncryptionService>();
        services.AddSingleton<PqcEncryptionService>();
        services.AddSingleton<IPqcEncryptionService>(provider => provider.GetRequiredService<PqcEncryptionService>());
        services.AddSingleton<IPostQuantumEncryptionService>(provider => provider.GetRequiredService<PqcEncryptionService>());

        // Unified service: encrypts with PQC (ML-KEM-768 + AES-256-GCM), decrypts PQC + legacy AES-GCM.
        services.AddSingleton<UnifiedCryptoService>();
        services.AddSingleton<IEncryptionService>(provider => provider.GetRequiredService<UnifiedCryptoService>());
    }

    private static void RegisterFileSecurity(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<FileSecurityOptions>(configuration.GetSection(FileSecurityOptions.SectionName));
        services.AddSingleton<IFileSecurityGuard, FileSecurityGuard>();
    }

    private static void RegisterEfStores(IServiceCollection services)
    {
        services.AddScoped<IAggregateRepository, EfAggregateRepository>();
        services.AddScoped<IBackgroundJobStore, EfBackgroundJobStore>();
        services.AddScoped<IOutboxStore, EfOutboxStore>();
        services.AddScoped<ITenantDirectory, EfTenantDirectory>();
        services.AddScoped<IStaffDirectory, EfStaffDirectory>();
        services.AddScoped<IAuditLog, EfAuditLog>();
        services.AddScoped<IStaffInvitationStore, EfStaffInvitationStore>();
        services.AddScoped<IInsuranceCompanyStore, EfInsuranceCompanyStore>();
        services.AddScoped<IInsuranceTypeStore, EfInsuranceTypeStore>();
        services.AddScoped<ITariffStore, EfTariffStore>();
        services.AddScoped<IRuleSetStore, EfRuleSetStore>();
        services.AddScoped<ITenantOnboardingStore, EfTenantOnboardingStore>();
        services.AddScoped<ISubscriptionPlanStore, EfSubscriptionPlanStore>();
        services.AddScoped<ITenantSubscriptionStore, EfTenantSubscriptionStore>();
        services.AddScoped<IInvoiceStore, EfInvoiceStore>();
        services.AddScoped<IReferralStore, EfReferralStore>();
        services.AddScoped<ILandingContentStore, EfLandingContentStore>();
        services.AddScoped<ILandingLeadStore, EfLandingLeadStore>();

        services.AddSingleton<IConsumptionCounter, EfConsumptionCounter>();
        services.AddSingleton<IQuotaGuard, PlanQuotaGuard>();
    }

    private static bool IsSqliteProvider(string? provider) =>
        string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase)
        || string.Equals(provider, "SQLite", StringComparison.OrdinalIgnoreCase);

    private static void RegisterInsurerIssuers(IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(InsurerIssuanceOptions.SectionName).Get<InsurerIssuanceOptions>()
                      ?? new InsurerIssuanceOptions();
        services.AddSingleton(options);
        if (options.IsConfigured)
        {
            var codes = string.IsNullOrWhiteSpace(options.CompanyCode)
                ? MockInsurerQuoteSource.CreateDefaults().Select(s => s.CompanyCode).ToArray()
                : [options.CompanyCode.Trim()];
            foreach (var code in codes)
            {
                services.AddScoped<IPolicyIssuer>(_ => new HttpInsurerIssuer(
                    _.GetRequiredService<IHttpClientFactory>(), options, code));
            }

            services.AddHttpClient(HttpInsurerIssuer.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds, 1, 60));
            });
            return;
        }

        var mockIssuerFailure = configuration.GetValue("Policies:MockIssuerFailure", false);
        foreach (var source in MockInsurerQuoteSource.CreateDefaults())
        {
            services.AddSingleton<IPolicyIssuer>(new MockPolicyIssuer(source.CompanyCode, mockIssuerFailure));
        }
    }

    private static void RegisterInsurerStatusSync(IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(InsurerStatusOptions.SectionName).Get<InsurerStatusOptions>()
                      ?? new InsurerStatusOptions();
        services.AddSingleton(options);
        if (options.IsConfigured)
        {
            services.AddHttpClient(HttpInsurerPolicyStatusSync.HttpClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(Math.Clamp(options.TimeoutSeconds, 1, 60));
            });
            services.AddScoped<IInsurerPolicyStatusSync, HttpInsurerPolicyStatusSync>();
            return;
        }

        services.AddScoped<IInsurerPolicyStatusSync, StubInsurerPolicyStatusSync>();
    }

    private static bool IsPostgresProvider(string? provider) =>
        string.Equals(provider, "Postgres", StringComparison.OrdinalIgnoreCase)
        || string.Equals(provider, "PostgreSQL", StringComparison.OrdinalIgnoreCase)
        || string.Equals(provider, "Npgsql", StringComparison.OrdinalIgnoreCase);

    private static bool IsSqlServerProvider(string? provider) =>
        string.Equals(provider, "SqlServer", StringComparison.OrdinalIgnoreCase)
        || string.Equals(provider, "SQLServer", StringComparison.OrdinalIgnoreCase)
        || string.Equals(provider, "MSSQL", StringComparison.OrdinalIgnoreCase)
        || string.Equals(provider, "Microsoft SQL Server", StringComparison.OrdinalIgnoreCase);
}
