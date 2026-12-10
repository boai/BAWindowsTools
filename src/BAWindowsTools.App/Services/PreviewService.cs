using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

using StbImageSharp;

namespace BAWindowsTools.App.Services;

public enum FilePreviewKind
{
    Image,
    TextDocument,
    Document
}

public sealed record FilePreview(
    FilePreviewKind Kind,
    string Extension,
    int Width,
    int Height,
    byte[]? BgraPixels,
    string? TextSnippet)
{
    public bool HasImage => BgraPixels is not null && Width > 0 && Height > 0;
}

public interface IPreviewService
{
    Task<FilePreview> LoadAsync(string path, CancellationToken cancellationToken = default);
}

/// <summary>
/// 生成图片缩略图，并为文本 / Office 文档提取一段可展示的预览文本。
/// 只读文件，不执行任何文件内容。
/// </summary>
public sealed class PreviewService : IPreviewService
{
    private const int MaxImageBytes = 30 * 1024 * 1024;
    private const long MaxImagePixels = 24_000_000;
    private const int MaxTextBytes = 64 * 1024;
    private const int MaxOfficeXmlBytes = 2 * 1024 * 1024;
    private const int MaxPreviewWidth = 480;
    private const int MaxPreviewHeight = 360;
    private const int MaxSnippetLength = 600;

