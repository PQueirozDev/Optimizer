using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Pontos de restauração: criar, listar e restaurar (e os componentes de lista usados pelas páginas de manutenção).</summary>
public partial class MainWindow
{
    // ================= Pontos de restauração =================
    private void ShowRestorePoints()
    {
        PageTitle.Text = "Pontos de restauração";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();

        // Criar
        var create = new StackPanel();
        create.Children.Add(SectionHeader("Criar ponto de restauração", "Um retrato das configurações do Windows para voltar caso algo dê errado."));
        var name = LabeledBox("Nome", "Ex.: Antes de otimizar");
        var description = LabeledBox("Descrição (opcional)", "O que você vai mudar");
        var tags = LabeledBox("Etiquetas (separadas por vírgula)", "Ex.: drivers, jogos");
        var fields = Responsive(new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, -12, 0) }, 260, 3);
        fields.Children.Add(name.Host); fields.Children.Add(description.Host); fields.Children.Add(tags.Host);
        create.Children.Add(fields);
        var colorRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var colorLabel = Text("Cor", 13, "MutedBrush"); colorLabel.Margin = new Thickness(0, 0, 8, 0); colorLabel.VerticalAlignment = VerticalAlignment.Center;
        colorRow.Children.Add(colorLabel);
        var color = "Accent";
        foreach (var (tone, colorName) in new[] { ("Accent", "Destaque"), ("Info", "Neutra"), ("Success", "Verde"), ("Warning", "Amarela"), ("Danger", "Vermelha") })
        {
            var swatch = new RadioButton { IsChecked = tone == color, ToolTip = Translator.Tr(colorName) };
            swatch.SetResourceReference(StyleProperty, "SwatchRadio");
            swatch.SetResourceReference(BackgroundProperty, tone + "Brush");
            System.Windows.Automation.AutomationProperties.SetName(swatch, Translator.Tr(colorName));
            swatch.Checked += (_, _) => color = tone;
            colorRow.Children.Add(swatch);
        }
        var createBtn = IconButton(Glyphs.Add, "Criar ponto", primary: true);
        createBtn.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(name.Box.Text)) { ShowToast("Ponto de restauração", "Dê um nome antes de criar.", "Warning"); return; }
            var tagList = tags.Box.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var created = false;
            SetBusy(createBtn, true);
            try { created = await ExecuteTrackedAsync("Criando ponto de restauração", async _ => await new RestorePointService(_log).CreateAsync(name.Box.Text, description.Box.Text, tagList, color)); }
            finally { SetBusy(createBtn, false); }
            if (created && _currentPage == "restore") ShowRestorePoints();
        };
        createBtn.Margin = new Thickness(0);
        var actions = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
        DockPanel.SetDock(createBtn, Dock.Right); actions.Children.Add(createBtn); actions.Children.Add(colorRow);
        create.Children.Add(actions);
        var why = Text("Restaurar volta o registro, os drivers e os arquivos do Windows ao estado do ponto, inclusive depois de ajustes deste app. Não recupera arquivos pessoais apagados.", 13, "MutedBrush", wrap: true);
        why.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0); why.MaxWidth = 640; why.HorizontalAlignment = HorizontalAlignment.Left;
        create.Children.Add(why);
        root.Children.Add(HomeCard(create));

        // Catálogo
        var title = GroupTitle("Pontos existentes neste PC"); title.Margin = new Thickness(0, AppearanceService.Space(24), 0, AppearanceService.Space(12));
        root.Children.Add(title);
        var list = new StackPanel();
        root.Children.Add(list);
        _ = FillRestoreCatalogAsync(list);

        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    private (Grid Host, TextBox Box) LabeledBox(string label, string placeholder)
    {
        var host = new Grid { Margin = new Thickness(0, 0, 12, 10) };
        host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var l = Label(label, 12, true); l.Margin = new Thickness(0, 0, 0, 6);
        host.Children.Add(l);
        var box = new TextBox();
        QrzUi.SetHint(box, placeholder);
        System.Windows.Automation.AutomationProperties.SetName(box, Translator.Tr(label));
        Grid.SetRow(box, 1); host.Children.Add(box);
        return (host, box);
    }

    private async Task FillRestoreCatalogAsync(StackPanel list)
    {
        list.Children.Clear();
        list.Children.Add(LoadingRows("Lendo os pontos de restauração...", 3));
        IReadOnlyList<RestorePoint> points;
        try { points = await RestorePointService.ListAsync(); }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or System.Text.Json.JsonException)
        {
            list.Children.Clear();
            list.Children.Add(ErrorState("Não foi possível ler os pontos de restauração", ex.Message, () => _ = FillRestoreCatalogAsync(list)));
            return;
        }
        list.Children.Clear();
        if (points.Count == 0) { list.Children.Add(HomeCard(EmptyState(Glyphs.Restore2, "Nenhum ponto de restauração ainda", "Crie o primeiro acima. A proteção do sistema é ativada automaticamente no disco do Windows."))); return; }
        list.Children.Add(RowList(points.Select(RestorePointRow)));
    }

    private Grid RestorePointRow(RestorePoint p)
    {
        var restore = IconButton(Glyphs.Undo, "Restaurar");
        restore.Click += async (_, _) =>
        {
            if (Msg($"Restaurar o sistema para \"{p.Description}\"?\n\nO PC vai reiniciar agora para concluir. Salve seus trabalhos antes.", "Restaurar sistema", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            SetBusy(restore, true);
            try { await ExecuteTrackedAsync("Restaurando o sistema", async _ => await new RestorePointService(_log).RestoreAsync(p.Sequence)); }
            finally { SetBusy(restore, false); }
        };
        var row = BenchRow(null, p.Description, $"{p.CreatedAt:dd/MM/yyyy HH:mm} · nº {p.Sequence}", restore);
        var bar = new Border { Width = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 2, 16, 2) };
        bar.SetResourceReference(Border.BackgroundProperty, p.Color + "Brush");
        row.Children.Insert(0, bar);
        var texts = row.Children.OfType<StackPanel>().First();
        foreach (var line in texts.Children.OfType<TextBlock>()) line.Tag = Translator.SystemDataTag;
        if (p.Tags.Any())
        {
            var tags = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var tag in p.Tags) { var pill = Pill(tag, p.Color); pill.Margin = new Thickness(0, 0, 6, 0); ((TextBlock)pill.Child).Tag = Translator.SystemDataTag; tags.Children.Add(pill); }
            texts.Children.Add(tags);
        }
        return row;
    }

    private Border ListRow(UIElement content)
    {
        var border = new Border { Child = content, Padding = new Thickness(16, 12, 16, 12), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 8) };
        border.SetResourceReference(Border.BackgroundProperty, "CardInsetBrush");
        border.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");
        return border;
    }

    /// <summary>Estado vazio padrão: ícone, título e explicação centralizados.</summary>
    private StackPanel EmptyState(string glyph, string title, string detail)
    {
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 16) };
        var chip = IconChip(glyph, "Accent", 48); chip.Margin = new Thickness(0, 0, 0, 12);
        panel.Children.Add(chip);
        var t = Label(title, 14); t.FontWeight = FontWeights.SemiBold; t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 0, 0, 4);
        panel.Children.Add(t);
        var d = Label(detail, 12, true); d.HorizontalAlignment = HorizontalAlignment.Center; d.TextAlignment = TextAlignment.Center; d.MaxWidth = 460;
        panel.Children.Add(d);
        return panel;
    }
}
