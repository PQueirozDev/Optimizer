using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Modos do trilho de navegação: completo (232 px) ou só ícones (64 px), por preferência, por Ctrl+B ou sozinho em
/// janelas estreitas. A barra superior também se adapta à largura.
/// </summary>
public partial class MainWindow
{
    private const double SidebarWidth = 232, SidebarCompactWidth = 64, RailBreakpoint = 1040, RailLowHeight = 640;
    private bool? _sidebarForcedByWidth;
    private bool _railLow; // janela baixa: as leituras do rodapé dão lugar à lista de páginas

    private bool SidebarShouldBeCompact => AppearanceService.Current.CompactSidebar || (_sidebarForcedByWidth ?? false);

    /// <summary>Todos os itens de navegação, em ordem (dentro das categorias).</summary>
    private IEnumerable<RadioButton> NavItems()
    {
        foreach (var child in NavStack.Children)
        {
            if (child is RadioButton direct) yield return direct;
            if (child is Panel group) foreach (var nav in group.Children.OfType<RadioButton>()) yield return nav;
        }
    }

    private IEnumerable<(ToggleButton Header, Panel Group)> NavCategories()
    {
        ToggleButton? header = null;
        foreach (var child in NavStack.Children)
        {
            if (child is ToggleButton toggle) header = toggle;
            else if (child is Panel group && header != null) { yield return (header, group); header = null; }
        }
    }

    // InitSidebar pode rodar de novo: os eventos são ligados uma vez só
    private bool _sidebarHooked;

    private void InitSidebar()
    {
        if (!_sidebarHooked) HookSidebarEvents();
        _sidebarHooked = true;
        ApplySidebarMode();
        ApplyTopBarMode(ActualWidth > 0 ? ActualWidth : Width);
    }

    private void HookSidebarEvents()
    {
        HookNavPopups();
        // Os nomes para leitores de tela vêm do XAML em português e não passam pelo tradutor dos textos visíveis
        foreach (FrameworkElement named in new FrameworkElement[] { SidebarSettingsButton, ThemeButton, AvatarButton, AlertsButton, BtnMaximize, BtnMinimizeWindow, BtnCloseWindow, SearchBox })
            System.Windows.Automation.AutomationProperties.SetName(named, Translator.Tr(System.Windows.Automation.AutomationProperties.GetName(named)));
        System.Windows.Automation.AutomationProperties.SetName(LangButton, LangButton.ToolTip as string ?? "");
        RootGrid.SizeChanged += (_, e) =>
        {
            ApplyTopBarMode(e.NewSize.Width);
            // Medido com a grade e não com a janela: vale também para as telas desenhadas sem exibir
            var narrow = e.NewSize.Width < RailBreakpoint;
            var low = e.NewSize.Height < RailLowHeight;
            if (_sidebarForcedByWidth == narrow && _railLow == low) return;
            _sidebarForcedByWidth = narrow; _railLow = low;
            ApplySidebarMode();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.B || Keyboard.Modifiers != ModifierKeys.Control) return;
            ToggleRail();
            e.Handled = true;
        };
    }

    /// <summary>Recolhe ou expande o trilho e guarda a preferência (Ctrl+B e menu do app).</summary>
    private void ToggleRail()
    {
        var next = AppearanceService.Current.Clone();
        next.CompactSidebar = !next.CompactSidebar;
        SaveAppearance(next);
    }

    // As categorias do NavStack ficam sempre abertas: o trilho mostra só a da página atual
    private void NavCategory_Click(object sender, RoutedEventArgs e) { }
    private void RevealNavItem(string page) { }

    private void ApplySidebarMode()
    {
        var compact = SidebarShouldBeCompact;
        RootGrid.ColumnDefinitions[0].Width = new GridLength(compact ? SidebarCompactWidth : SidebarWidth);
        RefreshNavTooltips(compact);
        SidebarLogoText.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        HudPanel.Visibility = compact || _railLow ? Visibility.Collapsed : Visibility.Visible;
        SidebarFooter.Margin = compact ? new Thickness(15, 8, 15, 8) : new Thickness(12, 8, 12, 8);
        if (compact == _railCompact && RailNav.Children.Count > 0) return;
        _railCompact = compact;
        RailFlyout.IsOpen = false;
        RefreshTopNav(_topNavPage);
    }

    private bool _showOperationChip, _showAdminWarning;
    private double _topBarWidth;

    /// <summary>
    /// Barra superior limpa: o estado da operação e o aviso de administrador só aparecem quando informam algo
    /// (e somem em janelas estreitas). A busca nunca fica menor que o próprio texto de exemplo.
    /// </summary>
    private void ApplyTopBarMode(double windowWidth)
    {
        if (windowWidth > 0 && !double.IsNaN(windowWidth)) _topBarWidth = windowWidth;
        var width = _topBarWidth;
        TitleOptChipHost.Visibility = _showOperationChip && width >= 1200 ? Visibility.Visible : Visibility.Collapsed;
        TitleAdminChipHost.Visibility = _showAdminWarning && width >= 1000 ? Visibility.Visible : Visibility.Collapsed;
        SearchHost.Width = width is > 0 and < 1200 ? 340 : 360;
        // Rodapé: o último resultado não espreme a operação atual em janelas estreitas
        LastActivityPanel.MaxWidth = width is > 0 and < 1040 ? 300 : 460;
        LastActivityText.MaxWidth = LastActivityPanel.MaxWidth - 20;
    }

    private void ShowOperationChip(string text)
    {
        TitleOptChip.Text = text;
        _showOperationChip = true;
        ApplyTopBarMode(0);
    }

    private void SetAdminState(bool isAdministrator)
    {
        TitleAdminChip.Text = isAdministrator ? "Administrador" : "Sem administrador";
        TitleAdminDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, isAdministrator ? "SuccessBrush" : "WarningBrush");
        _showAdminWarning = !isAdministrator;
        ApplyTopBarMode(0);
    }

    /// <summary>Textos e selos do item (tudo menos o ícone).</summary>
    private static IEnumerable<FrameworkElement> NavTexts(RadioButton nav)
    {
        if (nav.Content is not Panel panel) yield break;
        foreach (UIElement e in panel.Children)
            if (e is FrameworkElement fe && !(fe is TextBlock tb && tb.Style == (Style)Application.Current.FindResource("NavIcon"))) yield return fe;
    }

    private static string NavName(RadioButton nav) =>
        NavTexts(nav).OfType<TextBlock>().Select(t => t.Text).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? nav.Tag?.ToString() ?? "";

    /// <summary>No modo compacto o nome vai na dica (e para leitores de tela em qualquer modo).</summary>
    private void RefreshNavTooltips(bool compact)
    {
        foreach (var nav in NavItems())
        {
            var name = Translator.Tr(NavName(nav));
            System.Windows.Automation.AutomationProperties.SetName(nav, name);
            nav.ToolTip = compact ? name : null;
        }
    }
}
