using InsuHub.Application.Files;
using Microsoft.AspNetCore.Http;

namespace InsuHub.Web.Middleware;

/// <summary>
/// Automatically protects every multipart/form-data upload on the platform by running
/// the shared <see cref="IFileSecurityGuard"/> before the request reaches an endpoint.
/// </summary>
public sealed class FileUploadSecurityMiddleware(RequestDelegate next, IFileSecurityGuard guard)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (HttpMethods.IsPost(context.Request.Method) || HttpMethods.IsPut(context.Request.Method))
        {
            // Discount-transfer documents are validated (and quarantined) by the document service.
            if (!context.Request.Path.Value?.Contains("/discount-transfers/", StringComparison.OrdinalIgnoreCase) == true
                && context.Request.HasFormContentType)
            {
                IFormCollection form;
                try
                {
                    form = await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);
                }
                catch
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    await context.Response.WriteAsJsonAsync(new { error = new { code = "FILE_FORM_INVALID", message = "بارگذاری فایل نامعتبر است." } }).ConfigureAwait(false);
                    return;
                }

                foreach (var file in form.Files)
                {
                    await using var stream = file.OpenReadStream();
                    var result = await guard.ValidateAsync(
                        file.FileName,
                        file.ContentType,
                        file.Length,
                        stream,
                        scanForMalware: true,
                        context.RequestAborted).ConfigureAwait(false);

                    if (!result.Succeeded)
                    {
                        context.Response.StatusCode = StatusCodes.Status400BadRequest;
                        await context.Response.WriteAsJsonAsync(new
                        {
                            error = new
                            {
                                code = result.ErrorCode ?? "FILE_SECURITY_REJECTED",
                                message = result.ErrorMessage ?? "فایل بارگذاری‌شده توسط محافظ امنیتی رد شد.",
                            },
                        }).ConfigureAwait(false);
                        return;
                    }
                }
            }
        }

        await next(context).ConfigureAwait(false);
    }
}
