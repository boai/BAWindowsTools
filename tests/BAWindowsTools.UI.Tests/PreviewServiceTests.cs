using System.IO.Compression;
using System.Text;

using BAWindowsTools.App.Services;

namespace BAWindowsTools.UI.Tests;

public sealed class PreviewServiceTests
{
    private const string OnePixelPng =
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAFgwJ/lQn5WQAAAABJRU5ErkJggg==";

    [Fact]
    public async Task Loads_image_thumbnail()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "pixel.png");
            await File.WriteAllBytesAsync(path, Convert.FromBase64String(OnePixelPng));
            var service = new PreviewService();

            var preview = await service.LoadAsync(path);

            Assert.Equal(FilePreviewKind.Image, preview.Kind);
            Assert.True(preview.HasImage);
            Assert.Equal(1, preview.Width);
            Assert.Equal(1, preview.Height);
            Assert.NotNull(preview.BgraPixels);
            Assert.Equal(4, preview.BgraPixels!.Length);
            Assert.True(preview.BgraPixels[3] > 0);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Loads_text_document_snippet()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "notes.md");
            await File.WriteAllTextAsync(path, "# 标题\n\n这是一段预览文本。", Encoding.UTF8);
            var service = new PreviewService();

            var preview = await service.LoadAsync(path);

            Assert.Equal(FilePreviewKind.TextDocument, preview.Kind);
            Assert.False(preview.HasImage);
            Assert.Contains("这是一段预览文本", preview.TextSnippet, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Loads_docx_text_snippet()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "contract.docx");
            await using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("word/document.xml");
                await using var stream = entry.Open();
                const string xml = """
                    <?xml version="1.0" encoding="utf-8"?>
                    <w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">
                      <w:body><w:p><w:r><w:t>合同草稿</w:t></w:r></w:p></w:body>
                    </w:document>
                    """;
                await stream.WriteAsync(Encoding.UTF8.GetBytes(xml));
            }

            var service = new PreviewService();
            var preview = await service.LoadAsync(path);

            Assert.Equal(FilePreviewKind.TextDocument, preview.Kind);
            Assert.Contains("合同草稿", preview.TextSnippet, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Corrupt_image_falls_back_to_document_placeholder()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "broken.png");
            await File.WriteAllTextAsync(path, "not an image", Encoding.UTF8);
            var service = new PreviewService();

            var preview = await service.LoadAsync(path);

            Assert.Equal(FilePreviewKind.Document, preview.Kind);
            Assert.False(preview.HasImage);
            Assert.Equal("PNG", preview.Extension);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Unknown_binary_returns_document_placeholder()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "archive.zip");
            await File.WriteAllBytesAsync(path, [0x50, 0x4B, 0x03, 0x04]);
            var service = new PreviewService();

            var preview = await service.LoadAsync(path);

            Assert.Equal(FilePreviewKind.Document, preview.Kind);
            Assert.False(preview.HasImage);
            Assert.Null(preview.TextSnippet);
            Assert.Equal("ZIP", preview.Extension);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Loads_xlsx_shared_strings_snippet()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "orders.xlsx");
            await WriteZipEntryAsync(
                path,
                "xl/sharedStrings.xml",
                """
                <?xml version="1.0" encoding="utf-8"?>
                <sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
                  <si><t>订单数据</t></si>
                </sst>
                """);
            var service = new PreviewService();

            var preview = await service.LoadAsync(path);

            Assert.Equal(FilePreviewKind.TextDocument, preview.Kind);
            Assert.Contains("订单数据", preview.TextSnippet, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Loads_pptx_first_slide_snippet()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "report.pptx");
            await WriteZipEntryAsync(
                path,
                "ppt/slides/slide1.xml",
                """
                <?xml version="1.0" encoding="utf-8"?>
                <p:sld xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"
                       xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">
                  <p:cSld><p:spTree><p:sp><p:txBody><a:p><a:r><a:t>季度汇报</a:t></a:r></a:p></p:txBody></p:sp></p:spTree></p:cSld>
                </p:sld>
                """);
            var service = new PreviewService();

            var preview = await service.LoadAsync(path);

            Assert.Equal(FilePreviewKind.TextDocument, preview.Kind);
            Assert.Contains("季度汇报", preview.TextSnippet, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Pdf_returns_document_placeholder()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "guide.pdf");
            await File.WriteAllBytesAsync(path, Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n"));
            var service = new PreviewService();

            var preview = await service.LoadAsync(path);

            Assert.Equal(FilePreviewKind.Document, preview.Kind);
            Assert.Equal("PDF", preview.Extension);
            Assert.Null(preview.TextSnippet);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Rejects_oversized_office_entry()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "huge.docx");
            await using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("word/document.xml", CompressionLevel.NoCompression);
                await using var stream = entry.Open();
                var payload = new byte[(2 * 1024 * 1024) + 1];
                Array.Fill(payload, (byte)'a');
                await stream.WriteAsync(payload);
            }

            var service = new PreviewService();
            var preview = await service.LoadAsync(path);

            Assert.Equal(FilePreviewKind.TextDocument, preview.Kind);
            Assert.Null(preview.TextSnippet);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Cancellation_is_propagated()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "notes.txt");
            await File.WriteAllTextAsync(path, "cancel me", Encoding.UTF8);
            var service = new PreviewService();
            using var cancellationSource = new CancellationTokenSource();
            await cancellationSource.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => service.LoadAsync(path, cancellationSource.Token));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task WriteZipEntryAsync(string path, string entryName, string content)
    {
        await using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        var entry = archive.CreateEntry(entryName);
        await using var stream = entry.Open();
        await stream.WriteAsync(Encoding.UTF8.GetBytes(content));
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            "bawt-preview-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}
