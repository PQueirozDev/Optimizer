using System.Windows;
using System.Windows.Media;
using PQueirozOptimizer.Models;

namespace PQueirozOptimizer.Services;

/// <summary>
/// Design system: único lugar que transforma as preferências de aparência em tokens globais (recursos
/// dinâmicos). Os componentes só leem os tokens — nenhuma página decide cores, espaços ou animações sozinha.
/// O app tem um visual só: fundo preto, superfícies em degraus de cinza neutro e uma cor de destaque
/// (<see cref="AccentHex"/>), usada em ação, seleção e leitura. Aviso e perigo são as únicas outras cores e
/// sempre vêm com texto ou ícone.
///
/// Tokens de cor (nomes do app → equivalentes do design system):
///   BackgroundBrush (--background) · CardBgBrush/SurfaceBrush (--surface) · PanelBrush/SurfaceSecondaryBrush
///   (--surface-secondary) · PanelHoverBrush/SurfaceHoverBrush (--surface-hover) · TextBrush (--text-primary) ·
///   TextSecondaryBrush (--text-secondary) · MutedBrush (--text-muted) · AccentBrush/AccentHoverBrush/
///   AccentSoftBrush · SuccessBrush · WarningBrush · DangerBrush · BorderSubtleBrush (--border) ·
///   BorderHoverBrush (--border-hover).
/// Tokens de forma: CardRadius, CardPadding, ContentGap, ControlRadius; de movimento: FastDuration, NormalDuration.
/// </summary>
public static class ThemeService
{
    /// <summary>A cor de destaque do app e do ícone.</summary>
    public const string AccentHex = "#5CCBD6";

    // Degraus de superfície: fundo · card · caixa interna/painel · hover. As bordas são fios entre os degraus.
    private const string Background = "#000000", Card = "#0E0E0E", Panel = "#151515", PanelHover = "#1D1D1D";
    private const string Border = "#2A2A2A", BorderSubtle = "#1F1F1F";
    private const string Ink = "#F5F5F5", InkSecondary = "#BDBDBD", InkMuted = "#969696";
    private const string AccentHover = "#83D9E1", AccentText = "#7DD6DF", Series2 = "#A3A3A3";
    private const string Warning = "#D9B25F", Danger = "#E57C7C", OnAccent = "#04151A";

