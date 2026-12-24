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
        // Janela baixa: a página aberta fica à vista dentro da rolagem do trilho
        if (opened && !_railCompact) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => FocusableRailItem(_topNavPage)?.BringIntoView());
        PageEyebrow.Visibility = _railCompact && page != "dashboard" ? Visibility.Visible : Visibility.Collapsed;
        var system = category == "system";
        SidebarSettingsButton.SetResourceReference(BackgroundProperty, system ? "NavSelectedBrush" : "NavTransparentBrush");
        SidebarSettingsButton.SetResourceReference(ForegroundProperty, system ? "TextBrush" : "TextSecondaryBrush");
        System.Windows.Automation.AutomationProperties.SetItemStatus(SidebarSettingsButton, page == "settings" ? Translator.Tr("Página atual") : "");
        if (focused != null && FocusableRailItem(focused) is { } again) again.Focus();
    }

    private Button? FocusableRailItem(string tag) =>
        RailNav.Children.OfType<Button>().Concat(RailNav.Children.OfType<Panel>().SelectMany(p => p.Children.OfType<Button>())).FirstOrDefault(b => b.Tag as string == tag);

    private Button RailCategoryButton(string tag, string title, string glyph, bool active)
    {
        // Compacto: o ícone fica sozinho no centro e o ponto do Modo Jogo vai por cima, sem empurrá-lo
        Panel row = _railCompact ? new Grid { Width = 32 } : new StackPanel { Orientation = Orientation.Horizontal };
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
        // Modo Jogo ativo aparece mesmo com a categoria fechada
        var session = tag == "games" && NavGamingBadge.Visibility == Visibility.Visible;
        if (session && (!active || _railCompact))
        {
            var dot = StatusDot(GameSessionTone(), 6);
            if (_railCompact) { dot.HorizontalAlignment = HorizontalAlignment.Right; dot.VerticalAlignment = VerticalAlignment.Top; }
            else dot.Margin = new Thickness(8, 0, 0, 0);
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
        var status = new[] { active ? Translator.Tr("Categoria aberta") : "", session ? GameSessionStatus() : "" }.Where(t => t.Length > 0);
        System.Windows.Automation.AutomationProperties.SetItemStatus(button, string.Join(", ", status));
        // No compacto, a seta para a direita abre as páginas, como num menu
        if (_railCompact) button.PreviewKeyDown += (_, e) => { if (e.Key == Key.Right) { OpenRailFlyout(tag, title, button); e.Handled = true; } };
        button.Click += (_, _) =>
        {
            if (_railCompact) { OpenRailFlyout(tag, title, button); return; }
            NavigateTo(_lastPageByCategory.GetValueOrDefault(tag) ?? FirstPage(tag));
        };
        return button;
    }

    // O selo do item escondido já sabe se a sessão está ativa ou esperando restauração (UpdateGameModeBadge)
    private bool GameSessionPending => NavGamingBadge.Child is TextBlock badge && badge.Text == Translator.Tr("Pendente");
    private string GameSessionTone() => GameSessionPending ? "Warning" : "Success";
    private string GameSessionStatus() => Translator.Tr(GameSessionPending ? "Restauração do Modo Jogo pendente" : "Modo Jogo ativo");

    private Button RailPageButton(RadioButton nav, string page, bool flyout = false)
    {
        var target = nav.Tag?.ToString() ?? "";
        var selected = target == page;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        // Um traço da régua marca a página aberta, alinhado aos ícones das categorias
        var tick = new Border { Width = 2, Height = 12, Margin = flyout ? new Thickness(0, 0, 10, 0) : new Thickness(9, 0, 21, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = selected ? 1 : 0 };
        tick.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        row.Children.Add(tick);
        var text = new TextBlock { Text = NavName(nav), FontSize = 13, FontWeight = selected ? FontWeights.Medium : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center };
        text.SetResourceReference(TextBlock.ForegroundProperty, selected ? "TextBrush" : "TextSecondaryBrush");
        row.Children.Add(text);
        if (target == "gaming" && NavGamingBadge.Visibility == Visibility.Visible)
        {
            var dot = StatusDot(GameSessionTone(), 6); dot.Margin = new Thickness(8, 0, 0, 0);
            row.Children.Add(dot);
        }
        var button = new Button { Content = row, Tag = target };
        button.SetResourceReference(StyleProperty, "RailPage");
        if (selected) button.SetResourceReference(BackgroundProperty, "NavSelectedBrush");
        System.Windows.Automation.AutomationProperties.SetName(button, Translator.Tr(NavName(nav)));
        if (selected) System.Windows.Automation.AutomationProperties.SetItemStatus(button, Translator.Tr("Página atual"));
        else if (target == "gaming" && NavGamingBadge.Visibility == Visibility.Visible) System.Windows.Automation.AutomationProperties.SetItemStatus(button, GameSessionStatus());
        button.Click += (_, _) => { RailFlyout.IsOpen = false; NavigateTo(target); };
        return button;
    }

    /// <summary>Trilho compacto: as páginas da categoria num menu ao lado do ícone.</summary>
    private void OpenRailFlyout(string tag, string title, Button anchor)
    {
        if (NavPopupJustDismissed(anchor)) return;
        FillRailFlyout(tag, title);
        RailFlyout.PlacementTarget = anchor;
        OpenNavPopup(RailFlyout, anchor, () => RailFlyoutItems.Children.OfType<Button>().FirstOrDefault(b => b.Tag as string == _topNavPage) ?? RailFlyoutItems.Children.OfType<Button>().FirstOrDefault());
    }

    // Separado da abertura para o teste desenhar o menu sem abrir janela
    private void FillRailFlyout(string tag, string title)
    {
        RailFlyoutItems.Children.Clear();
        var head = new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 6, 10, 8) };
        head.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        RailFlyoutItems.Children.Add(head);
        foreach (var nav in PagesOf(tag)) RailFlyoutItems.Children.Add(RailPageButton(nav, _topNavPage, flyout: true));
    }

    // ================= Menus flutuantes (trilho, app, alertas) =================
    // Um por vez. Aberto pelo teclado, o foco entra no primeiro item e volta ao botão ao fechar; Esc fecha qualquer um.
    private Popup? _navPopup;
    private FrameworkElement? _navPopupAnchor;
    private (FrameworkElement? Anchor, long At) _navPopupDismissed;

    private static bool LastInputWasKeyboard => InputManager.Current.MostRecentInputDevice is KeyboardDevice;

    /// <summary>O clique no botão acabou de fechar o próprio menu: não é para abrir de novo.</summary>
    private bool NavPopupJustDismissed(FrameworkElement anchor)
    {
        var (last, at) = _navPopupDismissed;
        _navPopupDismissed = default;
        return last == anchor && Environment.TickCount64 - at < 400;
    }

    private void OpenNavPopup(Popup popup, FrameworkElement anchor, Func<UIElement?> first)
    {
        if (_navPopup is { IsOpen: true } other && other != popup) other.IsOpen = false;
        popup.PopupAnimation = AppearanceService.AnimationsEnabled ? PopupAnimation.Fade : PopupAnimation.None;
        _navPopup = popup; _navPopupAnchor = anchor;
        var byKeyboard = LastInputWasKeyboard;
        popup.IsOpen = true;
        if (byKeyboard) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => { if (popup.IsOpen) first()?.Focus(); });
    }

    /// <summary>Fecha o menu aberto, se houver (Esc).</summary>
    private bool CloseNavPopup()
    {
        if (_navPopup is not { IsOpen: true } popup) return false;
        popup.IsOpen = false;
        return true;
    }

    private void NavPopupIsOpenChanged(object? sender, EventArgs e)
    {
        if (sender is not Popup { IsOpen: false } popup || popup != _navPopup) return;
        var anchor = _navPopupAnchor;
        _navPopup = null; _navPopupAnchor = null;
        if (anchor is null) return;
        if (Mouse.LeftButton == MouseButtonState.Pressed && anchor.IsVisible && new Rect(anchor.RenderSize).Contains(Mouse.GetPosition(anchor)))
            _navPopupDismissed = (anchor, Environment.TickCount64);
        if (!LastInputWasKeyboard) return;
        // Os botões do trilho são recriados ao navegar: o foco vai para o equivalente
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (!IsActive || _navPopup != null) return;
            (anchor.Tag is string tag && FocusableRailItem(tag) is { } again ? again : anchor).Focus();
        });
    }

    private void HookNavPopups()
    {
        var isOpen = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(Popup.IsOpenProperty, typeof(Popup));
        foreach (var popup in new[] { RailFlyout, AvatarPopup, AlertsPopup })
        {
            isOpen.AddValueChanged(popup, NavPopupIsOpenChanged);
            Closed += (_, _) => isOpen.RemoveValueChanged(popup, NavPopupIsOpenChanged); // senão a janela antiga ficaria na memória ao trocar o idioma
            if (popup.Child is UIElement content)
                content.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key == Key.Escape || (e.Key == Key.Left && popup == RailFlyout)) { popup.IsOpen = false; e.Handled = true; }
                };
        }
    }

    private string FirstPage(string category) => PagesOf(category).Select(n => n.Tag?.ToString()).FirstOrDefault() ?? "dashboard";

    private static string NavGlyph(RadioButton nav) =>
        nav.Content is Panel panel ? panel.Children.OfType<TextBlock>().FirstOrDefault(t => t.Style == (Style)Application.Current.FindResource("NavIcon"))?.Text ?? Glyphs.Info : Glyphs.Info;

    /// <summary>Categoria da página no trilho (alvo dos tutoriais).</summary>
    private FrameworkElement? TopTabFor(string page) => CategoryOf(page) is { } category && _topTabButtons.TryGetValue(category, out var tab) ? tab : null;

    // ================= Menu do app =================
    private void AvatarButton_Click(object sender, RoutedEventArgs e)
    {
        if (NavPopupJustDismissed(AvatarButton)) return;
        FillAvatarMenu();
        OpenNavPopup(AvatarPopup, AvatarButton, () => AvatarMenu.Children.OfType<Button>().FirstOrDefault());
    }

    private void FillAvatarMenu()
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
            AvatarMenu.Children.Add(MenuEntry(NavGlyph(nav), NavName(nav), () => NavigateTo(target), current: target == _topNavPage));
        }
        AvatarMenu.Children.Add(MenuRule());
        AvatarMenu.Children.Add(MenuEntry(Glyphs.Pin, "Modo compacto (segundo monitor)", OpenCompactMonitor));
        // Em janela estreita o trilho já é só ícones: a opção não teria efeito
        if (_sidebarForcedByWidth != true) AvatarMenu.Children.Add(MenuEntry(Glyphs.Sidebar, _railCompact ? "Expandir o menu lateral" : "Recolher o menu lateral", ToggleRail, "Ctrl B"));
    }

    private Border MenuRule()
    {
        var rule = new Border { Height = 1, Margin = new Thickness(6, 4, 6, 4) };
        rule.SetResourceReference(Border.BackgroundProperty, "BorderSubtleBrush");
        return rule;
    }

    private Button MenuEntry(string glyph, string text, Action action, string? shortcut = null, bool current = false)
    {
        var content = new DockPanel();
        var icon = GlyphIcon(glyph, 16, current ? "AccentBrush" : "TextSecondaryBrush"); icon.Width = 20; icon.Margin = new Thickness(0, 0, 10, 0);
        DockPanel.SetDock(icon, Dock.Left); content.Children.Add(icon);
        if (shortcut != null) { var key = NavKeycap(shortcut); key.Margin = new Thickness(12, 0, 0, 0); DockPanel.SetDock(key, Dock.Right); content.Children.Add(key); }
        content.Children.Add(new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        var button = new Button { Content = content, HorizontalContentAlignment = HorizontalAlignment.Stretch, MinHeight = 34, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 1, 0, 1), HorizontalAlignment = HorizontalAlignment.Stretch };
        button.SetResourceReference(StyleProperty, "GhostButton");
        button.SetResourceReference(ForegroundProperty, "TextBrush");
        if (current) { button.SetResourceReference(BackgroundProperty, "NavSelectedBrush"); System.Windows.Automation.AutomationProperties.SetItemStatus(button, Translator.Tr("Página atual")); }
        System.Windows.Automation.AutomationProperties.SetName(button, Translator.Tr(text));
        button.Click += (_, _) => { AvatarPopup.IsOpen = false; action(); };
        return button;
    }

    /// <summary>Atalho de teclado na fonte mono, sobre um degrau de cinza.</summary>
    private static Border NavKeycap(string keys)
    {
        var text = Text(keys, 12, "MutedBrush");
        text.Tag = Translator.SystemDataTag;
        text.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        var cap = new Border { Child = text, Padding = new Thickness(6, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center };
        cap.SetResourceReference(Border.CornerRadiusProperty, "BadgeRadius");
        cap.SetResourceReference(Border.BackgroundProperty, "ButtonFillBrush");
        return cap;
    }

    /// <summary>Lê um texto no leitor de telas (Narrador, NVDA) sem mover o foco. Sem leitor ligado, não faz nada.</summary>
    private void NavAnnounce(string text, bool important = false)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(this)?.RaiseNotificationEvent(System.Windows.Automation.AutomationNotificationKind.Other,
            important ? System.Windows.Automation.AutomationNotificationProcessing.ImportantMostRecent : System.Windows.Automation.AutomationNotificationProcessing.MostRecent, text, "qrztweaks");
    }
}
