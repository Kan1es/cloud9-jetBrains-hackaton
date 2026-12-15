using MudBlazor;

namespace Cloud9.Components.Layout;

internal static class StratIqTheme
{
    private const string MidnightBackground = "#080F1C";
    private const string MidnightSurface = "#111E30";
    private const string MidnightText = "#E0F2FE";
    private const string MidnightInteractive = "#7DD3FC";
    private const string MidnightBorder = "#293B52";
    private const string CloudSurface = "#FFFFFF";
    private const string CloudText = "#111E30";
    private const string CloudInteractive = "#00557D";
    private const string CloudBorder = "#CFDCE8";

    internal static MudTheme Instance { get; } = new()
    {
        PaletteDark = new PaletteDark
        {
            Background = MidnightBackground,
            Surface = MidnightSurface,
            BackgroundGray = "#17263B",
            TextPrimary = MidnightText,
            TextSecondary = "#94A3B8",
            Primary = "#00A5E6",
            PrimaryContrastText = MidnightBackground,
            Secondary = MidnightInteractive,
            SecondaryContrastText = MidnightBackground,
            Info = MidnightInteractive,
            InfoContrastText = MidnightBackground,
            AppbarBackground = MidnightSurface,
            AppbarText = MidnightText,
            DrawerBackground = MidnightSurface,
            DrawerText = MidnightText,
            DrawerIcon = "#94A3B8",
            LinesDefault = MidnightBorder,
            LinesInputs = "#6D86A2",
            Divider = MidnightBorder,
            TableLines = MidnightBorder,
            Success = "#5EE0AF",
            SuccessContrastText = MidnightBackground,
            Warning = "#F5BC61",
            WarningContrastText = MidnightBackground,
            Error = "#FCA5A5",
            ErrorContrastText = MidnightBackground
        },
        PaletteLight = new PaletteLight
        {
            Background = "#F1F7FC",
            Surface = CloudSurface,
            BackgroundGray = "#F7FBFF",
            TextPrimary = CloudText,
            TextSecondary = "#475C70",
            Primary = "#006A99",
            PrimaryContrastText = CloudSurface,
            Secondary = CloudInteractive,
            SecondaryContrastText = CloudSurface,
            Info = CloudInteractive,
            InfoContrastText = CloudSurface,
            AppbarBackground = CloudSurface,
            AppbarText = CloudText,
            DrawerBackground = CloudSurface,
            DrawerText = CloudText,
            DrawerIcon = "#475C70",
            LinesDefault = CloudBorder,
            LinesInputs = "#677F97",
            Divider = CloudBorder,
            TableLines = CloudBorder,
            Success = "#11664F",
            SuccessContrastText = CloudSurface,
            Warning = "#855300",
            WarningContrastText = CloudSurface,
            Error = "#A3293E",
            ErrorContrastText = CloudSurface
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "var(--strat-radius-control)"
        },
        Typography = new Typography
        {
            Default = new DefaultTypography
            {
                FontFamily = ["var(--strat-font-ui)"],
                FontSize = "var(--strat-text-body-size)",
                LineHeight = "var(--strat-text-body-line)",
                LetterSpacing = "normal"
            },
            H1 = new H1Typography
            {
                FontSize = "var(--strat-text-hero-size)",
                LineHeight = "var(--strat-text-hero-line)",
                FontWeight = "650",
                LetterSpacing = "-0.03em"
            },
            H4 = new H4Typography
            {
                FontSize = "var(--strat-text-page-size)",
                LineHeight = "var(--strat-text-page-line)",
                FontWeight = "650",
                LetterSpacing = "-0.02em"
            },
            H6 = new H6Typography
            {
                FontSize = "var(--strat-text-panel-size)",
                LineHeight = "var(--strat-text-panel-line)",
                FontWeight = "600",
                LetterSpacing = "normal"
            },
            Body1 = new Body1Typography
            {
                FontSize = "var(--strat-text-body-size)",
                LineHeight = "var(--strat-text-body-line)",
                LetterSpacing = "normal"
            },
            Body2 = new Body2Typography
            {
                FontSize = "var(--strat-text-body-size)",
                LineHeight = "var(--strat-text-body-line)",
                LetterSpacing = "normal"
            },
            Button = new ButtonTypography
            {
                FontSize = "var(--strat-text-body-size)",
                LineHeight = "var(--strat-text-body-line)",
                FontWeight = "500",
                LetterSpacing = "normal",
                TextTransform = "none"
            },
            Caption = new CaptionTypography
            {
                FontSize = "var(--strat-text-label-size)",
                LineHeight = "var(--strat-text-label-line)",
                LetterSpacing = "normal"
            },
            Overline = new OverlineTypography
            {
                FontSize = "var(--strat-text-label-size)",
                LineHeight = "var(--strat-text-label-line)",
                FontWeight = "500",
                LetterSpacing = "0.06em"
            }
        }
    };
}
