using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Trilho de navegação: cinco categorias e, sob a ativa, as páginas dela. As outras ficam recolhidas, então a lista
/// nunca passa de uma tela. No modo compacto (64 px) sobram os ícones, e as páginas abrem num menu ao lado. Os itens
/// continuam declarados como RadioButtons escondidos no XAML (NavStack): busca, tutoriais e selos leem deles.
/// </summary>
public partial class MainWindow
{
    // Rótulo e ícone de cada categoria (Tag do ToggleButton no NavStack). "system" fica no rodapé do trilho.
    private static readonly (string Tag, string Title, string Glyph)[] TopCategories =
    {
        ("main", "Início", Glyphs.Home), ("optimize", "Otimizar", Glyphs.Lightning), ("performance", "Desempenho", Glyphs.Speed),
        ("games", "Jogos", Glyphs.Game), ("tools", "Ferramentas", Glyphs.Toolbox),
    };

    private readonly Dictionary<string, string> _lastPageByCategory = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Button> _topTabButtons = new(StringComparer.Ordinal);
    private string _topNavPage = "dashboard";
    private string? _railCategory;
    private bool _railCompact;

    /// <summary>Categoria (Tag do grupo) que contém a página; null para páginas fora do menu.</summary>
    private string? CategoryOf(string page) =>
        NavCategories().Where(c => c.Group.Children.OfType<RadioButton>().Any(n => n.Tag as string == page)).Select(c => c.Header.Tag as string).FirstOrDefault();

    private IEnumerable<RadioButton> PagesOf(string category) =>
        NavCategories().Where(c => c.Header.Tag as string == category).SelectMany(c => c.Group.Children.OfType<RadioButton>()).Where(n => n.Visibility == Visibility.Visible);

    /// <summary>Remonta o trilho para a página ativa (chamado a cada navegação e mudança de largura).</summary>
    private void RefreshTopNav(string page)
    {
        _topNavPage = page;
        var category = CategoryOf(page) ?? "main";
        _lastPageByCategory[category] = page;
        var opened = _railCategory != category;
        _railCategory = category;
        // Trocar de página recria os botões: o foco do teclado volta ao item equivalente
        var focused = RailNav.IsKeyboardFocusWithin ? (Keyboard.FocusedElement as FrameworkElement)?.Tag as string : null;

        RailNav.Children.Clear();
        _topTabButtons.Clear();
        foreach (var (tag, title, glyph) in TopCategories)
        {
            var active = tag == category;
            var button = RailCategoryButton(tag, title, glyph, active);
            _topTabButtons[tag] = button;
            RailNav.Children.Add(button);
            if (!active || _railCompact) continue;
            var pages = new StackPanel { Margin = new Thickness(0, 2, 0, 10) };
            foreach (var nav in PagesOf(tag)) pages.Children.Add(RailPageButton(nav, page));
            RailNav.Children.Add(pages);
            if (opened) RiseIn(pages, -4);
        }
        // Modo Jogo ativo aparece mesmo com a categoria fechada
        PageEyebrow.Visibility = _railCompact && page != "dashboard" ? Visibility.Visible : Visibility.Collapsed;
        var system = category == "system";
        SidebarSettingsButton.SetResourceReference(BackgroundProperty, system ? "NavSelectedBrush" : "NavTransparentBrush");
        SidebarSettingsButton.SetResourceReference(ForegroundProperty, system ? "TextBrush" : "TextSecondaryBrush");
        if (focused != null && FocusableRailItem(focused) is { } again) again.Focus();
    }

    private Button? FocusableRailItem(string tag) =>
        RailNav.Children.OfType<Button>().Concat(RailNav.Children.OfType<Panel>().SelectMany(p => p.Children.OfType<Button>())).FirstOrDefault(b => b.Tag as string == tag);

    private Button RailCategoryButton(string tag, string title, string glyph, bool active)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = GlyphIcon(glyph, 18, active ? "AccentBrush" : "TextSecondaryBrush");
        if (active) icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFillFont");
        icon.Width = 20; icon.TextAlignment = TextAlignment.Center;
        row.Children.Add(icon);
        if (!_railCompact)
        {
            var text = new TextBlock { Text = title, FontSize = 14, FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            text.SetResourceReference(TextBlock.ForegroundProperty, active ? "TextBrush" : "TextSecondaryBrush");
            row.Children.Add(text);
        }
        if (tag == "games" && NavGamingBadge.Visibility == Visibility.Visible && (!active || _railCompact))
        {
            var dot = StatusDot("Success", 6); dot.Margin = new Thickness(_railCompact ? 0 : 8, 0, 0, _railCompact ? 10 : 0);
            row.Children.Add(dot);
        }
        var button = new Button { Content = row, Tag = "categoria:" + tag, ToolTip = _railCompact ? title : null };
        button.SetResourceReference(StyleProperty, "RailItem");
        if (_railCompact)
        {
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.Padding = new Thickness(0);
            button.Height = 40;
            if (active) button.SetResourceReference(BackgroundProperty, "NavSelectedBrush");
        }
        System.Windows.Automation.AutomationProperties.SetName(button, Translator.Tr(title));
        button.Click += (_, _) =>
        {
            if (_railCompact) { OpenRailFlyout(tag, title, button); return; }
            NavigateTo(_lastPageByCategory.GetValueOrDefault(tag) ?? FirstPage(tag));
        };
        return button;
    }

