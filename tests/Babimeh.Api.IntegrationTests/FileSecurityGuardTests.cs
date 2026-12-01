using Babimeh.Application.Files;
using Babimeh.Infrastructure.DiscountTransfers;
using Babimeh.Infrastructure.Files;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Babimeh.Api.IntegrationTests;

public sealed class FileSecurityGuardTests
{
    private static readonly byte[] PdfMagic = "%PDF-1.4\n".Select(c => (byte)c).ToArray();
    private static readonly byte[] JpegMagic = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
    private static readonly byte[] PngMagic = new byte[]
    {
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D,
    };

    private static FileSecurityGuard CreateGuard() =>
        new FileSecurityGuard(
            Options.Create(new FileSecurityOptions()),
            new IFileMalwareScanner[] { new MockDiscountDocumentScanner() },
            NullLogger<FileSecurityGuard>.Instance);

    [Fact]
    public async Task AllowsValidPdf()
    {
        var guard = CreateGuard();
        await using var stream = new MemoryStream(PdfMagic);
        var result = await guard.ValidateAsync("doc.pdf", "application/pdf", PdfMagic.Length, stream);
        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task AllowsValidJpeg()
    {
        var guard = CreateGuard();
        await using var stream = new MemoryStream(JpegMagic);
        var result = await guard.ValidateAsync("photo.jpg", "image/jpeg", JpegMagic.Length, stream);
        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task AllowsValidPng()
    {
        var guard = CreateGuard();
        await using var stream = new MemoryStream(PngMagic);
        var result = await guard.ValidateAsync("image.png", "image/png", PngMagic.Length, stream);
        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task RejectsBlockedExtension()
    {
        var guard = CreateGuard();
        await using var stream = new MemoryStream(PdfMagic);
        var result = await guard.ValidateAsync("evil.exe", "application/pdf", PdfMagic.Length, stream);
        Assert.False(result.Succeeded);
        Assert.Equal("FILE_EXTENSION_BLOCKED", result.ErrorCode);
    }

    [Fact]
    public async Task RejectsDoubleExtension()
    {
        var guard = CreateGuard();
        await using var stream = new MemoryStream(PdfMagic);
        var result = await guard.ValidateAsync("doc.pdf.exe", "application/pdf", PdfMagic.Length, stream);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task RejectsPathTraversal()
    {
        var guard = CreateGuard();
        await using var stream = new MemoryStream(PdfMagic);
        var result = await guard.ValidateAsync("../etc/passwd", "application/pdf", PdfMagic.Length, stream);
        Assert.False(result.Succeeded);
        Assert.Equal("FILE_NAME_INVALID", result.ErrorCode);
    }

    [Fact]
    public async Task RejectsContentMismatch()
    {
        var guard = CreateGuard();
        await using var stream = new MemoryStream(JpegMagic);
        var result = await guard.ValidateAsync("doc.pdf", "application/pdf", JpegMagic.Length, stream);
        Assert.False(result.Succeeded);
        Assert.Equal("FILE_CONTENT_MISMATCH", result.ErrorCode);
    }

    [Fact]
    public async Task RejectsEmbeddedScript()
    {
        var guard = CreateGuard();
        var data = PdfMagic.Concat(System.Text.Encoding.ASCII.GetBytes("<script>alert(1)</script>")).ToArray();
        await using var stream = new MemoryStream(data);
        var result = await guard.ValidateAsync("doc.pdf", "application/pdf", data.Length, stream);
        Assert.False(result.Succeeded);
        Assert.Equal("FILE_SCRIPT_DETECTED", result.ErrorCode);
    }

    [Fact]
    public async Task RejectsPdfActiveContent()
    {
        var guard = CreateGuard();
        var data = PdfMagic.Concat(System.Text.Encoding.ASCII.GetBytes("/JavaScript (alert)")).ToArray();
        await using var stream = new MemoryStream(data);
        var result = await guard.ValidateAsync("doc.pdf", "application/pdf", data.Length, stream);
        Assert.False(result.Succeeded);
        Assert.Equal("FILE_ACTIVE_CONTENT", result.ErrorCode);
    }

    [Fact]
    public async Task RejectsExecutableMagic()
    {
        var guard = CreateGuard();
        var data = new byte[] { (byte)'M', (byte)'Z', 0x00, 0x00 };
        await using var stream = new MemoryStream(data);
        var result = await guard.ValidateAsync("doc.pdf", "application/pdf", data.Length, stream);
        // magic mismatch first
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task RejectsMalwareSignature()
    {
        var guard = CreateGuard();
        var data = PdfMagic.Concat(System.Text.Encoding.ASCII.GetBytes("EICAR-STANDARD-ANTIVIRUS-TEST-FILE")).ToArray();
        await using var stream = new MemoryStream(data);
        var result = await guard.ValidateAsync("doc.pdf", "application/pdf", data.Length, stream);
        Assert.False(result.Succeeded);
        Assert.Equal("FILE_MALWARE_DETECTED", result.ErrorCode);
    }

    [Fact]
    public async Task RejectsOversized()
    {
        var opts = new FileSecurityOptions { MaxBytes = 4 };
        var guard = new FileSecurityGuard(
            Options.Create(opts),
            new IFileMalwareScanner[] { new MockDiscountDocumentScanner() },
            NullLogger<FileSecurityGuard>.Instance);
        await using var stream = new MemoryStream(PdfMagic);
        var result = await guard.ValidateAsync("doc.pdf", "application/pdf", PdfMagic.Length, stream);
        Assert.False(result.Succeeded);
        Assert.Equal("FILE_TOO_LARGE", result.ErrorCode);
    }
}
