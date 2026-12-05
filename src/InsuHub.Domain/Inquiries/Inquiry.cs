namespace InsuHub.Domain.Inquiries;

/// <summary>
/// tenant.
/// (FR-CUST-003).
/// </summary>
public sealed class Inquiry
{
    private readonly Dictionary<VerificationServiceKind, VerificationServiceResult> _services = new();

    // API
    // snapshot.
    private readonly object _servicesGate = new();

    public Inquiry(Guid id, string tenantCode, Guid customerId, InquiryInput input, DateTimeOffset? createdAt = null)
    {
        Id = id;
        TenantCode = tenantCode;
        CustomerId = customerId;
        Input = input;
        CreatedAt = createdAt ?? DateTimeOffset.UtcNow;

        foreach (var kind in Enum.GetValues<VerificationServiceKind>())
        {
            _services[kind] = VerificationServiceResult.Pending(kind);
        }
    }

    public Guid Id { get; }

    public string TenantCode { get; }

    public Guid CustomerId { get; private set; }

    /// <summary>
    /// Transfers ownership of a guest inquiry to a real customer (used when a guest selects a quote and logs in).
    /// </summary>
    public void AssignCustomer(Guid customerId)
    {
        if (CustomerId != Guid.Empty && CustomerId != customerId)
        {
            throw new InvalidOperationException("Inquiry already owned by another customer.");
        }
        CustomerId = customerId;
    }

    public InquiryInput Input { get; }

    public InquiryStatus Status { get; private set; } = InquiryStatus.Running;

    public InquiryDecision? Decision { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset? CompletedAt { get; private set; }

    public IReadOnlyCollection<VerificationServiceResult> Services
    {
        get
        {
            lock (_servicesGate)
            {
                return _services.Values.ToArray();
            }
        }
    }

    public VerificationServiceResult ServiceOf(VerificationServiceKind kind)
    {
        lock (_servicesGate)
        {
            return _services[kind];
        }
    }

    public void MarkRunning(VerificationServiceKind kind)
    {
        lock (_servicesGate)
        {
            _services[kind] = VerificationServiceResult.Running(kind);
        }
    }

    public void Record(VerificationServiceResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        lock (_servicesGate)
        {
            _services[result.Kind] = result;
        }
    }

    /// <summary>
    /// Rehydrates a persisted inquiry without replaying verification decisions.
    /// Used by the persistence layer only; business code must use the domain methods.
    /// </summary>
    public static Inquiry Restore(
        Guid id,
        string tenantCode,
        Guid customerId,
        InquiryInput input,
        InquiryStatus status,
        InquiryDecision? decision,
        DateTimeOffset createdAt,
        DateTimeOffset? completedAt,
        IEnumerable<VerificationServiceResult> services)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(services);

        var inquiry = new Inquiry(id, tenantCode, customerId, input, createdAt)
        {
            Status = status,
            Decision = decision,
            CompletedAt = completedAt,
        };

        lock (inquiry._servicesGate)
        {
            inquiry._services.Clear();
            foreach (var service in services)
            {
                inquiry._services[service.Kind] = service;
            }
        }

        return inquiry;
    }

    /// <summary>
    /// </summary>
    public bool TryComplete()
    {
        lock (_servicesGate)
        {
            if (Status == InquiryStatus.Completed) return false;
            if (_services.Values.Any(s => s.State is VerificationServiceState.Pending or VerificationServiceState.Running))
            {
                return false;
            }

            Decision = InquiryDecisionEngine.Decide(_services.Values);
            Status = InquiryStatus.Completed;
            CompletedAt = DateTimeOffset.UtcNow;
            return true;
        }
    }
}
