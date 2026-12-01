using System.Globalization;
using System.Reflection;
using Babimeh.Application.Policies;
using Babimeh.Domain.Inquiries;
using Babimeh.Domain.Policies;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Babimeh.Infrastructure.Policies;

/// <summary>
/// Generates policy PDF documents (FR-POL-002) with QuestPDF.
/// Uses Dana (ExtraLight by default) as the typeface. Dana is commercial and must not be committed;
/// the font files are loaded from wwwroot/fonts/dana at runtime.
/// Falls back to the embedded Vazirmatn fonts when Dana files are not present.
/// </summary>
public sealed class PdfPolicyDocumentGenerator : IPolicyDocumentGenerator
{
    // Dana ships each weight as its own face inside one family named "dana".
    private const string PreferredFontFamily = "dana";
    private const string FallbackFontFamily = "Vazirmatn";
    private static readonly string ActiveFontFamily;
    private static readonly CultureInfo Persian = CultureInfo.GetCultureInfo("fa-IR");

    static PdfPolicyDocumentGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        ActiveFontFamily = RegisterPreferredFonts();
    }

    public Task<PolicyDocument> GenerateAsync(
        Policy policy,
        string tenantDisplayName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(policy);
        cancellationToken.ThrowIfCancellationRequested();

        var start = policy.StartsAt.ToString("yyyy/MM/dd", Persian);
        var end = policy.EndsAt.ToString("yyyy/MM/dd", Persian);
        var issued = policy.IssuedAt.ToOffset(TimeSpan.FromHours(3.5)).ToString("yyyy/MM/dd HH:mm", Persian);
        var plate = string.IsNullOrEmpty(policy.VehiclePlate) ? "—" : InquiryInput.FormatPlate(policy.VehiclePlate);
        var premium = policy.PremiumAmount > 0
            ? $"{policy.PremiumAmount.ToString("N0", CultureInfo.InvariantCulture)} ریال"
            : "—";

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(1.6f, Unit.Centimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(text => text.FontFamily(ActiveFontFamily).FontSize(10).ExtraLight().FontColor("#111827"));
                page.ContentFromRightToLeft();

                page.Header().Element(header =>
                {
                    header.Column(column =>
                    {
                        column.Item().Row(row =>
                        {
                            row.RelativeItem().Column(info =>
                            {
                                info.Item().Text(tenantDisplayName).FontSize(14).Bold();
                                info.Item().Text("بیمه‌نامه شخص ثالث — صادرشده از سامانه بابیمه")
                                    .FontSize(9).FontColor("#6B7280");
                            });
                            row.ConstantItem(180).AlignLeft()
                                .Text(policy.PolicyNumber).FontSize(11).Bold();
                        });
                        column.Item().PaddingTop(6).LineHorizontal(2).LineColor("#0F6F5C");
                    });
                });

                page.Content().PaddingVertical(14).Column(column =>
                {
                    column.Spacing(10);

                    column.Item().Text("مشخصات بیمه‌نامه").FontSize(12).Bold();
                    column.Item().Element(table => FieldTable(
                        table,
                        ("شماره بیمه‌نامه", policy.PolicyNumber),
                        ("کد رهگیری شرکت", policy.TrackingCode ?? "—"),
                        ("شرکت بیمه", policy.CompanyName),
                        ("نوع بیمه‌نامه", policy.ProductCode),
                        ("مبلغ حق بیمه", premium),
                        ("شروع اعتبار", start),
                        ("پایان اعتبار", end),
                        ("تاریخ صدور", issued),
                        ("روش صدور", policy.IssueMode == IssueMode.Auto ? "خودکار" : "دستی"),
                        ("وضعیت", policy.Status == PolicyStatus.Active ? "فعال" : "غیرفعال")));

                    column.Item().PaddingTop(4).Text("مشخصات خودرو و مالک").FontSize(12).Bold();
                    column.Item().Element(table => FieldTable(
                        table,
                        ("پلاک خودرو", plate),
                        ("کد ملی مالک", policy.OwnerNationalId ?? "—"),
                        ("شماره سفارش", policy.OrderId.ToString("N")[..8])));

                    column.Item().PaddingTop(10)
                        .Border(1).BorderColor("#E5E7EB").Background("#F9FAFB").Padding(10)
                        .Text(text =>
                        {
                            text.DefaultTextStyle(style => style.FontSize(8).LineHeight(1.9f).FontColor("#4B5563"));
                            text.Span("این سند الکترونیکی است و مطابق مقررات بیمه مرکزی معتبر است. برای استعلام اصالت، ");
                            text.Span("شماره بیمه‌نامه و کد رهگیری را در سامانه شرکت بیمه بررسی کنید. هرگونه اصلاح یا ابطال ");
                            text.Span("فقط با الحاقیه رسمی شرکت بیمه امکان‌پذیر است.");
                        });
                });

                page.Footer().Column(column =>
                {
                    column.Item().LineHorizontal(1).LineColor("#E5E7EB");
                    column.Item().PaddingTop(4).Row(row =>
                    {
                        row.RelativeItem().Text("سامانه بابیمه — پشتیبانی: ۰۲۱-۰۰۰۰۰۰۰۰")
                            .FontSize(8).FontColor("#6B7280");
                        row.RelativeItem().AlignLeft().Text(text =>
                        {
                            text.DefaultTextStyle(style => style.FontSize(8).FontColor("#6B7280"));
                            text.Span($"{policy.Id.ToString("N")[..12]}  |  صفحه ");
                            text.CurrentPageNumber();
                            text.Span(" از ");
                            text.TotalPages();
                        });
                    });
                });
            });
        });

        var bytes = document.GeneratePdf();
        return Task.FromResult(new PolicyDocument(bytes, "application/pdf", $"policy-{policy.PolicyNumber}.pdf"));
    }

    private static void FieldTable(IContainer container, params (string Label, string Value)[] rows)
    {
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(150);
                columns.RelativeColumn();
            });

            foreach (var (label, value) in rows)
            {
                table.Cell().Background("#F3F4F6").Border(0.5f).BorderColor("#E5E7EB")
                    .PaddingVertical(4).PaddingHorizontal(8)
                    .Text(label).FontSize(9).SemiBold();
                table.Cell().Border(0.5f).BorderColor("#E5E7EB")
                    .PaddingVertical(4).PaddingHorizontal(8)
                    .Text(value).FontSize(9);
            }
        });
    }

    private static string RegisterPreferredFonts()
    {
        // Dana is the preferred font. It is commercial and may not be present in all environments.
        var hasDana = TryRegisterFont("dana-extralight.ttf");
        hasDana |= TryRegisterFont("dana-light.ttf");
        hasDana |= TryRegisterFont("dana-regular.ttf");

        if (hasDana)
        {
            TryRegisterFont("dana-medium.ttf");
            TryRegisterFont("dana-demibold.ttf");
            TryRegisterFont("dana-bold.ttf");
            return PreferredFontFamily;
        }

        // Fallback to bundled OFL Vazirmatn so PDF generation remains functional in dev/test.
        if (TryRegisterFont("Vazirmatn-Regular.ttf"))
        {
            TryRegisterFont("Vazirmatn-Bold.ttf");
            return FallbackFontFamily;
        }

        throw new InvalidOperationException(
            "No PDF font found. Provide dana-extralight.ttf/dana-bold.ttf in wwwroot/fonts/dana " +
            "(commercial, do not commit) or bundled Vazirmatn fonts.");
    }

    private static bool TryRegisterFont(string fileName)
    {
        var assembly = typeof(PdfPolicyDocumentGenerator).Assembly;
        using var embedded = assembly.GetManifestResourceStream(
            $"Babimeh.Infrastructure.Policies.Fonts.{fileName}");
        if (embedded is not null)
        {
            FontManager.RegisterFont(embedded);
            return true;
        }

        foreach (var candidate in GetFontFileCandidates(fileName))
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            using var file = File.OpenRead(candidate);
            FontManager.RegisterFont(file);
            return true;
        }

        return false;
    }

    private static IEnumerable<string> GetFontFileCandidates(string fileName)
    {
        var searched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Optional explicit override, e.g. BABIMEH_FONT_PATH=/srv/babimeh/fonts
        var overridePath = Environment.GetEnvironmentVariable("BABIMEH_FONT_PATH");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            var direct = Path.GetFullPath(Path.Combine(overridePath, fileName));
            if (searched.Add(direct))
            {
                yield return direct;
            }
        }

        foreach (var root in GetSearchRoots())
        {
            foreach (var relative in new[]
                     {
                         Path.Combine("wwwroot", "fonts", "dana"),
                         Path.Combine("fonts", "dana"),
                         Path.Combine("Policies", "Fonts"),
                         Path.Combine("src", "Babimeh.Web", "wwwroot", "fonts", "dana"),
                     })
            {
                var candidate = Path.GetFullPath(Path.Combine(root, relative, fileName));
                if (searched.Add(candidate))
                {
                    yield return candidate;
                }
            }
        }
    }

    private static IEnumerable<string> GetSearchRoots()
    {
        // When running the web app the content root holds wwwroot; under test the binary
        // sits a few levels below the repository root, so walk up a bounded number of levels.
        yield return Directory.GetCurrentDirectory();

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; depth < 6 && directory is not null; depth++)
        {
            yield return directory.FullName;
            directory = directory.Parent;
        }
    }
}