    /// <summary>Lê "#RRGGBB" (ou "RRGGBB"); null quando vazio ou inválido. Usado nas cores do overlay, que são do usuário.</summary>
    public static Color? ParseColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        var text = hex.Trim().TrimStart('#');
        if (text.Length != 6 || !int.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out var value)) return null;
        return Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>Publica os tokens. As preferências só mudam densidade e movimento; as cores são fixas.</summary>
    public static void Apply(ResourceDictionary resources, AppearanceSettings settings)
    {
        void Brush(string key, Color color) => resources[key] = Frozen(new SolidColorBrush(color));
        // Mantém o tipo degradê que os componentes esperam, com a mesma cor nas duas pontas (nada de degradê na tela)
        void Flat(string key, Color color) => resources[key] = Frozen(new LinearGradientBrush(color, color, new Point(0, 0), new Point(0, 1)));
        var accent = C(AccentHex); var card = C(Card); var white = Colors.White;

        // Superfícies
        foreach (var key in new[] { "BackgroundBrush", "HeaderBrush", "SidebarBrush" }) Brush(key, C(Background));
        Brush("SurfaceBrush", card); Flat("CardBgBrush", card);
        // Cartão de abertura e barra de ações: um degrau acima do card, planos
        Flat("HeroBrush", C("#121212"));
        foreach (var key in new[] { "PanelBrush", "SurfaceSecondaryBrush", "CardInsetBrush", "CardElevatedBrush" }) Brush(key, C(Panel));
        foreach (var key in new[] { "PanelHoverBrush", "SurfaceHoverBrush" }) Brush(key, C(PanelHover));

        // Bordas: o card tem um fio que o separa do fundo preto
        Brush("BorderBrush", C(Border)); Brush("BorderSubtleBrush", C(BorderSubtle)); Brush("CardBorderBrush", C(BorderSubtle));
        Brush("CardHoverBorderBrush", C(Border)); Brush("BorderStrongBrush", C("#444444")); Brush("BorderHoverBrush", C("#555555"));

        // Texto
        Brush("TextBrush", C(Ink)); Brush("TextSecondaryBrush", C(InkSecondary)); Brush("MutedBrush", C(InkMuted));

        // Destaque. "Success" é a mesma cor: o que está certo não precisa de uma segunda cor, só do texto ao lado
        Brush("AccentHoverBrush", C(AccentHover)); Brush("AccentTextBrush", C(AccentText));
        foreach (var (tone, hex) in new[] { ("Accent", AccentHex), ("Success", AccentHex), ("Info", Series2), ("Warning", Warning), ("Danger", Danger) })
        {
            Brush(tone + "Brush", C(hex));
            Brush(tone + "SoftBrush", WithAlpha(C(hex), 0x20));
            Brush("On" + tone + "Brush", C(OnAccent));
        }
        Flat("AccentGradientBrush", accent);
        resources["AccentColor"] = accent;
        resources["InfoColor"] = C(Series2);
        resources["ShadowColor"] = Colors.Black;
        resources["GlowOpacity"] = 0.0;
        Brush("GlowBrush", Colors.Transparent);

        // Navegação: item ativo um degrau mais claro, com texto forte e ícone preenchido
        Brush("NavSelectedBrush", WithAlpha(white, 0x1A));
        Brush("NavSelectedBorderBrush", Colors.Transparent);
        Brush("NavHoverBrush", WithAlpha(white, 0x10));

        // Botões: só o principal (um por tela) tem a cor de destaque; os outros são degraus neutros
        Brush("PrimaryFillBrush", accent); Brush("OnPrimaryBrush", C(OnAccent));
        Brush("ButtonFillBrush", C("#1C1C1C")); Brush("SecondaryFillBrush", C("#262626"));
        Brush("SecondaryBorderBrush", Colors.Transparent); Brush("OnSecondaryBrush", C(Ink));
        Brush("TrackBrush", C("#2C2C2C"));

        // Gráficos: linha no destaque (a segunda série é cinza) e, embaixo dela, uma malha de pontos
        Brush("ChartLineBrush", accent);
        Brush("ChartSecondaryBrush", C(Series2));
        Brush("ChartGridBrush", WithAlpha(C(Ink), 0x12));
        resources["ChartFillBrush"] = DotPattern(WithAlpha(accent, 0x70));

        // Forma e espaço
        var density = settings.Density switch { Density.Compact => 0.78, Density.Comfortable => 1.22, _ => 1.0 };
        // Raios em degraus: card 12 · caixa interna 8 · controle 8 · selo 4.
        resources["CardRadius"] = new CornerRadius(12);
        resources["InsetRadius"] = new CornerRadius(8);
        resources["ControlRadius"] = new CornerRadius(8);
        resources["BadgeRadius"] = new CornerRadius(4);
        resources["CardPadding"] = new Thickness(Math.Round(20 * density));
        resources["ContentGap"] = Math.Round(16 * density);
        resources["FastDuration"] = new Duration(TimeSpan.FromMilliseconds(settings.Animations ? 160 : 0));
        resources["NormalDuration"] = new Duration(TimeSpan.FromMilliseconds(settings.Animations ? 260 : 0));
    }

    /// <summary>Malha de pontos de 1,5 px a cada 4 px, em coordenadas fixas (não se mexe quando o gráfico anda).</summary>
    internal static DrawingBrush DotPattern(Color color)
    {
        var dot = new GeometryDrawing(Frozen(new SolidColorBrush(color)), null, new RectangleGeometry(new Rect(1, 1, 1.5, 1.5)));
        return Frozen(new DrawingBrush(dot) { TileMode = TileMode.Tile, Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
            ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 4, 4), ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 4, 4) });
    }

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    private static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);
    private static T Frozen<T>(T freezable) where T : Freezable { freezable.Freeze(); return freezable; }
}
