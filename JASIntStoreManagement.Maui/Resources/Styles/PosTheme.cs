using Microsoft.Maui.Platform.Skia;
using SkiaSharp;

namespace JASIntStoreManagement.Maui.Resources.Styles;

public static class PosColors
{
    private const string ThemePrefKey = "jas_pos_dark_theme";

    public static bool IsDark { get; private set; } = Preferences.Default.Get(ThemePrefKey, false);

    public static event Action? ThemeChanged;

    public static void ToggleTheme()
    {
        IsDark = !IsDark;
        Preferences.Default.Set(ThemePrefKey, IsDark);
        if (MauiControls.Application.Current is { } app)
        {
            app.UserAppTheme = IsDark ? AppTheme.Dark : AppTheme.Light;
        }
        ThemeChanged?.Invoke();
    }

    public static void SetDark(bool dark)
    {
        if (IsDark == dark) return;
        IsDark = dark;
        Preferences.Default.Set(ThemePrefKey, IsDark);
        if (MauiControls.Application.Current is { } app)
        {
            app.UserAppTheme = IsDark ? AppTheme.Dark : AppTheme.Light;
        }
        ThemeChanged?.Invoke();
    }

    public static Color Background => Color.FromArgb(IsDark ? "#0B1120" : "#F8FAFC");
    public static Color Surface => Color.FromArgb(IsDark ? "#111827" : "#FFFFFF");
    public static Color SurfaceMuted => Color.FromArgb(IsDark ? "#1E293B" : "#F1F5F9");
    public static Color SurfaceHover => Color.FromArgb(IsDark ? "#334155" : "#E2E8F0");
    public static Color Border => Color.FromArgb(IsDark ? "#1F2937" : "#E2E8F0");
    public static Color BorderStrong => Color.FromArgb(IsDark ? "#334155" : "#CBD5E1");

    public static Color TextPrimary => Color.FromArgb(IsDark ? "#F8FAFC" : "#0F172A");
    public static Color TextSecondary => Color.FromArgb(IsDark ? "#CBD5E1" : "#475569");
    public static Color TextMuted => Color.FromArgb(IsDark ? "#94A3B8" : "#64748B");

    public static Color Primary => Color.FromArgb(IsDark ? "#6366F1" : "#4F46E5");
    public static Color PrimaryDark => Color.FromArgb("#4338CA");
    public static Color PrimarySoft => Color.FromArgb(IsDark ? "#1E1B4B" : "#EEF2FF");
    public static Color PrimaryBorder => Color.FromArgb(IsDark ? "#4338CA" : "#C7D2FE");

    public static Color Success => Color.FromArgb("#059669");
    public static Color SuccessSoft => Color.FromArgb(IsDark ? "#064E3B" : "#ECFDF5");
    public static Color SuccessText => Color.FromArgb(IsDark ? "#6EE7B7" : "#065F46");
    public static Color SuccessBorder => Color.FromArgb(IsDark ? "#047857" : "#A7F3D0");

    public static Color Warning => Color.FromArgb("#D97706");
    public static Color WarningSoft => Color.FromArgb(IsDark ? "#451A03" : "#FFFBEB");
    public static Color WarningText => Color.FromArgb(IsDark ? "#FCD34D" : "#92400E");
    public static Color WarningBorder => Color.FromArgb(IsDark ? "#B45309" : "#FDE68A");

    public static Color Danger => Color.FromArgb("#DC2626");
    public static Color DangerSoft => Color.FromArgb(IsDark ? "#450A0A" : "#FEF2F2");
    public static Color DangerText => Color.FromArgb(IsDark ? "#FCA5A5" : "#991B1B");
    public static Color DangerBorder => Color.FromArgb(IsDark ? "#B91C1C" : "#FECACA");

    public static Color Info => Color.FromArgb("#2563EB");
    public static Color InfoSoft => Color.FromArgb(IsDark ? "#172554" : "#EFF6FF");
    public static Color InfoText => Color.FromArgb(IsDark ? "#93C5FD" : "#1E40AF");

    public static Color DarkNav => Color.FromArgb("#090D16");
    public static Color DarkNavActive => Color.FromArgb("#1E293B");
}

public static class PosSkiaTheme
{
    public static void Apply()
    {
        var light = SkiaTheme.Light with
        {
            Background = SKColor.Parse("#F8FAFC"),
            Surface = SKColor.Parse("#FFFFFF"),
            SurfaceVariant = SKColor.Parse("#F1F5F9"),
            OnSurface = SKColor.Parse("#0F172A"),
            OnSurfaceMuted = SKColor.Parse("#64748B"),
            Outline = SKColor.Parse("#E2E8F0"),
            Primary = SKColor.Parse("#4F46E5"),
            OnPrimary = SKColors.White,
            PrimaryContainer = SKColor.Parse("#EEF2FF"),
            Error = SKColor.Parse("#DC2626"),
            Scrim = new SKColor(15, 23, 42, 130),
            CornerRadius = 10f
        };

        var dark = SkiaTheme.Dark with
        {
            Background = SKColor.Parse("#0B1120"),
            Surface = SKColor.Parse("#111827"),
            SurfaceVariant = SKColor.Parse("#1E293B"),
            OnSurface = SKColor.Parse("#F8FAFC"),
            OnSurfaceMuted = SKColor.Parse("#94A3B8"),
            Outline = SKColor.Parse("#1F2937"),
            Primary = SKColor.Parse("#6366F1"),
            OnPrimary = SKColors.White,
            PrimaryContainer = SKColor.Parse("#1E1B4B"),
            Error = SKColor.Parse("#DC2626"),
            Scrim = new SKColor(2, 6, 23, 165),
            CornerRadius = 10f
        };

        SkiaTheme.Use(light, dark);
    }
}

public sealed class PosTheme : Theme
{
    protected override void OnApply()
    {
        PageStyles.Default = _ => _
            .Padding(0)
            .BackgroundColor(PosColors.Background);

        LabelStyles.Default = _ => _
            .TextColor(PosColors.TextPrimary)
            .FontSize(14);

        EntryStyles.Default = _ => _
            .TextColor(PosColors.TextPrimary)
            .PlaceholderColor(PosColors.TextMuted)
            .BackgroundColor(Colors.Transparent)
            .FontSize(14)
            .MinimumHeightRequest(40);

        ButtonStyles.Default = _ => _
            .BackgroundColor(PosColors.Primary)
            .TextColor(Colors.White)
            .FontAttributes(FontAttributes.Bold)
            .FontSize(14)
            .CornerRadius(10)
            .Padding(16, 10)
            .MinimumHeightRequest(42);

        ActivityIndicatorStyles.Default = _ => _
            .Color(PosColors.Primary);
    }
}
