using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Text.RegularExpressions;
using System.Windows.Media;
using PQueirozOptimizer.Services;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Engine;

namespace PQueirozOptimizer;

/// <summary>
/// Histórico: o backup pendente (com Desfazer por ajuste), a linha do tempo por dia com tudo o que o app mudou e o
/// registro de atividade.
/// </summary>
public partial class MainWindow
{
    private void History_Click(object sender, RoutedEventArgs e) => NavigateTo("history");

    /// <summary>
    /// Avisa, na abertura, que uma otimização começou e o app fechou antes de ela terminar. Os itens já
    /// aplicados estão no backup (gravado antes de cada mudança); o usuário decide se confere ou reverte.
    /// </summary>
    private void ShowInterruptedOperationNotice()
    {
        if (OperationJournal.Default.FindInterrupted() is not { } entry) return;
        var name = entry.Operation switch
        {
            "padrao" => "Versão Padrão",
            "reverter" => "Reversão da otimização",
            _ => OperationTitles.GetValueOrDefault(entry.Operation, "Otimização"),
        };
        _log.Write("WARN", $"Operação interrompida detectada: {name} (iniciada em {entry.StartedAtUtc.ToLocalTime():dd/MM/yyyy HH:mm})");
        OperationJournal.Default.Acknowledge();
        if (Msg($"A operação \"{name}\", iniciada em {entry.StartedAtUtc.ToLocalTime():dd/MM/yyyy HH:mm}, não terminou: o Qrztweaks fechou durante a execução.\n\nO que foi aplicado até ali tem backup. Abrir o Histórico para conferir ou reverter?",
                "Operação interrompida", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.Yes) == MessageBoxResult.Yes)
            NavigateTo("history");
    }

