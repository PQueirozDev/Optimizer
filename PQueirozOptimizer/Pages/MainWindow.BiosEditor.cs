using System.IO;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Editor de BIOS pelo SCEWIN: leitura, busca, recomendações, gravação dos itens alterados e restauração.</summary>
public partial class MainWindow
{
    private List<BiosSetting>? _biosSettings;
    private string _biosSearch = "";
    private string _biosFilter = "recomendados";
    private BiosService? _bios;
    private BiosService Bios => _bios ??= new BiosService(_log);

    // Atualiza botões e contagens da página quando um valor muda, sem redesenhar a lista
    private Action? _biosChangedUi;

    private Border BiosEditorCard()
    {
        _biosChangedUi = null;
        var root = new StackPanel();
        var panel = new StackPanel();
        var tool = BiosService.ToolPath();
        panel.Children.Add(GamesHead("Editor de BIOS (SCEWIN)",
            "Lê e grava as configurações da BIOS pelo Windows com o SCEWIN, a ferramenta oficial da AMI. A primeira leitura é guardada como cópia original e só os itens que você alterar são gravados. Funciona em placas com BIOS AMI (ASUS, MSI, Gigabyte, ASRock e a maioria das outras).",
            Pill(tool is null ? "SCEWIN não configurado" : _biosSettings is null ? "Pronto para ler" : $"{_biosSettings.Count} configurações", tool is null ? "Warning" : "Success")));

        // Placa-mãe e processador detectados (como no Paragon), aviso de notebook e passos da fabricante
        var board = BiosService.ReadBoard();
        var hardware = HomeGrid(180);
        hardware.AllowedColumns = null; hardware.MaxColumns = 3; hardware.ColumnGap = 24; hardware.Margin = new Thickness(0, 16, 0, 0);
        foreach (var (label, value) in new[] { ("Placa-mãe", $"{board.Manufacturer} {board.Model}".Trim()), ("Processador", board.Cpu), ("Versão da BIOS", board.BiosVersion) })
            hardware.Children.Add(AdvisorFact(label, string.IsNullOrWhiteSpace(value) ? null : value, null));
        panel.Children.Add(hardware);
        panel.Children.Add(Notice("Mude apenas o que você conhece. Se o PC não iniciar depois de gravar, limpe a CMOS (botão Clear CMOS ou retirando a bateria da placa-mãe por alguns minutos) para voltar ao padrão de fábrica.", "Warning"));
        if (PowerModeService.GetSource().HasBattery)
            panel.Children.Add(Notice("Notebook detectado: os ajustes de BIOS são pensados para desktops. Em notebooks a fabricante costuma travar a BIOS, e mudanças de energia podem reduzir a bateria e aumentar a temperatura.", "Warning"));
        if (BiosService.ManufacturerInstructions(board) is { } instructions)
        {
            var steps = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            var title = Text(instructions.Title, 14, "TextBrush", FontWeights.SemiBold, wrap: true); title.Margin = new Thickness(0, 0, 0, 6);
            steps.Children.Add(title);
            for (var i = 0; i < instructions.Steps.Length; i++)
            {
                var step = Text($"{i + 1}. {instructions.Steps[i]}", 13, "TextSecondaryBrush", wrap: true); step.Margin = new Thickness(0, 0, 0, 4);
                steps.Children.Add(step);
            }
            panel.Children.Add(steps);
        }

        var actions = new WrapPanel { Margin = new Thickness(0, 16, 0, -8) };
        void Act(Button button) { button.Margin = new Thickness(0, 0, 8, 8); actions.Children.Add(button); }
        var choose = tool is null ? IconButton(Glyphs.Folder, "Escolher SCEWIN_64.exe", primary: true) : GhostButton("Trocar SCEWIN", Glyphs.Folder);
        choose.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "SCEWIN (SCEWIN_64.exe)|SCEWIN*.exe", Title = Tr("Escolha o SCEWIN_64.exe (deixe o amifldrv64.sys na mesma pasta)") };
            if (dialog.ShowDialog(this) != true) return;
            try { BiosService.SetToolPath(dialog.FileName); ShowBios(); }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException) { ShowToast("SCEWIN", ex.Message, "Danger"); }
        };
        if (tool != null)
        {
            var read = IconButton(Glyphs.Download, _biosSettings is null ? "Ler configurações da BIOS" : "Ler de novo", primary: _biosSettings is null);
            read.Click += async (_, _) =>
            {
                SetBusy(read, true);
                try { await ExecuteTrackedAsync("Lendo a BIOS pelo SCEWIN", async _ => _biosSettings = await Bios.ExportAsync()); }
                finally { SetBusy(read, false); }
                if (_currentPage == "bios") ShowBios();
            };
            Act(read);
            if (File.Exists(BiosService.OriginalPath))
            {
                var restore = DangerButton(Glyphs.Undo, "Restaurar original");
                restore.Click += async (_, _) =>
                {
                    if (Msg("Gravar de volta na BIOS a cópia original feita na primeira leitura? Vale após reiniciar.", "Restaurar BIOS", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    if (!await ExecuteTrackedAsync("Restaurando a BIOS original", async _ => await Bios.RestoreOriginalAsync())) return;
                    _biosSettings = null;
                    OfferRestart();
                };
                Act(restore);
            }
        }
        Act(choose);
        panel.Children.Add(actions);
        var card = Surface(panel); card.Margin = new Thickness(0, 0, 0, _biosSettings is null ? 0 : AppearanceService.Space(24));
        root.Children.Add(card);

        if (_biosSettings != null)
        {
            root.Children.Add(Mark(BiosGroupsPanel(), "bios.groups"));
            root.Children.Add(BiosSettingsList());
            ShowBiosChangedCount(status: false);
        }
        return new Border { Child = root };
    }

    /// <summary>Só um botão principal por vez: marcar os grupos enquanto nada mudou, gravar depois disso.</summary>
    private void BiosPrimary(Button button, bool primary)
    {
        if (primary) Primary(button);
        else button.SetResourceReference(StyleProperty, "SecondaryButton");
    }

    private UIElement BiosSettingsList()
    {
        var settings = _biosSettings!;
        var host = GamesSection(GroupTitle("Todas as configurações"));

        var recommend = IconButton(Glyphs.Lightning, "Aplicar recomendados");
        recommend.Click += (_, _) =>
        {
            var n = BiosService.ApplyRecommendations(settings);
            ShowToast("BIOS", n == 0 ? "As recomendações já estão aplicadas (ou não existem nesta BIOS)." : $"{n} configuração(ões) marcadas. Revise e grave.", n == 0 ? "Info" : "Success");
            _biosFilter = "alterados";
            KeepScroll(ShowBios);
        };
        var write = IconButton(Glyphs.Check, "Gravar alterações");
        write.Click += async (_, _) =>
        {
            var lines = string.Join("\n", settings.Where(s => s.Changed).Select(s => $"• {s.Question}: {s.SelectedLabel}"));
            if (Msg(L($"Gravar na BIOS?\n\n{lines}\n\nAs mudanças valem depois de reiniciar.", $"Write to the BIOS?\n\n{lines}\n\nChanges take effect after restart."), "Gravar na BIOS", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (!await ExecuteTrackedAsync("Gravando na BIOS", async _ => await Bios.ImportChangesAsync(settings))) return;
            _biosSettings = null;
            OfferRestart();
        };
        var summary = Text("", 13, "TextSecondaryBrush", wrap: true); summary.VerticalAlignment = VerticalAlignment.Center;
        var bar = ActionBar(summary, recommend, write); bar.Margin = new Thickness(0, 0, 0, 12);
        host.Children.Add(bar);

        var filters = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        void Filters()
        {
            filters.Children.Clear();
            foreach (var (id, title) in new[] { ("recomendados", "Recomendados"), ("alterados", "Alterados"), ("todos", "Todas") })
            {
                var count = id switch { "recomendados" => settings.Count(s => BiosService.RecommendationFor(s) != null), "alterados" => settings.Count(s => s.Changed), _ => settings.Count };
                filters.Children.Add(GamesChip($"{Tr(title)} · {count}", _biosFilter == id, () => { _biosFilter = id; KeepScroll(ShowBios); }));
            }
        }
        _biosChangedUi += () =>
        {
            var changed = settings.Count(s => s.Changed);
            ((TextBlock)((StackPanel)write.Content).Children[1]).Text = changed == 0 ? L("Gravar alterações", "Write changes") : L($"Gravar {changed} alteração(ões)", $"Write {changed} change(s)");
            write.IsEnabled = changed > 0;
            BiosPrimary(write, changed > 0);
            summary.Text = changed == 0 ? Tr("Altere uma opção para gravá-la.") : Tr("Só os itens alterados serão gravados.");
            Filters();
        };
        var list = new StackPanel();
        var search = GamesSearch(_biosSearch, "Buscar configuração…", text => { _biosSearch = text; Render(); });
        search.Width = 260; search.HorizontalAlignment = HorizontalAlignment.Left;
        var tools = GamesSplit(filters, search, 620, 12, 0, 8); tools.Margin = new Thickness(0, 0, 0, 12);
        host.Children.Add(tools);

        host.Children.Add(list);
        void Render()
        {
            list.Children.Clear();
            var query = _biosSearch.Trim();
            var visible = settings.Where(s => _biosFilter switch { "recomendados" => BiosService.RecommendationFor(s) != null, "alterados" => s.Changed, _ => true })
                .Where(s => query.Length == 0 || s.Question.Contains(query, StringComparison.OrdinalIgnoreCase) || s.Help.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (visible.Count == 0) { list.Children.Add(RowList(new UIElement[] { BenchRow(null, _biosFilter == "recomendados" ? "Nenhuma das configurações recomendadas existe nesta BIOS." : "Nada encontrado.", null) })); return; }
            // A BIOS pode ter mais de mil itens: mostra os primeiros e pede para refinar a busca
            list.Children.Add(RowList(visible.Take(120).Select(s => (UIElement)BiosRow(s))));
            if (visible.Count > 120) { var more = Text($"Mostrando 120 de {visible.Count}. Refine a busca para ver as outras.", 13, "MutedBrush", wrap: true); more.Margin = new Thickness(0, 12, 0, 0); list.Children.Add(more); }
        }
        Render();
        return host;
    }

    /// <summary>Uma configuração da BIOS: nome e motivo à esquerda, o valor à direita; "Alterado" aparece assim que muda.</summary>
    private Grid BiosRow(BiosSetting s)
    {
        var recommendation = BiosService.RecommendationFor(s);
        var changed = Pill("Alterado", "Warning");
        void Sync() => changed.Visibility = s.Changed ? Visibility.Visible : Visibility.Collapsed;
        FrameworkElement editor;
        if (s.Options.Count > 0)
        {
            var combo = new ComboBox { Width = 200 };
            foreach (var o in s.Options) combo.Items.Add(new TextBlock { Text = o.Label, Tag = Translator.SystemDataTag });
            combo.SelectedIndex = s.SelectedIndex;
            combo.SelectionChanged += (_, _) => { s.SelectedIndex = combo.SelectedIndex; Sync(); ShowBiosChangedCount(); };
            editor = combo;
        }
        else
        {
            var box = new TextBox { Width = 120, Text = s.NumericValue ?? "" };
            box.TextChanged += (_, _) => { s.NumericValue = box.Text.Trim(); Sync(); ShowBiosChangedCount(); };
            editor = box;
        }
        System.Windows.Automation.AutomationProperties.SetName(editor, s.Question);
        Sync();
        var side = new List<FrameworkElement> { changed };
        // No filtro "Recomendados" todas são: o selo só ajuda nas outras listas
        if (recommendation != null && _biosFilter != "recomendados") side.Add(Pill("Recomendado", "Success"));
        side.Add(editor);
        var help = recommendation?.Why ?? s.Help;
        var row = GamesData(BenchRow(null, s.Question, help, side.ToArray()), detailToo: recommendation is null);
        if (row.Children.OfType<StackPanel>().First().Children.OfType<TextBlock>().Skip(1).FirstOrDefault() is { } text)
        {
            // Ajuda longa da BIOS: duas linhas aqui, o texto inteiro na dica
            text.MaxHeight = 36; text.TextTrimming = TextTrimming.CharacterEllipsis; text.ToolTip = help;
        }
        return row;
    }

    /// <summary>Aviso em bloco: ícone no tom do estado e texto na cor normal, legível nos dois temas.</summary>
    private Border Notice(string text, string tone)
    {
        var dock = new DockPanel();
        var icon = GlyphIcon(tone switch { "Success" => Glyphs.Check, "Info" => Glyphs.Info, _ => Glyphs.Warning }, 16, tone + "Brush");
        icon.VerticalAlignment = VerticalAlignment.Top; icon.Margin = new Thickness(0, 1, 10, 0);
        dock.Children.Add(icon);
        var label = Text(text, 13, "TextBrush", wrap: true); label.LineHeight = 19;
        dock.Children.Add(label);
        var box = new Border { Child = dock, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 12, 0, 0) };
        box.SetResourceReference(Border.CornerRadiusProperty, "InsetRadius");
        box.SetResourceReference(Border.BackgroundProperty, tone + "SoftBrush");
        return box;
    }

    private readonly HashSet<string> _biosGroupsSelected = BiosService.Groups.Where(g => g.Default).Select(g => g.Id).ToHashSet();

    /// <summary>Grupos de BIOS: ligado = o app vai modificar, com o valor atual e o novo de cada item encontrado.</summary>
    private StackPanel BiosGroupsPanel()
    {
        var settings = _biosSettings!;
        var host = GamesSection(SectionHeader("Grupos de ajustes", "Escolha o que o app vai modificar. Grupos que não existem nesta BIOS aparecem desativados.", "bios-groups"));
        var rows = new List<UIElement>();
        foreach (var group in BiosService.Groups)
        {
            var matches = BiosService.GroupMatches(settings, group);
            var pending = matches.Count(m => m.Setting.SelectedIndex != m.Target);
            var check = new CheckBox { IsChecked = matches.Count > 0 && _biosGroupsSelected.Contains(group.Id), IsEnabled = matches.Count > 0 };
            var detail = group.Description + (matches.Count == 0 ? "\nNão encontrado nesta BIOS." :
                "\n" + string.Join("\n", matches.Select(m => $"• {m.Setting.Question}: {m.Setting.SelectedLabel} → {m.Setting.Options[m.Target].Label}")));
            // Selo só para o que foge do normal; ligado ou desligado já está no interruptor
            var badge = matches.Count == 0 ? Pill("Indisponível", "Muted") : pending == 0 ? Pill("Já aplicado", "Success") : null;
            check.Checked += (_, _) => _biosGroupsSelected.Add(group.Id);
            check.Unchecked += (_, _) => _biosGroupsSelected.Remove(group.Id);
            rows.Add(GamesSwitchRow(check, group.Title, detail, badge));
        }
        host.Children.Add(RowList(rows));
        var apply = IconButton(Glyphs.Check, "Marcar grupos selecionados");
        _biosChangedUi += () => BiosPrimary(apply, !settings.Any(s => s.Changed));
        apply.Click += (_, _) =>
        {
            var n = BiosService.ApplyGroups(settings, _biosGroupsSelected);
            ShowToast("BIOS", n == 0 ? "Os grupos escolhidos já estão aplicados." : $"{n} configuração(ões) marcadas. Revise em Alterados e grave.", n == 0 ? "Info" : "Success");
            _biosFilter = "alterados";
            KeepScroll(ShowBios);
        };
        var summary = Label("Nada é gravado até você clicar em Gravar alterações.", 12, true);
        summary.Margin = new Thickness(0); summary.VerticalAlignment = VerticalAlignment.Center;
        var foot = ActionBar(summary, apply); foot.Margin = new Thickness(0, 12, 0, 0);
        host.Children.Add(foot);
        return host;
    }

    private void ShowBiosChangedCount(bool status = true)
    {
        _biosChangedUi?.Invoke();
        if (!status) return;
        var n = _biosSettings?.Count(s => s.Changed) ?? 0;
        OperationStatus.Text = n == 0 ? "Nenhuma alteração pendente na BIOS." : $"{n} alteração(ões) pendente(s) na BIOS. Clique em Gravar para salvar.";
    }

    private void OfferRestart()
    {
        if (_currentPage == "bios") ShowBios();
        if (Msg("Reiniciar agora para aplicar as mudanças na BIOS?", "BIOS", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown.exe", "/r /t 5") { UseShellExecute = true, CreateNoWindow = true }); }
            catch (System.ComponentModel.Win32Exception ex) { ShowToast("BIOS", ex.Message, "Danger"); }
        }
    }
}
