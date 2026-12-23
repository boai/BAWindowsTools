using Avalonia.Media;

namespace BAWindowsTools.App.Icons;

public enum AppIcon
{
    Spark,
    Shield,
    Files,
    Pie,
    Info,
    Scan,
    FolderOpen,
    Trash,
    Refresh,
    Apply,
    Undo,
    ArrowUp,
    Image,
    Document,
    Film,
    Music,
    Grid,
    Check,
    ChevronDown,
    Close,
    Archive
}

/// <summary>
/// 24×24 线性图标目录。几何图形在首次渲染时创建，避免 ViewModel 构造依赖 Avalonia 渲染后端。
/// </summary>
public static class AppIcons
{
    private static readonly Dictionary<AppIcon, Lazy<Geometry>> Geometries = new()
    {
        [AppIcon.Spark] = Create(
            "M12 3 L13.7 7.8 L18.5 9.5 L13.7 11.2 L12 16 L10.3 11.2 L5.5 9.5 L10.3 7.8 Z " +
            "M18.2 15 L18.9 17 L20.9 17.7 L18.9 18.4 L18.2 20.4 L17.5 18.4 L15.5 17.7 L17.5 17 Z"),
        [AppIcon.Shield] = Create(
            "M12 3 L19 6 L19 11 C19 15.4 16.1 18.4 12 20 C7.9 18.4 5 15.4 5 11 L5 6 Z " +
            "M9 12 L11 14 L15 10"),
        [AppIcon.Files] = Create(
            "M9 3.5 H17 A1.5 1.5 0 0 1 18.5 5 V16 A1.5 1.5 0 0 1 17 17.5 H9 A1.5 1.5 0 0 1 7.5 16 V5 A1.5 1.5 0 0 1 9 3.5 Z " +
            "M5 7.5 V17.5 A2 2 0 0 0 7 19.5 H16"),
        [AppIcon.Pie] = Create(
            "M12 3 A9 9 0 1 0 21 12 A9 9 0 1 0 12 3 Z " +
            "M12 12 V3 M12 12 H21"),
        [AppIcon.Info] = Create(
            "M12 3 A9 9 0 1 0 21 12 A9 9 0 1 0 12 3 Z " +
            "M12 11 V16 M12 7.8 V8"),
        [AppIcon.Scan] = Create(
            "M4 8 V5 A1 1 0 0 1 5 4 H8 " +
            "M16 4 H19 A1 1 0 0 1 20 5 V8 " +
            "M20 16 V19 A1 1 0 0 1 19 20 H16 " +
            "M8 20 H5 A1 1 0 0 1 4 19 V16 " +
            "M12 9 A3 3 0 1 0 15 12 A3 3 0 1 0 12 9 Z"),
        [AppIcon.FolderOpen] = Create(
            "M3.5 18.5 L5.7 10.5 A1.5 1.5 0 0 1 7.2 9.4 H19.6 A1 1 0 0 1 20.6 10.7 L18.5 18.5 A1.5 1.5 0 0 1 17 19.6 H3.5 Z " +
            "M3.5 18.5 V7.5 A2 2 0 0 1 5.5 5.5 H9.5 L11.5 7.5 H17 A2 2 0 0 1 19 9.5 V10"),
        [AppIcon.Trash] = Create(
            "M4.5 7 H19.5 M10 11 V17 M14 11 V17 " +
            "M6.5 7 L7.5 20 H16.5 L17.5 7 " +
            "M9 7 V4.5 H15 V7"),
        [AppIcon.Refresh] = Create(
            "M20 11 A8 8 0 1 0 17.7 17.3 " +
            "M20 5 V11 H14"),
        [AppIcon.Apply] = Create(
            "M12 3 A9 9 0 1 0 21 12 A9 9 0 1 0 12 3 Z " +
            "M8 12.5 L10.6 15.1 L16.5 9"),
        [AppIcon.Undo] = Create(
            "M9 14 L4 9 L9 4 " +
            "M4 9 H13 A7 7 0 0 1 20 16 V19"),
        [AppIcon.ArrowUp] = Create(
            "M12 19 V5 M6.5 10.5 L12 5 L17.5 10.5"),
        [AppIcon.Image] = Create(
            "M4.5 5 H19.5 A1.5 1.5 0 0 1 21 6.5 V17.5 A1.5 1.5 0 0 1 19.5 19 H4.5 A1.5 1.5 0 0 1 3 17.5 V6.5 A1.5 1.5 0 0 1 4.5 5 Z " +
            "M8.5 10.8 A1.3 1.3 0 1 0 7.2 9.5 A1.3 1.3 0 0 0 8.5 10.8 Z " +
            "M4 17 L9 12 L13 16 L16 13 L20 17"),
        [AppIcon.Document] = Create(
            "M14 3.5 H7.5 A1.5 1.5 0 0 0 6 5 V20 A1.5 1.5 0 0 0 7.5 21.5 H16.5 A1.5 1.5 0 0 0 18 20 V7.5 Z " +
            "M14 3.5 V7.5 H18 " +
            "M9 12 H15 M9 15.5 H15"),
        [AppIcon.Film] = Create(
            "M5 5 H19 A1 1 0 0 1 20 6 V18 A1 1 0 0 1 19 19 H5 A1 1 0 0 1 4 18 V6 A1 1 0 0 1 5 5 Z " +
            "M7.5 5 V19 M16.5 5 V19 " +
            "M4 9.5 H7.5 M4 14.5 H7.5 M16.5 9.5 H20 M16.5 14.5 H20"),
        [AppIcon.Music] = Create(
            "M9 18 V6 L19 4 V16 " +
            "M9 18 A2.5 2.5 0 1 1 4 18 A2.5 2.5 0 0 1 9 18 Z " +
            "M19 16 A2.5 2.5 0 1 1 14 16 A2.5 2.5 0 0 1 19 16 Z"),
        [AppIcon.Grid] = Create(
            "M4 4 H10.5 V10.5 H4 Z M13.5 4 H20 V10.5 H13.5 Z " +
            "M4 13.5 H10.5 V20 H4 Z M13.5 13.5 H20 V20 H13.5 Z"),
        [AppIcon.Check] = Create("M5 12.5 L9.2 16.5 L19 7"),
        [AppIcon.ChevronDown] = Create("M7 10 L12 15 L17 10"),
        [AppIcon.Close] = Create("M6 6 L18 18 M18 6 L6 18"),
        [AppIcon.Archive] = Create(
            "M4 7.5 A1.5 1.5 0 0 1 5.5 6 H18.5 A1.5 1.5 0 0 1 20 7.5 V9.5 A1 1 0 0 1 19 10.5 H5 A1 1 0 0 1 4 9.5 Z " +
            "M5.5 10.5 V18 A1.5 1.5 0 0 0 7 19.5 H17 A1.5 1.5 0 0 0 18.5 18 V10.5 " +
            "M9.5 14 H14.5")
    };