    private readonly SemaphoreSlim _decodeGate = new(2);

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tga", ".hdr"
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".markdown", ".csv", ".tsv", ".json", ".xml", ".log",
        ".ini", ".yml", ".yaml", ".html", ".htm", ".css", ".js", ".ts", ".cs",
        ".py", ".java", ".go", ".rs", ".sh", ".bat", ".ps1", ".sql"
    };

    private static readonly HashSet<string> OfficeExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".docx", ".xlsx", ".pptx"
    };

    public async Task<FilePreview> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await _decodeGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            return await Task.Run(() => LoadCore(path, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _decodeGate.Release();
        }
    }

    private static FilePreview LoadCore(string path, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        var displayExtension = extension.TrimStart('.').ToUpperInvariant();

        if (!File.Exists(path))
        {
            return new FilePreview(FilePreviewKind.Document, displayExtension, 0, 0, null, null);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (ImageExtensions.Contains(extension))
        {
            try
            {
                return LoadImage(path, displayExtension, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                return new FilePreview(FilePreviewKind.Document, displayExtension, 0, 0, null, null);
            }
        }

        if (TextExtensions.Contains(extension))
        {
            return new FilePreview(
                FilePreviewKind.TextDocument,
                displayExtension,
                0,
                0,
                null,
                ReadTextSnippet(path, cancellationToken));
        }

        if (OfficeExtensions.Contains(extension))
        {
            return new FilePreview(
                FilePreviewKind.TextDocument,
                displayExtension,
                0,
                0,
                null,
                ReadOfficeSnippet(path, extension, cancellationToken));
        }

        return new FilePreview(FilePreviewKind.Document, displayExtension, 0, 0, null, null);
    }

    private static FilePreview LoadImage(
        string path,
        string extension,
        CancellationToken cancellationToken)
    {
        var fileInfo = new FileInfo(path);
        if (fileInfo.Length <= 0 || fileInfo.Length > MaxImageBytes)
        {
            return new FilePreview(FilePreviewKind.Document, extension, 0, 0, null, null);
        }

        using (var infoStream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete))
        {
            var imageInfo = ImageInfo.FromStream(infoStream);
            if (imageInfo is null ||
                (long)imageInfo.Value.Width * imageInfo.Value.Height > MaxImagePixels)
            {
                return new FilePreview(FilePreviewKind.Document, extension, 0, 0, null, null);
            }
        }

        using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        if (image is null || image.Width <= 0 || image.Height <= 0 || image.Data is null)
        {
            return new FilePreview(FilePreviewKind.Document, extension, 0, 0, null, null);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var scale = Math.Min(
            1d,
            Math.Min(
                (double)MaxPreviewWidth / image.Width,
                (double)MaxPreviewHeight / image.Height));
        var width = Math.Max(1, (int)Math.Round(image.Width * scale));
        var height = Math.Max(1, (int)Math.Round(image.Height * scale));
        var pixels = new byte[width * height * 4];

        for (var y = 0; y < height; y++)
        {
            var sourceY = Math.Min(image.Height - 1, y * image.Height / height);
            for (var x = 0; x < width; x++)
            {
                var sourceX = Math.Min(image.Width - 1, x * image.Width / width);
                var sourceIndex = (sourceY * image.Width + sourceX) * 4;
                var targetIndex = (y * width + x) * 4;

                pixels[targetIndex] = image.Data[sourceIndex + 2];
                pixels[targetIndex + 1] = image.Data[sourceIndex + 1];
                pixels[targetIndex + 2] = image.Data[sourceIndex];
                pixels[targetIndex + 3] = image.Data[sourceIndex + 3];
            }
        }

        return new FilePreview(FilePreviewKind.Image, extension, width, height, pixels, null);
    }

    private static string? ReadTextSnippet(string path, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(
                stream,
                Encoding.UTF8,
                detectEncodingFromByteOrderMarks: true,
                bufferSize: 4096,
                leaveOpen: false);

            var buffer = new char[MaxTextBytes];
            var read = reader.ReadBlock(buffer, 0, buffer.Length);
            cancellationToken.ThrowIfCancellationRequested();

            return NormalizeSnippet(new string(buffer, 0, read));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? ReadOfficeSnippet(
        string path,
        string extension,
        CancellationToken cancellationToken)
    {
        try
        {
            using var archive = ZipFile.OpenRead(path);
            var entryName = extension switch
            {
                ".docx" => "word/document.xml",
                ".xlsx" => "xl/sharedStrings.xml",
                ".pptx" => "ppt/slides/slide1.xml",
                _ => null
            };

            if (entryName is null)
            {
                return null;
            }

            var entry = archive.GetEntry(entryName);
            if (entry is null ||
                entry.Length <= 0 ||
                entry.Length > MaxOfficeXmlBytes ||
                entry.CompressedLength > MaxOfficeXmlBytes)
            {
                return null;
            }

            using var stream = entry.Open();
            var buffer = new byte[MaxOfficeXmlBytes];
            var totalRead = 0;
            int read;
            while (totalRead < buffer.Length &&
                   (read = stream.Read(buffer, totalRead, buffer.Length - totalRead)) > 0)
            {
                totalRead += read;
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (totalRead == 0)
            {
                return null;
            }

            var xml = Encoding.UTF8.GetString(buffer, 0, totalRead).TrimStart('\uFEFF');

            var document = XDocument.Parse(xml, LoadOptions.None);
            var text = string.Join(
                " ",
                document
                    .Descendants()
                    .Where(element => element.Name.LocalName == "t")
                    .Select(element => element.Value)
                    .Where(value => !string.IsNullOrWhiteSpace(value)));

            return NormalizeSnippet(text);
        }
        catch (Exception exception) when (
            exception is IOException or InvalidDataException or System.Xml.XmlException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string? NormalizeSnippet(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var builder = new StringBuilder(Math.Min(text.Length, MaxSnippetLength));
        var previousWasWhitespace = false;

        foreach (var character in text)
        {
            if (character == '\0' || (char.IsControl(character) && character is not '\n' and not '\r' and not '\t'))
            {
                continue;
            }

            var isWhitespace = char.IsWhiteSpace(character);
            if (isWhitespace && previousWasWhitespace)
            {
                continue;
            }

            builder.Append(isWhitespace ? ' ' : character);
            previousWasWhitespace = isWhitespace;

            if (builder.Length >= MaxSnippetLength)
            {
                break;
            }
        }

        var snippet = builder.ToString().Trim();
        return snippet.Length == 0 ? null : snippet;
    }
}
