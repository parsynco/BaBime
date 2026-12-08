using InsuHub.Application.Inquiries;
using InsuHub.Domain.Inquiries;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.TenantPanel.Pages.TenantPanel;

[Authorize(Policy = StaffPolicies.Seller)]
public sealed class SellerInquiryModel(IInquiryService inquiries) : PageModel
{
    public IReadOnlyList<Inquiry> Items { get; private set; } = [];

    [BindProperty] public Guid CustomerId { get; set; }
    [BindProperty] public string? Plate { get; set; }
    [BindProperty] public string? OwnerNationalId { get; set; }
    [BindProperty] public string? BirthDate { get; set; }
    [BindProperty] public string? Mobile { get; set; }
    [BindProperty] public string? PostalCode { get; set; }

    [TempData] public string? StatusMessage { get; set; }
    [TempData] public string? ErrorMessage { get; set; }

    private string TenantCode => User.FindFirstValue(StaffClaims.TenantCode) ?? string.Empty;

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken cancellationToken)
    {
        try
        {
            var input = InquiryInput.Create(Plate, OwnerNationalId, BirthDate, Mobile, PostalCode);
            var result = await inquiries.StartAsync(new StartInquiryCommand(TenantCode, CustomerId, input), cancellationToken).ConfigureAwait(false);
            if (!result.Accepted || result.Inquiry is null)
            {
                ErrorMessage = result.ErrorCode ?? "INQUIRY_INVALID_INPUT";
            }
            else
            {
                StatusMessage = $"استعلام ثبت شد: {result.Inquiry.Id}";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        return RedirectToPage();
    }
}