    public static Geometry Spark => Get(AppIcon.Spark);

    public static Geometry Shield => Get(AppIcon.Shield);

    public static Geometry Files => Get(AppIcon.Files);

    public static Geometry Pie => Get(AppIcon.Pie);

    public static Geometry Info => Get(AppIcon.Info);

    public static Geometry Scan => Get(AppIcon.Scan);

    public static Geometry FolderOpen => Get(AppIcon.FolderOpen);

    public static Geometry Trash => Get(AppIcon.Trash);

    public static Geometry Refresh => Get(AppIcon.Refresh);

    public static Geometry Apply => Get(AppIcon.Apply);

    public static Geometry Undo => Get(AppIcon.Undo);

    public static Geometry ArrowUp => Get(AppIcon.ArrowUp);

    public static Geometry Image => Get(AppIcon.Image);

    public static Geometry Document => Get(AppIcon.Document);

    public static Geometry Film => Get(AppIcon.Film);

    public static Geometry Music => Get(AppIcon.Music);

    public static Geometry Grid => Get(AppIcon.Grid);

    public static Geometry Check => Get(AppIcon.Check);

    public static Geometry ChevronDown => Get(AppIcon.ChevronDown);

    public static Geometry Close => Get(AppIcon.Close);

    public static Geometry Archive => Get(AppIcon.Archive);

    public static Geometry Get(AppIcon icon) => Geometries[icon].Value;

    private static Lazy<Geometry> Create(string data) => new(() => Geometry.Parse(data));
}