    private Button RailPageButton(RadioButton nav, string page)
    {
        var target = nav.Tag?.ToString() ?? "";
        var selected = target == page;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        // Um traço da régua marca a página aberta, alinhado aos ícones das categorias
        var tick = new Border { Width = 2, Height = 12, Margin = new Thickness(9, 0, 21, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = selected ? 1 : 0 };
        tick.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        row.Children.Add(tick);
        var text = new TextBlock { Text = NavName(nav), FontSize = 13, FontWeight = selected ? FontWeights.Medium : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, selected ? "TextBrush" : "TextSecondaryBrush");
        row.Children.Add(text);
        if (target == "gaming" && NavGamingBadge.Visibility == Visibility.Visible)
        {
            var dot = StatusDot("Success", 6); dot.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(dot);
        }
        var button = new Button { Content = row, Tag = target };
        button.SetResourceReference(StyleProperty, "RailPage");
        if (selected) button.SetResourceReference(BackgroundProperty, "NavSelectedBrush");
        System.Windows.Automation.AutomationProperties.SetName(button, Translator.Tr(NavName(nav)));
        if (selected) System.Windows.Automation.AutomationProperties.SetItemStatus(button, Translator.Tr("Página atual"));
        button.Click += (_, _) => { RailFlyout.IsOpen = false; NavigateTo(target); };
        return button;
    }

    /// <summary>Trilho compacto: as páginas da categoria num menu ao lado do ícone.</summary>
    private void OpenRailFlyout(string tag, string title, Button anchor)
    {
        RailFlyoutItems.Children.Clear();
        var head = new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 6, 10, 8) };
        head.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        RailFlyoutItems.Children.Add(head);
        foreach (var nav in PagesOf(tag)) RailFlyoutItems.Children.Add(RailPageButton(nav, _topNavPage));
        RailFlyout.PlacementTarget = anchor;
        RailFlyout.IsOpen = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => RailFlyoutItems.Children.OfType<Button>().FirstOrDefault()?.Focus());
    }

    private string FirstPage(string category) => PagesOf(category).Select(n => n.Tag?.ToString()).FirstOrDefault() ?? "dashboard";

    private static string NavGlyph(RadioButton nav) =>
        nav.Content is Panel panel ? panel.Children.OfType<TextBlock>().FirstOrDefault(t => t.Style == (Style)Application.Current.FindResource("NavIcon"))?.Text ?? Glyphs.Info : Glyphs.Info;

    /// <summary>Categoria da página no trilho (alvo dos tutoriais).</summary>
    private FrameworkElement? TopTabFor(string page) => CategoryOf(page) is { } category && _topTabButtons.TryGetValue(category, out var tab) ? tab : null;

    // ================= Menu da conta =================
    private void AvatarButton_Click(object sender, RoutedEventArgs e)
    {
        AvatarMenu.Children.Clear();
        var head = new DockPanel { Margin = new Thickness(8, 6, 8, 10) };
        var avatar = new Image { Width = 28, Height = 28, Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Qrztweaks;component/Assets/app.png")) };
        RenderOptions.SetBitmapScalingMode(avatar, BitmapScalingMode.HighQuality);
        DockPanel.SetDock(avatar, Dock.Left); head.Children.Add(avatar);
        var names = new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = new TextBlock { Text = AccountLabel.Text, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, Tag = AccountLabel.Tag };
        name.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        var plan = new TextBlock { Text = AccountBadgeText.Text, FontSize = 12, Tag = Translator.SystemDataTag };
        plan.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        names.Children.Add(name); if (plan.Text.Length > 0) names.Children.Add(plan);
        head.Children.Add(names);
        AvatarMenu.Children.Add(head);
        AvatarMenu.Children.Add(MenuRule());
        foreach (var nav in NavCategories().Where(c => c.Header.Tag as string == "system").SelectMany(c => c.Group.Children.OfType<RadioButton>()).Where(n => n.Visibility == Visibility.Visible))
        {
            var target = nav.Tag?.ToString() ?? "";
            AvatarMenu.Children.Add(MenuEntry(NavGlyph(nav), NavName(nav), () => NavigateTo(target)));
        }
        AvatarMenu.Children.Add(MenuRule());
        AvatarMenu.Children.Add(MenuEntry(Glyphs.Pin, "Modo compacto (segundo monitor)", OpenCompactMonitor));
        AvatarPopup.IsOpen = true;
    }

    private Border MenuRule()
    {
        var rule = new Border { Height = 1, Margin = new Thickness(6, 4, 6, 4) };
        rule.SetResourceReference(Border.BackgroundProperty, "BorderSubtleBrush");
        return rule;
    }

    private Button MenuEntry(string glyph, string text, Action action)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = GlyphIcon(glyph, 16, "MutedBrush"); icon.Margin = new Thickness(0, 0, 12, 0);
        content.Children.Add(icon);
        content.Children.Add(new TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        var button = new Button { Content = content, HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 1, 0, 1), HorizontalAlignment = HorizontalAlignment.Stretch };
        button.SetResourceReference(StyleProperty, "GhostButton");
        button.SetResourceReference(ForegroundProperty, "TextBrush");
        button.Click += (_, _) => { AvatarPopup.IsOpen = false; action(); };
        return button;
    }
}
