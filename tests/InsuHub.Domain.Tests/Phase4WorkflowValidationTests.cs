using InsuHub.Application.Orders;

namespace InsuHub.Domain.Tests;

/// <summary>
/// Phase 4: tenant workflow validation guards (doc 24, R8).
/// </summary>
public sealed class Phase4WorkflowValidationTests
{
    private static List<WorkflowStatusInput> BaseStatuses() =>
    [
        new("pending", "Pending", false, 1),
        new("in_review", "In review", false, 2),
        new("issued", "Issued", true, 3),
        new("cancelled", "Cancelled", true, 4),
    ];

    [Fact]
    public void ValidWorkflowPasses()
    {
        var transitions = new List<WorkflowTransitionInput>
        {
            new("pending", "in_review", "customer,seller", false, false),
            new("in_review", "issued", "issuance_expert", false, false),
        };
        Assert.Null(WorkflowValidation.Validate(BaseStatuses(), transitions));
    }

    [Fact]
    public void MissingIssuedIsRejected()
    {
        var statuses = BaseStatuses().Where(s => s.Code != "issued").ToList();
        Assert.Equal("TERMINAL_STATE_ISSUED_REQUIRED", WorkflowValidation.Validate(statuses, []));
    }

    [Fact]
    public void MissingCancelledIsRejected()
    {
        var statuses = BaseStatuses().Where(s => s.Code != "cancelled").ToList();
        Assert.Equal("TERMINAL_STATE_CANCELLED_REQUIRED", WorkflowValidation.Validate(statuses, []));
    }

    [Fact]
    public void IssuedMustBeTerminal()
    {
        var statuses = BaseStatuses().Select(s => s.Code == "issued" ? s with { IsTerminal = false } : s).ToList();
        Assert.Equal("ISSUED_MUST_BE_TERMINAL", WorkflowValidation.Validate(statuses, []));
    }

    [Fact]
    public void DuplicateStatusCodeIsRejected()
    {
        var statuses = BaseStatuses();
        statuses.Add(new("pending", "Dup", false, 5));
        Assert.Equal("DUPLICATE_STATUS_CODE", WorkflowValidation.Validate(statuses, []));
    }

    [Fact]
    public void BadStatusCodeIsRejected()
    {
        var statuses = BaseStatuses();
        statuses.Add(new("Bad Code!", "Bad", false, 5));
        Assert.Equal("STATUS_CODE_INVALID", WorkflowValidation.Validate(statuses, []));
    }

    [Fact]
    public void UnknownTransitionTargetIsRejected()
    {
        var transitions = new List<WorkflowTransitionInput>
        {
            new("pending", "nowhere", "seller", false, false),
        };
        Assert.Equal("TRANSITION_TO_UNKNOWN", WorkflowValidation.Validate(BaseStatuses(), transitions));
    }

    [Fact]
    public void InvalidRoleIsRejected()
    {
        var transitions = new List<WorkflowTransitionInput>
        {
            new("pending", "in_review", "hacker", false, false),
        };
        Assert.Equal("TRANSITION_ROLE_INVALID", WorkflowValidation.Validate(BaseStatuses(), transitions));
    }

    [Fact]
    public void EmptyRolesIsRejected()
    {
        var transitions = new List<WorkflowTransitionInput>
        {
            new("pending", "in_review", "", false, false),
        };
        Assert.Equal("TRANSITION_ROLES_REQUIRED", WorkflowValidation.Validate(BaseStatuses(), transitions));
    }

    [Fact]
    public void DuplicateTransitionIsRejected()
    {
        var transitions = new List<WorkflowTransitionInput>
        {
            new("pending", "in_review", "seller", false, false),
            new("pending", "in_review", "customer", false, false),
        };
        Assert.Equal("DUPLICATE_TRANSITION", WorkflowValidation.Validate(BaseStatuses(), transitions));
    }
}
