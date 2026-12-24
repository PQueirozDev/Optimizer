using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using PQueirozOptimizer.BiosAdvisor;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// "Ver como configurar": caminho na BIOS da fabricante, valor alvo, como desfazer e a recuperação se o PC não ligar.
/// Itens de risco alto pedem uma confirmação antes de mostrar os passos. Caminho sem fonte nunca é inventado.
/// </summary>
public partial class MainWindow
{
    // Quem abriu o guia: o foco do teclado volta para lá ao fechar
    private IInputElement? _advisorGuideOpener;

    private void ShowAdvisorGuide(AdvisorReport report, AdvisorRecommendation rec, bool riskAccepted = false)
    {
        if (AdvisorLayer.Visibility != Visibility.Visible) _advisorGuideOpener = Keyboard.FocusedElement;
        AdvisorLayer.Children.Clear();
        var shade = new Border { Background = new SolidColorBrush(Color.FromArgb(0xB8, 0x02, 0x03, 0x08)) };
        shade.MouseLeftButtonDown += (_, _) => CloseAdvisorGuide();
        AdvisorLayer.Children.Add(shade);

        var card = new Border { Width = 640, MaxHeight = 780, Margin = new Thickness(24), BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
        card.SetResourceReference(Border.CornerRadiusProperty, "CardRadius");
        card.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderStrongBrush");
        card.Effect = new DropShadowEffect { BlurRadius = 48, ShadowDepth = 12, Opacity = 0.55, Color = Colors.Black };
        // O Tab circula dentro do guia enquanto ele está aberto
        KeyboardNavigation.SetTabNavigation(card, KeyboardNavigationMode.Cycle);
        KeyboardNavigation.SetControlTabNavigation(card, KeyboardNavigationMode.Cycle);
        System.Windows.Automation.AutomationProperties.SetName(card, L(rec.Name));
        var body = new StackPanel { Margin = new Thickness(24) };
        var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        card.Child = scroll;
        AdvisorLayer.Children.Add(card);

        var guide = rec.Guide;
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        var close = QuietIcon(Glyphs.Cancel, T("Fechar", "Close"), CloseAdvisorGuide);
        close.VerticalAlignment = VerticalAlignment.Top; close.Margin = new Thickness(16, 0, 0, 0);
        DockPanel.SetDock(close, Dock.Right); head.Children.Add(close);
        var titles = new StackPanel();
        titles.Children.Add(Text(L(rec.Name), 20, "TextBrush", FontWeights.SemiBold, wrap: true));
        var iface = Text(guide?.Interface ?? "BIOS / UEFI", 13, "MutedBrush", wrap: true); iface.Tag = Translator.SystemDataTag; iface.Margin = new Thickness(0, 4, 0, 0);
        titles.Children.Add(iface);
        head.Children.Add(titles);
        body.Children.Add(head);

        // Risco alto: explica e pede confirmação antes dos passos
        if (rec.RequiresExtraConfirmation && !riskAccepted)
        {
            body.Children.Add(Notice(L(rec.Description), "Danger"));
            var warn = Text(T("Esta mudança tem risco ALTO: pode impedir o Windows de iniciar ou exigir recuperação. Continue só se entender as consequências e tiver backup.",
                "This change is HIGH risk: it may stop Windows from booting or require recovery. Only continue if you understand the consequences and have a backup."), 14, "TextBrush", wrap: true);
            warn.Margin = new Thickness(0, 16, 0, 16);
            body.Children.Add(warn);
            var gate = new WrapPanel();
            var accept = DangerButton(Glyphs.Warning, T("Entendo os riscos, mostrar os passos", "I understand the risks, show the steps"));
            accept.Margin = new Thickness(0, 0, 8, 0);
            accept.Click += (_, _) => ShowAdvisorGuide(report, rec, riskAccepted: true);
            var cancel = GhostButton(T("Cancelar", "Cancel")); cancel.Margin = new Thickness(0);
            cancel.Click += (_, _) => CloseAdvisorGuide();
            gate.Children.Add(accept); gate.Children.Add(cancel);
            body.Children.Add(gate);
            FocusAdvisorGuide(close);
            OpenAdvisorLayer();
            return;
        }

        body.Children.Add(SectionLabel(T("Caminho na BIOS", "BIOS path")));
        if (guide is { HasConfirmedPath: true })
        {
            body.Children.Add(BiosTrail(guide.Steps));
            var target = Text(T("Coloque em", "Set it to"), 12, "MutedBrush"); target.Margin = new Thickness(0, 16, 0, 0);
            body.Children.Add(target);
            var value = Text(L(rec.RecommendedValue), 16, "TextBrush", FontWeights.SemiBold, wrap: true); value.Margin = new Thickness(0, 4, 0, 0);
            body.Children.Add(value);
            var source = Text(T("Fonte: ", "Source: ") + guide.Source + T(". Os caminhos variam entre modelos e versões de BIOS.", ". Paths vary between models and BIOS versions."), 13, "MutedBrush", wrap: true);
            source.Margin = new Thickness(0, 12, 0, 0);
            body.Children.Add(source);
            if (guide.Note is { } note) body.Children.Add(Notice(L(note), "Info"));
        }
        else
        {
            body.Children.Add(Notice(T("Localização exata não confirmada para esta versão da BIOS.", "Exact location not confirmed for this BIOS version."), "Warning"));
            if (guide is { OptionNames.Count: > 0 })
            {
                var names = Text(T("Procure por uma destas opções (o nome varia por fabricante): ", "Look for one of these options (the name varies by manufacturer): ") + string.Join(" · ", guide.OptionNames), 13, "TextBrush", wrap: true);
                names.Margin = new Thickness(0, 12, 0, 0);
                body.Children.Add(names);
            }
            var target = Text(T("Valor recomendado: ", "Recommended value: ") + L(rec.RecommendedValue), 14, "TextBrush", FontWeights.SemiBold, wrap: true);
            target.Margin = new Thickness(0, 12, 0, 0);
            body.Children.Add(target);
        }
        // Lido desta BIOS pelo SCEWIN: o nome exato da opção, o valor atual e as opções que ela aceita
        if (rec.BiosValue is { } read)
        {
            var box = Notice(T($"Nesta BIOS a opção se chama \"{read.Question}\" e está em \"{read.Value}\". Opções: {string.Join(" · ", read.Options)}.",
                $"In this BIOS the option is called \"{read.Question}\" and is set to \"{read.Value}\". Options: {string.Join(" · ", read.Options)}."), "Success");
            foreach (var t in ((DockPanel)box.Child).Children.OfType<TextBlock>()) t.Tag = Translator.SystemDataTag;
            body.Children.Add(box);
        }
        var enter = Label(T("Para entrar na BIOS: reinicie e pressione Delete (ou F2) durante a inicialização, ou use \"Reiniciar na BIOS/UEFI\" no topo da página. Salve com F10.",
            "To enter the BIOS: restart and press Delete (or F2) during boot, or use \"Restart into BIOS/UEFI\" at the top of the page. Save with F10."), 13, true);
        enter.Margin = new Thickness(0, 12, 0, 0);
        body.Children.Add(enter);

        body.Children.Add(SectionLabel(T("Como desfazer", "How to undo")));
        body.Children.Add(Text(L(rec.Rollback), 13, "TextBrush", wrap: true));

        var levels = Text(T($"Ganho {LevelName(rec.Gain)} · Risco {LevelName(rec.Risk)} · Impacto térmico {ThermalName(rec.Thermal)}", $"Gain {LevelName(rec.Gain)} · Risk {LevelName(rec.Risk)} · Thermal impact {ThermalName(rec.Thermal)}"), 13, rec.Risk == Level.High ? "WarningBrush" : "MutedBrush", wrap: true);
        levels.VerticalAlignment = VerticalAlignment.Center;
        var footer = new DockPanel { Margin = new Thickness(0, 24, 0, 0) };
        var done = SecondaryButton(Glyphs.Check, T("Fechar", "Close")); done.Margin = new Thickness(16, 0, 0, 0);
        done.Click += (_, _) => CloseAdvisorGuide();
        DockPanel.SetDock(done, Dock.Right); footer.Children.Add(done);
        footer.Children.Add(levels);
        body.Children.Add(footer);
        FocusAdvisorGuide(close);
        OpenAdvisorLayer();
    }

    /// <summary>Foca o botão de fechar depois de o guia aparecer (antes disso ele ainda não recebe foco).</summary>
    private void FocusAdvisorGuide(Button close) =>
        Dispatcher.BeginInvoke(() => { if (IsActive && AdvisorLayer.Visibility == Visibility.Visible) close.Focus(); }, System.Windows.Threading.DispatcherPriority.Input);

    private static TextBlock SectionLabel(string text)
    {
        var t = Text(text, 14, "TextBrush", FontWeights.SemiBold, wrap: true);
        t.Margin = new Thickness(0, 20, 0, 8);
        return t;
    }

    /// <summary>
    /// Caminho dos menus como trilha: "Advanced › CPU Configuration › Hyper-Threading". Quebra de linha quando não cabe e o
    /// último item (a opção a mudar) fica mais forte.
    /// </summary>
    private static Border BiosTrail(IReadOnlyList<string> steps)
    {
        var trail = new WrapPanel();
        for (var i = 0; i < steps.Count; i++)
        {
            var last = i == steps.Count - 1;
            var part = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
            if (i > 0) { var arrow = GlyphIcon(Glyphs.ChevronRight, 12, "MutedBrush"); arrow.Margin = new Thickness(8, 0, 8, 0); part.Children.Add(arrow); }
            var t = Text(steps[i], 14, last ? "TextBrush" : "TextSecondaryBrush", last ? FontWeights.SemiBold : FontWeights.Normal, wrap: true);
            t.MaxWidth = 520; t.Tag = Translator.SystemDataTag;
            part.Children.Add(t);
            trail.Children.Add(part);
        }
        System.Windows.Automation.AutomationProperties.SetName(trail, string.Join(" > ", steps));
        var box = new Border { Child = trail, Padding = new Thickness(16, 10, 16, 10) };
        box.SetResourceReference(Border.CornerRadiusProperty, "InsetRadius");
        box.SetResourceReference(Border.BackgroundProperty, "CardInsetBrush");
        return box;
    }

    private void OpenAdvisorLayer()
    {
        AdvisorLayer.Visibility = Visibility.Visible;
        PreviewKeyDown -= AdvisorLayerKey;
        PreviewKeyDown += AdvisorLayerKey;
    }

    private void AdvisorLayerKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && AdvisorLayer.Visibility == Visibility.Visible) { CloseAdvisorGuide(); e.Handled = true; }
    }

    private void CloseAdvisorGuide()
    {
        AdvisorLayer.Visibility = Visibility.Collapsed;
        if (_advisorGuideOpener is UIElement { IsVisible: true } opener) opener.Focus();
        _advisorGuideOpener = null;
        AdvisorLayer.Children.Clear();
        PreviewKeyDown -= AdvisorLayerKey;
    }
}