    /// <summary>Linha de um ajuste no backup pendente: nome, itens alterados e o botão Desfazer.</summary>
    private Grid BackupStepRow(string? step, JsonElement[] items)
    {
        // Item malformado no backup não pode derrubar o painel inteiro (e esconder o Desfazer dos outros)
        static string? TypeOf(JsonElement i) => i.ValueKind == JsonValueKind.Object && i.TryGetProperty("Tipo", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        var changed = new List<string>(); var permanent = new List<string>();
        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var type = TypeOf(item);
            var detail = item.TryGetProperty("Nome", out var n) ? n.ToString() : item.TryGetProperty("Descricao", out var d) ? d.ToString() : type ?? "";
            // Tarefas agendadas: mostra só o nome final (\Microsoft\Windows\...\Nome)
            if (type == "TarefaAgendada") detail = detail.Split('\\', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? detail;
            // Irreversíveis: mostra só o resumo antes do parêntese
            if (type == "Irreversivel" && detail.IndexOf('(') is > 0 and var cut) detail = detail[..cut].Trim();
            if (type == "PlanoEnergia") detail = "Plano de energia";
            if (detail.Length > 0) (type == "Irreversivel" ? permanent : changed).Add(Tr(detail));
        }
        var actions = Array.Empty<FrameworkElement>();
        if (step != null && items.Any(i => TypeOf(i) != "Irreversivel"))
        {
            var undo = HistoryButton("Desfazer", step);
            undo.Click += async (_, _) => await RunLiveAsync("reverter", new[] { step });
            actions = new FrameworkElement[] { undo };
        }
        var row = BenchRow(null, step ?? "Ajustes de versões anteriores", null, actions);
        var texts = row.Children.OfType<StackPanel>().First();
        void Line(string text, string brush) { var line = HomeText(text, 13, brush, wrap: true); line.Margin = new Thickness(0, 2, 0, 0); texts.Children.Add(line); }
        if (step is null) Line(Tr("Feitos antes do backup por ajuste; voltam todos juntos com \"Restaurar configurações\"."), "TextSecondaryBrush");
        if (changed.Count > 0) Line(string.Join(" · ", changed.Distinct()), "MutedBrush");
        if (permanent.Count > 0) Line(Tr("Não reversível") + ": " + string.Join(" · ", permanent.Distinct()), "WarningBrush");
        return row;
    }

    /// <summary>Botão das linhas do Histórico: todos com a mesma largura, para a coluna ficar alinhada.</summary>
    private static Button HistoryButton(string text, string target)
    {
        var button = new Button { Content = text, MinWidth = 104, HorizontalContentAlignment = HorizontalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(button, Tr(text) + ": " + Tr(target));
        return button;
    }

    /// <summary>Um acontecimento da linha do tempo. <paramref name="At"/> nulo = o app não guardou a data.</summary>
    private sealed record HistoryEvent(DateTime? At, Func<UIElement> Row);

    /// <summary>Linha do tempo: hora à esquerda, o que mudou no meio e a ação alinhada à direita.</summary>
    private static UIElement HistoryRow(DateTime? at, string title, string detail, string detailBrush, params FrameworkElement[] right)
    {
        var row = HomeAsData(BenchRow(null, title, detail, right));
        if (detailBrush != "MutedBrush" && row.Children.OfType<StackPanel>().First().Children.OfType<TextBlock>().ElementAtOrDefault(1) is { } line) line.SetResourceReference(TextBlock.ForegroundProperty, detailBrush);
        if (at is not { } time) return row;
        var dock = new DockPanel();
        var hour = HomeText(time.ToString("HH:mm", CultureInfo.CurrentCulture), 13, "MutedBrush", mono: true);
        hour.Width = 56; hour.VerticalAlignment = VerticalAlignment.Top; hour.Margin = new Thickness(0, AppearanceService.Space(12) + 1, 0, 0);
        DockPanel.SetDock(hour, Dock.Left); dock.Children.Add(hour);
        dock.Children.Add(row);
        return dock;
    }

    private static string HistoryDay(DateTime day) =>
        day == DateTime.Today ? Tr("Hoje") : day == DateTime.Today.AddDays(-1) ? Tr("Ontem") : day.ToString("dd/MM/yyyy", CultureInfo.CurrentCulture);

    /// <summary>O backup que ainda dá para desfazer: um resumo com "Restaurar configurações" e uma linha por ajuste.</summary>
    private Border PendingBackupCard(string latest)
    {
        try
        {
            if (File.Exists(latest))
            {
                using var json = JsonDocument.Parse(File.ReadAllText(latest));
                var items = json.RootElement.GetProperty("Itens").EnumerateArray().ToArray();
                var revert = DangerButton(Glyphs.Undo, "Restaurar configurações");
                revert.IsEnabled = items.Length > 0;
                revert.Click += async (_, _) =>
                {
                    // Volta tudo de uma vez: pergunta antes (o "Desfazer" de cada linha mexe só naquele ajuste)
                    if (Msg("Restaurar todas as configurações deste backup? Os ajustes listados voltam ao valor anterior; os itens não reversíveis ficam como estão.", "Restaurar configurações",
                        MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    await RunLiveAsync("reverter");
                };
                var rows = new List<UIElement>
                {
                    BenchRow(Glyphs.Shield, "Backup pendente: " + json.RootElement.GetProperty("Nome").GetString(),
                        $"{json.RootElement.GetProperty("Data").GetString()} · {items.Length} itens registrados", revert),
                };
                // Uma linha por ajuste: o que ele mudou e um botão para desfazer só ele.
                // Backups de versões antigas não sabem de qual ajuste veio cada item e só voltam juntos.
                foreach (var group in items.GroupBy(i => i.ValueKind == JsonValueKind.Object && i.TryGetProperty("Etapa", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null))
                    rows.Add(BackupStepRow(group.Key, group.ToArray()));
                return RowList(rows);
            }
        }
        catch (Exception ex) { return ErrorState("Não foi possível ler o backup", ex.Message, () => NavigateTo("history")); }
        return RowList(new UIElement[] { BenchRow(Glyphs.CheckCircle, "Nenhuma reversão pendente", "Quando você aplicar ajustes, o backup aparecerá aqui para ser restaurado com um clique.") });
    }

    /// <summary>Backups já arquivados (os 10 mais recentes): o que foi aplicado e o que já voltou.</summary>
    private static List<HistoryEvent> ArchivedEvents(string latest, List<string> unread)
    {
        var events = new List<HistoryEvent>();
        try
        {
            if (!Directory.Exists(SnapshotDirectory)) return events;
            foreach (var path in Directory.GetFiles(SnapshotDirectory, "*.json").Where(p => Path.GetFileName(p).StartsWith("historico_") || Path.GetFileName(p).StartsWith("revertido_"))
                .Where(p => !p.Equals(latest, StringComparison.OrdinalIgnoreCase)).OrderByDescending(File.GetLastWriteTime).Take(10))
            {
                try
                {
                    using var archived = JsonDocument.Parse(File.ReadAllText(path));
                    var name = archived.RootElement.GetProperty("Nome").ToString();
                    var written = archived.RootElement.GetProperty("Data").ToString();
                    var reverted = Path.GetFileName(path).StartsWith("revertido_");
                    var at = DateTime.TryParse(written, CultureInfo.GetCultureInfo("pt-BR"), DateTimeStyles.AssumeLocal, out var parsed) ? parsed : File.GetLastWriteTime(path);
                    events.Add(new(at, () => HistoryRow(at, Tr(name), Tr(reverted ? "Aplicado nesta data e já revertido" : "Backup arquivado"), "MutedBrush")));
                }
                // Um arquivo ruim não esconde os outros, mas a página avisa que ele ficou de fora
                catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IOException or UnauthorizedAccessException) { unread.Add(Path.GetFileName(path)); }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { unread.Add(ex.Message); }
        return events;
    }

    /// <summary>Execuções da Otimização inteligente (as 10 mais recentes): objetivo e quantos ajustes o Windows confirmou.</summary>
    private List<HistoryEvent> SmartRunEvents(List<string> unread)
    {
        try
        {
            return SmartHistory.Default.Runs.OrderByDescending(r => r.At).Take(10).Select(run => new HistoryEvent(run.At, () =>
            {
                var summary = Tr($"{run.Verified.Length} de {run.Selected.Length} confirmados");
                var auto = run.Kind == "auto";
                if (run.FreedBytes is > 0 and var freed) summary += " · " + OptFmt("{0} MB liberados", AutoOptimizer.Megabytes(freed));
                var title = auto ? Tr("Otimizar agora") : Tr("Otimização inteligente") + " · " + Tr(GoalTitle(run.Goal));
                if (run.NotVerified.Length == 0) return HistoryRow(run.At, title, summary, "MutedBrush");
                // Os não confirmados ficam a um clique, em vez de escondidos numa dica
                var toggle = HistoryButton("Detalhes", auto ? "Otimizar agora" : "Otimização inteligente");
                var block = new StackPanel();
                block.Children.Add(HistoryRow(run.At, title, summary, "WarningBrush", toggle));
                var list = HomeText(Tr("Não confirmados:") + " " + string.Join(", ", run.NotVerified.Select(id => Tr(AutoOptimizer.NameOf(id)))), 13, "TextSecondaryBrush", wrap: true);
                list.Margin = new Thickness(56, 0, 0, AppearanceService.Space(12)); list.Visibility = Visibility.Collapsed;
                block.Children.Add(list);
                void ShowDetails(bool open)
                {
                    list.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                    var action = Tr(open ? "Ocultar" : "Detalhes");
                    toggle.Content = action;
                    System.Windows.Automation.AutomationProperties.SetName(toggle, action + ": " + Tr(auto ? "Otimizar agora" : "Otimização inteligente"));
                    System.Windows.Automation.AutomationProperties.SetItemStatus(toggle, Tr(open ? "Aberto" : "Fechado"));
                }
                ShowDetails(false);
                toggle.Click += (_, _) => ShowDetails(list.Visibility != Visibility.Visible);
                return block;
            })).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { unread.Add(Tr("Otimização inteligente") + ": " + ex.Message); return new(); }
    }

    /// <summary>O que as páginas do app mudaram por conta própria; o Desfazer abre a página que sabe restaurar cada item.</summary>
    private List<HistoryEvent> AppChangeEvents() => ReadAppChanges(new RegistryTweakStore()).Select(change => new HistoryEvent(change.At, () =>
    {
        // Títulos gravados no backup ficam em português ("Microsoft Edge: ..."): traduz a parte depois do nome do app
        var split = change.Title.IndexOf(": ", StringComparison.Ordinal);
        var shown = split > 0 ? change.Title[..(split + 2)] + Tr(change.Title[(split + 2)..]) : Tr(change.Title);
        var undo = HistoryButton("Desfazer", change.Title);
        undo.ToolTip = Tr("Desfazer em " + change.Where);
        undo.Click += (_, _) => { if (change.Page == "undo") StartUndoAll(); else NavigateTo(change.Page); };
        return HistoryRow(change.At, shown, Tr("Desfazer em " + change.Where), "MutedBrush", undo);
    })).ToList();

    private void ShowHistory()
    {
        PageTitle.Text = "Histórico";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        var latest = Path.Combine(SnapshotDirectory, "ultima_otimizacao.json");
        root.Children.Add(Mark(PendingBackupCard(latest), "history.backup"));
        var undoAll = HistoryButton("Revisar", "Desfazer tudo"); undoAll.Click += (_, _) => StartUndoAll();
        var undoCard = RowList(new UIElement[] { BenchRow(Glyphs.Undo, "Desfazer tudo", "Ajustes do Windows, NVIDIA, monitor e aplicativos de uma vez. Mostra a lista antes.", undoAll) });
        undoCard.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0);
        root.Children.Add(undoCard);

        // Linha do tempo: tudo o que mudou, agrupado por dia (o mais recente primeiro)
        var unread = new List<string>();
        var events = SmartRunEvents(unread).Concat(ArchivedEvents(latest, unread)).Concat(AppChangeEvents()).ToList();
        if (unread.Count > 0)
        {
            var notice = HomeText(Tr("Parte do histórico não pôde ser lida:") + " " + string.Join(" · ", unread), 13, "WarningBrush", wrap: true);
            notice.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0);
            root.Children.Add(notice);
        }
        foreach (var day in events.Where(e => e.At is not null).GroupBy(e => e.At!.Value.Date).OrderByDescending(g => g.Key))
        {
            var heading = GroupTitle(HistoryDay(day.Key));
            heading.Margin = new Thickness(0, AppearanceService.Space(24), 0, AppearanceService.Space(10));
            root.Children.Add(heading);
            root.Children.Add(RowList(day.OrderByDescending(e => e.At).Select(e => e.Row())));
        }
        var undated = events.Where(e => e.At is null).ToList();
        if (undated.Count > 0)
        {
            var heading = GroupTitle("Em vigor, sem data", "O app sabe que estão ligados, mas não quando foram aplicados.");
            heading.Margin = new Thickness(0, AppearanceService.Space(24), 0, AppearanceService.Space(10));
            root.Children.Add(heading);
            root.Children.Add(RowList(undated.Select(e => e.Row())));
        }

        var activityPanel = new StackPanel();
        var activityHead = new DockPanel();
        var export = IconButton(Glyphs.Download, "Exportar");
        export.Margin = new Thickness(12, 0, 0, 0);
        export.VerticalAlignment = VerticalAlignment.Top;
        export.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { FileName = "qrztweaks-atividade.log", Filter = "Log (*.log)|*.log" };
            if (dialog.ShowDialog(this) == true)
            {
                try { _log.ExportRedacted(dialog.FileName); OperationStatus.Text = "Atividade exportada (sem nome de usuário, do PC, e-mails ou chaves)."; }
                catch (Exception ex) { OperationStatus.Text = ex.Message; }
            }
        };
        DockPanel.SetDock(export, Dock.Right); activityHead.Children.Add(export);
        activityHead.Children.Add(SectionHeader("Registro de atividade", "Tudo o que o aplicativo executou, incluindo falhas."));
        activityPanel.Children.Add(activityHead);
        var logTools = new DockPanel { Margin = new Thickness(0, 8, 0, 10) };
        var logSearch = new TextBox { MinWidth = 100, Height = 36, Padding = new Thickness(12, 7, 12, 7), ToolTip = Tr("Buscar na atividade") };
        System.Windows.Automation.AutomationProperties.SetName(logSearch, Translator.Tr("Buscar na atividade"));
        var logHint = Text("Buscar na atividade", 13, "MutedBrush");
        logHint.IsHitTestVisible = false; logHint.VerticalAlignment = VerticalAlignment.Center; logHint.Margin = new Thickness(15, 0, 0, 0);
        logSearch.TextChanged += (_, _) => logHint.Visibility = logSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var logFilter = new ComboBox { Width = 140, Height = 36, Margin = new Thickness(8, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(logFilter, Tr("Filtrar por resultado"));
        foreach (var option in new[] { "Todos", "Sucesso", "Avisos", "Erros", "Informações" }) logFilter.Items.Add(option);
        logFilter.SelectedIndex = 0;
        DockPanel.SetDock(logFilter, Dock.Right);
        logTools.Children.Add(logFilter); logTools.Children.Add(new Grid { Children = { logSearch, logHint } });
        activityPanel.Children.Add(logTools);
        var logRows = new ListBox { Height = 320, BorderThickness = new Thickness(0), Background = Brushes.Transparent };
        VirtualizingPanel.SetIsVirtualizing(logRows, true);
        VirtualizingPanel.SetVirtualizationMode(logRows, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(logRows, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(logRows, ScrollBarVisibility.Disabled);
        var itemStyle = new Style(typeof(ListBoxItem), (Style)FindResource(typeof(ListBoxItem)));
        itemStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(6, 0, 6, 0)));
        // Sem nome próprio, o leitor de tela leria o nome do tipo em cada linha
        itemStyle.Setters.Add(new Setter(System.Windows.Automation.AutomationProperties.NameProperty, new System.Windows.Data.Binding(nameof(ActivityEntry.Message))));
        logRows.ItemContainerStyle = itemStyle;
        logRows.ItemTemplate = (DataTemplate)System.Windows.Markup.XamlReader.Parse("""
            <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                          xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
              <!-- Linha do tempo: uma linha vertical contínua e um ponto colorido por registro (cor = resultado) -->
              <Grid ToolTip="{Binding Raw}">
                <Grid.ColumnDefinitions><ColumnDefinition Width="24"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
                <Rectangle Width="1" Fill="{DynamicResource BorderBrush}" HorizontalAlignment="Center"/>
                <Ellipse x:Name="dot" Width="11" Height="11" Fill="{DynamicResource MutedBrush}" Stroke="{DynamicResource SurfaceBrush}" StrokeThickness="2"
                         HorizontalAlignment="Center" VerticalAlignment="Top" Margin="0,3,0,0"/>
                <StackPanel Grid.Column="1" Margin="8,0,0,14">
                  <TextBlock Text="{Binding Heading}" FontSize="12" Foreground="{DynamicResource MutedBrush}" Margin="0,0,0,3"/>
                  <TextBlock Text="{Binding Message}" FontSize="13" Foreground="{DynamicResource TextBrush}" TextWrapping="Wrap"/>
                </StackPanel>
              </Grid>
              <DataTemplate.Triggers>
                <DataTrigger Binding="{Binding Level}" Value="ERROR"><Setter TargetName="dot" Property="Fill" Value="{DynamicResource DangerBrush}"/></DataTrigger>
                <DataTrigger Binding="{Binding Level}" Value="WARN"><Setter TargetName="dot" Property="Fill" Value="{DynamicResource WarningBrush}"/></DataTrigger>
                <DataTrigger Binding="{Binding Level}" Value="SUCCESS"><Setter TargetName="dot" Property="Fill" Value="{DynamicResource SuccessBrush}"/></DataTrigger>
              </DataTemplate.Triggers>
            </DataTemplate>
            """);
        var emptyLogs = Label("Nenhum registro corresponde aos filtros.", 12, true);
        activityPanel.Children.Add(logRows);
        activityPanel.Children.Add(emptyLogs);
        void RenderLogs()
        {
            var query = logSearch.Text.Trim();
            var category = logFilter.SelectedIndex switch { 1 => "SUCCESS", 2 => "WARN", 3 => "ERROR", 4 => "INFO", _ => "" };
            var entries = _activity.Reverse().Select(ActivityEntry.Parse)
                .Where(entry => entry.Matches(query, category)).ToArray();
            logRows.ItemsSource = entries;
            emptyLogs.Visibility = entries.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            logRows.Visibility = entries.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        var searchTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        void ScheduleRefresh() { searchTimer.Stop(); searchTimer.Start(); }
        searchTimer.Tick += (_, _) => { searchTimer.Stop(); RenderLogs(); };
        logSearch.TextChanged += (_, _) => ScheduleRefresh();
        logFilter.SelectionChanged += (_, _) => { searchTimer.Stop(); RenderLogs(); };
        System.Collections.Specialized.NotifyCollectionChangedEventHandler activityChanged = (_, _) => ScheduleRefresh();
        root.Loaded += (_, _) => { _activity.CollectionChanged += activityChanged; RenderLogs(); };
        root.Unloaded += (_, _) => { searchTimer.Stop(); _activity.CollectionChanged -= activityChanged; };
        RenderLogs();
        var activityCard = HomeCard(activityPanel);
        activityCard.Margin = new Thickness(0, AppearanceService.Space(24), 0, AppearanceService.Space(12));
        root.Children.Add(activityCard);
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
    }

    /// <summary>Uma alteração feita fora do script (pelas páginas do app): o que é, quando e onde desfazer.</summary>
    internal sealed record AppChange(string Title, DateTime? At, string Page, string Where);

    /// <summary>
    /// Alterações que as páginas do app fazem por conta própria (registro, serviços, NVIDIA, DNS, plano de energia).
    /// Cada uma é desfeita na página dela, que conhece a lista do que pode restaurar.
    /// </summary>
    internal static List<AppChange> ReadAppChanges(RegistryTweakStore store)
    {
        var list = new List<AppChange>();
        try
        {
            foreach (var t in store.List(""))
            {
                var (page, where) = t.Id switch
                {
                    var id when id.StartsWith("app-", StringComparison.Ordinal) => ("apps", "Aplicativos"),
                    NetworkService.LatencyTweakId => ("network", "Rede"),
                    _ => ("gaming", "Modo Jogo"),
                };
                list.Add(new(t.Title, t.AppliedAtUtc == default ? null : t.AppliedAtUtc.ToLocalTime(), page, where));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        foreach (var group in ServiceGroupsService.Groups.Where(ServiceGroupsService.IsDisabled))
            list.Add(new(group.Name, null, "services", "Serviços"));
        if (File.Exists(RefreshRateChange.DefaultPath)) list.Add(new("Taxa de atualização do monitor", null, "undo", "Histórico → Desfazer tudo"));
        if (NvidiaProfileService.IsApplied()) list.Add(new("Perfil NVIDIA para jogos", null, "gaming", "Modo Jogo → NVIDIA"));
        if (NetworkService.DnsChanged) list.Add(new("DNS alterado", null, "network", "Rede"));
        if (PowerPlanService.IsQrzActive()) list.Add(new("Plano de energia Qrz ativo", null, "gaming", "Modo Jogo → Sistema"));
        return list;
    }
}
