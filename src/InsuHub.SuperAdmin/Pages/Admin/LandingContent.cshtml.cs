using System.Security.Claims;
using InsuHub.Application.Landing;
using InsuHub.Domain.Landing;
using InsuHub.Web.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InsuHub.SuperAdmin.Pages.Admin;

[Authorize(Policy = StaffPolicies.PlatformAdmin)]
public sealed class LandingContentModel(ILandingContentStore store) : PageModel
{
    public IReadOnlyList<LandingContentBlock> Blocks { get; private set; } = [];

    [BindProperty]
    public ContentInput Input { get; set; } = new();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        ViewData["Title"] = "محتوای لندینگ | مدیریت InsuHub";
        ViewData["Heading"] = "محتوای لندینگ";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Blocks = await store.ListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IActionResult> OnPostCreateAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            await OnGetAsync(cancellationToken).ConfigureAwait(false);
            return Page();
        }

        try
        {
            var block = LandingContentBlock.Create(Input.Key, Input.Title, Input.Body, Input.IsPublished);
            await store.AddAsync(block, cancellationToken).ConfigureAwait(false);
            StatusMessage = "بلوک محتوا اضافه شد.";
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUpdateAsync(string key, string title, string body, bool isPublished, CancellationToken cancellationToken)
    {
        var block = LandingContentBlock.Create(key, title, body, isPublished);
        var updated = await store.UpdateAsync(block, cancellationToken).ConfigureAwait(false);
        StatusMessage = updated ? "بلوک به‌روزرسانی شد." : "بلوک یافت نشد.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteAsync(string key, CancellationToken cancellationToken)
    {
        var deleted = await store.DeleteAsync(key, cancellationToken).ConfigureAwait(false);
        StatusMessage = deleted ? "بلوک حذف شد." : "بلوک یافت نشد.";
        return RedirectToPage();
    }

    public sealed class ContentInput
    {
        [System.ComponentModel.DataAnnotations.Required]
        public string Key { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.Required]
        public string Title { get; set; } = string.Empty;

        [System.ComponentModel.DataAnnotations.Required]
        public string Body { get; set; } = string.Empty;

        public bool IsPublished { get; set; } = true;
    }
}
