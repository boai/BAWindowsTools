using BAWindowsTools.App.Icons;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.App.ViewModels;

public enum FileCategory
{
    Image,
    Document,
    Video,
    Audio,
    Other
}

public static class FileCategoryClassifier
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".tga", ".hdr", ".webp",
        ".heic", ".heif", ".avif", ".tif", ".tiff", ".svg"
    };

    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
        ".odt", ".ods", ".odp", ".rtf", ".txt", ".md", ".markdown",
        ".csv", ".tsv", ".json", ".xml", ".html", ".htm", ".epub"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm",
        ".m4v", ".mpg", ".mpeg", ".ts", ".3gp"
    };

    private static readonly HashSet<string> AudioExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".flac", ".wav", ".aac", ".ogg", ".m4a", ".wma",
        ".opus", ".ape", ".alac"
    };

    public static FileCategory Classify(string path, FileDuplicateKind kind)
    {
        if (kind == FileDuplicateKind.SimilarImage)
        {
            return FileCategory.Image;
        }

        var extension = System.IO.Path.GetExtension(path);
        if (ImageExtensions.Contains(extension))
        {
            return FileCategory.Image;
        }

        if (DocumentExtensions.Contains(extension))
        {
            return FileCategory.Document;
        }

        if (VideoExtensions.Contains(extension))
        {
            return FileCategory.Video;
        }

        if (AudioExtensions.Contains(extension))
        {
            return FileCategory.Audio;
        }

        return FileCategory.Other;
    }

    public static string GetName(FileCategory category)
    {
        return category switch
        {
            FileCategory.Image => "图片",
            FileCategory.Document => "文档",
            FileCategory.Video => "视频",
            FileCategory.Audio => "音乐",
            _ => "其他"
        };
    }

    public static AppIcon GetIcon(FileCategory? category)
    {
        return category switch
        {
            FileCategory.Image => AppIcon.Image,
            FileCategory.Document => AppIcon.Document,
            FileCategory.Video => AppIcon.Film,
            FileCategory.Audio => AppIcon.Music,
            FileCategory.Other => AppIcon.Grid,
            _ => AppIcon.Grid
        };
    }
}
