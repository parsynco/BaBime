using System.Text;
using InsuHub.Application.Files;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InsuHub.Infrastructure.Files;

public sealed partial class FileSecurityGuard(
    IOptions<FileSecurityOptions> options,
    IEnumerable<IFileMalwareScanner> scanners,
    ILogger<FileSecurityGuard> logger) : IFileSecurityGuard
{
    private static readonly string[] DangerousTokens =
    [
        "<script", "</script>", "javascript:", "vbscript:", "data:text/html",
        "<?php", "<?=", "<%", "<%=", "eval(", "exec(", "system(", "passthru(",
        "shell_exec(", "base64_decode(", "proc_open(", "popen(", "assert(",
        "file_get_contents(", "move_uploaded_file(", "cmd.exe", "/bin/sh",
        "/bin/bash", "powershell", "wscript", "cscript",
    ];

    private static readonly string[] DangerousPdfTokens =
    [
        "/javascript", "/js", "/launch", "/embeddedfile", "/richmedia",
        "/xfa", "/openaction", "/aa", "/submitform",
    ];

    public async Task<FileSecurityResult> ValidateAsync(
        string fileName,
        string? declaredContentType,
        long sizeBytes,
        Stream content,
        bool scanForMalware = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        var opts = options.Value;

        if (sizeBytes <= 0 || sizeBytes > opts.MaxBytes)
        {
            return FileSecurityResult.Fail("FILE_TOO_LARGE", "حجم فایل باید بیشتر از صفر و در محدوده مجاز باشد.");
        }

        await using var buffer = new MemoryStream();
        var copy = await CopyWithLimitAsync(content, buffer, opts.MaxBytes, cancellationToken).ConfigureAwait(false);
        if (!copy.Succeeded)
        {
            return FileSecurityResult.Fail("FILE_TOO_LARGE", "حجم فایل بیشتر از محدوده مجاز است.");
        }

        var data = buffer.ToArray();
        if (data.Length == 0 || data.Length > opts.MaxBytes)
        {
            return FileSecurityResult.Fail("FILE_TOO_LARGE", "حجم فایل باید بیشتر از صفر و در محدوده مجاز باشد.");
        }

        var nameResult = ValidateFileName(fileName, opts);
        if (!nameResult.Succeeded)
        {
            return nameResult;
        }

        var extension = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
        if (opts.BlockedExtensions.Contains(extension))
        {
            return FileSecurityResult.Fail("FILE_EXTENSION_BLOCKED", "پسوند فایل مجاز نیست.");
        }

        if (!opts.AllowedExtensions.TryGetValue(extension, out var expectedType))
        {
            return FileSecurityResult.Fail("FILE_TYPE_UNSUPPORTED", "نوع فایل پشتیبانی نمی‌شود.");
        }

        if (!string.IsNullOrWhiteSpace(declaredContentType)
            && !string.Equals(declaredContentType.Trim(), expectedType, StringComparison.OrdinalIgnoreCase))
        {
            return FileSecurityResult.Fail("FILE_CONTENT_TYPE_MISMATCH", "نوع اعلام‌شده فایل با پسوند آن سازگار نیست.");
        }

        var detectedType = DetectContentType(data.AsSpan(0, Math.Min(16, data.Length)));
        if (detectedType is null || !string.Equals(detectedType, expectedType, StringComparison.Ordinal))
        {
            return FileSecurityResult.Fail("FILE_CONTENT_MISMATCH", "محتوای فایل با نوع اعلام‌شده سازگار نیست.");
        }

        var dangerous = ScanDangerousContent(data, extension);
        if (!dangerous.Succeeded)
        {
            return dangerous;
        }

        if (scanForMalware)
        {
            foreach (var scanner in scanners)
            {
            try
            {
                await using var stream = new MemoryStream(data, writable: false);
                var clean = await scanner.IsCleanAsync(stream, fileName, cancellationToken).ConfigureAwait(false);
                if (!clean)
                {
                    LogQuarantined(logger, fileName);
                    return FileSecurityResult.Fail("FILE_MALWARE_DETECTED", "فایل بارگذاری‌شده آلوده تشخیص داده شد.");
                }
            }
            catch (Exception ex)
            {
                LogScannerError(logger, ex);
                return FileSecurityResult.Fail("FILE_SCAN_FAILED", "بررسی امنیتی فایل با خطا مواجه شد.");
            }
            }
        }

        return FileSecurityResult.Ok();
    }

    private static FileSecurityResult ValidateFileName(string fileName, FileSecurityOptions opts)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return FileSecurityResult.Fail("FILE_NAME_INVALID", "نام فایل معتبر نیست.");
        }

        var name = fileName.Trim();
        if (name.Length > opts.MaxFileNameLength)
        {
            return FileSecurityResult.Fail("FILE_NAME_INVALID", "نام فایل بیش از حد مجاز است.");
        }

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || name.Contains('\0', StringComparison.Ordinal)
            || name.Contains("..", StringComparison.Ordinal)
            || name.Contains('/') || name.Contains('\\'))
        {
            return FileSecurityResult.Fail("FILE_NAME_INVALID", "نام فایل شامل کاراکترهای غیرمجاز است.");
        }

        if (!string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal))
        {
            return FileSecurityResult.Fail("FILE_NAME_INVALID", "نام فایل معتبر نیست.");
        }

        // Block double/multiple extensions and any blocked extension appearing in any segment.
        var segments = name.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length > 2)
        {
            return FileSecurityResult.Fail("FILE_DOUBLE_EXTENSION", "پسوندهای چندگانه مجاز نیستند.");
        }

        foreach (var segment in segments.Skip(1))
        {
            if (opts.BlockedExtensions.Contains(segment))
            {
                return FileSecurityResult.Fail("FILE_EXTENSION_BLOCKED", "پسوند فایل مجاز نیست.");
            }
        }

        if (name.EndsWith('.') || name.EndsWith(' '))
        {
            return FileSecurityResult.Fail("FILE_NAME_INVALID", "نام فایل معتبر نیست.");
        }

        return FileSecurityResult.Ok();
    }

    private static string? DetectContentType(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 5
            && header[0] == (byte)'%' && header[1] == (byte)'P'
            && header[2] == (byte)'D' && header[3] == (byte)'F' && header[4] == (byte)'-')
        {
            return "application/pdf";
        }

        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (header.Length >= 8
            && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
            && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
        {
            return "image/png";
        }

        return null;
    }

    private static FileSecurityResult ScanDangerousContent(byte[] data, string extension)
    {
        // Executable / script magic numbers.
        if (data.Length >= 2 && data[0] == (byte)'M' && data[1] == (byte)'Z')
        {
            return FileSecurityResult.Fail("FILE_EXECUTABLE_DETECTED", "فایل اجرایی تشخیص داده شد.");
        }

        if (data.Length >= 4 && data[0] == 0x7F && data[1] == (byte)'E' && data[2] == (byte)'L' && data[3] == (byte)'F')
        {
            return FileSecurityResult.Fail("FILE_EXECUTABLE_DETECTED", "فایل اجرایی تشخیص داده شد.");
        }

        if (data.Length >= 2 && data[0] == (byte)'#' && data[1] == (byte)'!')
        {
            return FileSecurityResult.Fail("FILE_SCRIPT_DETECTED", "اسکریپت تشخیص داده شد.");
        }

        // Decode as latin-1 for byte-safe scanning.
        var text = Encoding.Latin1.GetString(data);
        var lower = text.ToLowerInvariant();

        foreach (var token in DangerousTokens)
        {
            if (lower.Contains(token, StringComparison.Ordinal))
            {
                return FileSecurityResult.Fail("FILE_SCRIPT_DETECTED", "محتوای خطرناک (اسکریپت) تشخیص داده شد.");
            }
        }

        if (string.Equals(extension, "pdf", StringComparison.Ordinal))
        {
            foreach (var token in DangerousPdfTokens)
            {
                if (lower.Contains(token, StringComparison.Ordinal))
                {
                    return FileSecurityResult.Fail("FILE_ACTIVE_CONTENT", "فایل PDF حاوی محتوای فعال (JavaScript/Launch) است.");
                }
            }
        }

        // Polyglot check: image/pdf payloads containing HTML/script markers already covered above.
        return FileSecurityResult.Ok();
    }

    private static async Task<(bool Succeeded, long Length)> CopyWithLimitAsync(
        Stream source,
        Stream destination,
        long limit,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long total = 0;
        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return (total > 0, total);
            }

            total += read;
            if (total > limit)
            {
                return (false, total);
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
    }

    private static void LogQuarantined(ILogger logger, string fileName) =>
        LoggerMessage.Define<string>(
            LogLevel.Warning,
            new EventId(5090, "FileQuarantined"),
            "File {FileName} quarantined by security guard.")(
            logger, fileName, null);

    private static void LogScannerError(ILogger logger, Exception exception) =>
        LoggerMessage.Define(
            LogLevel.Error,
            new EventId(5091, "FileScannerError"),
            "File malware scanner failed.")(
            logger, exception);
}
