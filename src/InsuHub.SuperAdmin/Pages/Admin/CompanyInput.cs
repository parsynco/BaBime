using System.ComponentModel.DataAnnotations;

namespace InsuHub.SuperAdmin.Pages.Admin;

public sealed class CompanyInput
{
    [Required(ErrorMessage = "کد شرکت الزامی است.")]
    [StringLength(40, MinimumLength = 2, ErrorMessage = "کد شرکت باید ۲ تا ۴۰ نویسه باشد.")]
    [RegularExpression("^[A-Za-z0-9-]+$", ErrorMessage = "کد شرکت فقط حروف انگلیسی، رقم و خط تیره.")]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "نام شرکت الزامی است.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "نام شرکت باید ۲ تا ۲۰۰ نویسه باشد.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "آدرس لوگو بیش از حد طولانی است.")]
    public string? LogoUrl { get; set; }

    [Range(1200, 1600, ErrorMessage = "سال تاسیس شمسی معتبر نیست.")]
    public int? FoundedYear { get; set; }

    [Range(0, 100000, ErrorMessage = "تعداد شعب نامعتبر است.")]
    public int? BranchCount { get; set; }

    [Range(0, 5, ErrorMessage = "امتیاز باید بین ۰ تا ۵ باشد.")]
    public int? UserStars { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Selected insurance type codes (multiselect).</summary>
    public List<string> InsuranceTypeCodes { get; set; } = new();

    /// <summary>Optional uploaded logo file (png/jpg/svg).</summary>
    public Microsoft.AspNetCore.Http.IFormFile? LogoFile { get; set; }

    public Microsoft.AspNetCore.Http.IFormFile? LogoUpload { get; set; }

    public Microsoft.AspNetCore.Http.IFormFile? UploadLogo { get; set; }
}