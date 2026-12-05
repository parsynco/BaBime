using InsuHub.Web.Auth;
using InsuHub.Web.Hosting;
using System.Security.Claims;
using InsuHub.Application.DiscountTransfers;
using InsuHub.Domain.DiscountTransfers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.Customer.Pages.App;

[Authorize(Policy = "Customer")]
public sealed class DiscountTransferModel(
    IDiscountTransferService transfers,
    IDiscountTransferDocumentService documents) : PageModel
{
    public string Error { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;

    public DiscountTransferPrecheckResult? Precheck { get; set; }
    public DiscountTransferRequest? TransferRequest { get; set; }
    public IReadOnlyList<DiscountTransferDocument> RequestDocuments { get; set; } = [];

    [BindProperty] public string CompanyCode { get; set; } = "alborz";
    [BindProperty] public string TransferorNationalId { get; set; } = string.Empty;
    [BindProperty] public string ReceiverNationalId { get; set; } = string.Empty;
    [BindProperty] public string Relationship { get; set; } = "parent";
    [BindProperty] public string SourcePlate { get; set; } = string.Empty;
    [BindProperty] public string TargetPlate { get; set; } = string.Empty;
    [BindProperty] public string TargetVehicleCategory { get; set; } = "sedan";
    [BindProperty] public int TargetVehicleYear { get; set; } = 1395;
    [BindProperty] public long TargetVehicleValue { get; set; } = 8500000000;
    [BindProperty] public int TargetClaimCount { get; set; } = 0;
    [BindProperty] public bool LegalAccepted { get; set; }
    [BindProperty] public Guid? RequestId { get; set; }
    [BindProperty] public string? DocumentType { get; set; }
    [BindProperty] public IFormFile? UploadFile { get; set; }

    private bool TryReadCaller(out string tenantCode, out Guid customerId)
    {
        tenantCode = User.FindFirstValue(CustomerClaims.TenantCodeClaim) ?? string.Empty;
        var idValue = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
        customerId = Guid.Empty;
        return !string.IsNullOrWhiteSpace(tenantCode) && Guid.TryParse(idValue, out customerId);
    }

    public async Task OnGetAsync(CancellationToken ct)
    {
        ViewData["Title"] = "انتقال تخفیف عدم خسارت | InsuHub";
        if (!TryReadCaller(out var tenantCode, out var customerId)) return;
        var list = await transfers.ListAsync(tenantCode, customerId, ct);
        if (list.Count > 0)
        {
            TransferRequest = list[0];
            RequestDocuments = await documents.ListAsync(tenantCode, customerId, TransferRequest.Id, ct) ?? [];
        }
    }

    public async Task<IActionResult> OnPostPrecheckAsync(CancellationToken ct)
    {
        if (!TryReadCaller(out var tenantCode, out var customerId))
        {
            Error = "احراز هویت نشده است.";
            return Page();
        }
        var result = await transfers.PrecheckAsync(new DiscountTransferPrecheckCommand(
            tenantCode, customerId, CompanyCode, TransferorNationalId, ReceiverNationalId,
            Relationship, SourcePlate, TargetPlate, TargetVehicleCategory,
            TargetVehicleYear, TargetVehicleValue, TargetClaimCount), ct);
        if (!result.Succeeded)
        {
            Error = result.ErrorMessage ?? "پیش‌بررسی انجام نشد.";
            return Page();
        }
        Precheck = result;
        return Page();
    }

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken ct)
    {
        if (!TryReadCaller(out var tenantCode, out var customerId))
        {
            Error = "احراز هویت نشده است.";
            return Page();
        }
        var result = await transfers.CreateAsync(new DiscountTransferCreateCommand(
            tenantCode, customerId, CompanyCode, TransferorNationalId, ReceiverNationalId,
            Relationship, SourcePlate, TargetPlate, TargetVehicleCategory,
            TargetVehicleYear, TargetVehicleValue, TargetClaimCount, LegalAccepted), ct);
        if (!result.Succeeded)
        {
            Error = result.ErrorMessage ?? "ثبت درخواست انجام نشد.";
            if (result.Evaluation is not null) Precheck = new DiscountTransferPrecheckResult(
                DiscountTransferFailure.NotEligible, result.ErrorCode, result.ErrorMessage, result.Evaluation, null);
            return Page();
        }
        TransferRequest = result.Request;
        Message = $"درخواست #{TransferRequest!.RequestNo} ثبت شد.";
        if (TransferRequest is not null)
            RequestDocuments = await documents.ListAsync(tenantCode, customerId, TransferRequest.Id, ct) ?? [];
        return Page();
    }

    public async Task<IActionResult> OnPostUploadAsync(CancellationToken ct)
    {
        if (!TryReadCaller(out var tenantCode, out var customerId) || RequestId is null || UploadFile is null)
        {
            Error = "فایل یا درخواست نامعتبر است.";
            return Page();
        }
        var dt = DiscountDocumentTypes.Normalize(DocumentType) ?? DocumentType ?? string.Empty;
        await using var stream = UploadFile!.OpenReadStream();
        var result = await documents.UploadAsync(new DiscountDocumentUploadCommand(
            tenantCode, customerId, RequestId.Value, dt, UploadFile.FileName, UploadFile.ContentType, UploadFile.Length, stream), ct);
        if (!result.Succeeded)
        {
            Error = result.ErrorMessage ?? "بارگذاری مدرک انجام نشد.";
        }
        else
        {
            Message = "مدرک بارگذاری شد.";
        }
        var req = await transfers.GetAsync(tenantCode, customerId, RequestId.Value, ct);
        TransferRequest = req;
        if (req is not null)
            RequestDocuments = await documents.ListAsync(tenantCode, customerId, req.Id, ct) ?? [];
        return Page();
    }
}
