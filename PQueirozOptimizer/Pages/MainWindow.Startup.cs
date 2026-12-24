using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;
public partial class MainWindow
{
    // Página no estilo do Autoruns: itens de logon, tarefas agendadas e serviços automáticos
    private AutorunsService? _autorunsService;
    private AutorunsService Autoruns => _autorunsService ??= new AutorunsService(_log);
    private List<AutorunEntry>? _autoruns;
    private bool _autorunsLoading, _signaturesPending;
    private AutorunCategory? _autorunsCategory;
    private bool _hideWindowsEntries = true;
    private string _startupFilter = "";
    private string? _autorunsError;
    private StackPanel? _autorunsList;
    private WrapPanel? _autorunsTabs;
    private UniformGrid? _autorunsReadings;
    private TextBlock? _autorunsSummary, _signatureStatus;

    private void ShowStartup()
    {
        PageTitle.Text = "Inicialização do Windows";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();

        // Quanto roda sozinho hoje, por origem
        _autorunsReadings = Responsive(new UniformGrid { Columns = 4 }, 140, 4);
        var top = new StackPanel();
        top.Children.Add(_autorunsReadings);
        var explain = Text("Desligar um item não apaga nada: ligue de novo para ele voltar a iniciar com o Windows.", 13, "MutedBrush", wrap: true);
        top.Children.Add(explain);
        _autorunsSummary = Text("", 13, "TextSecondaryBrush", wrap: true); _autorunsSummary.Margin = new Thickness(0, 2, 0, 0);
        top.Children.Add(_autorunsSummary);
        var topCard = HomeCard(top); topCard.Margin = new Thickness(0, 0, 0, 16);
        root.Children.Add(topCard);

        // Filtros por origem + busca. A busca espera a pessoa parar de digitar: com os itens do Windows visíveis,
        // a lista passa de 200 linhas
        var debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        debounce.Tick += (_, _) => { debounce.Stop(); if (_currentPage == "startup" && ContentHost.Children.Contains(root)) RefreshAutorunsList(); };
        root.Unloaded += (_, _) => debounce.Stop(); // trocou de página antes do fim da espera
        var search = OptSearch(_startupFilter, "Filtrar por nome, editor ou caminho…", text => { _startupFilter = text; debounce.Stop(); debounce.Start(); });
        _autorunsTabs = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        root.Children.Add(OptToolbar(_autorunsTabs, search));

        var options = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
        var refresh = GhostButton("Atualizar", Glyphs.Refresh);
        refresh.Margin = new Thickness(12, 0, 0, 0);
        refresh.Click += async (_, _) =>
        {
            SetBusy(refresh, true);
            try { await LoadAutorunsAsync(); } finally { SetBusy(refresh, false); }
        };
        DockPanel.SetDock(refresh, Dock.Right); options.Children.Add(refresh);
        var hideWindows = new CheckBox { Content = "Ocultar itens do Windows", IsChecked = _hideWindowsEntries, Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Esconde o que é assinado pela Microsoft como parte do Windows, como a opção do Autoruns." };
        hideWindows.Click += (_, _) => { _hideWindowsEntries = hideWindows.IsChecked == true; RefreshAutorunsList(); };
        DockPanel.SetDock(hideWindows, Dock.Left); options.Children.Add(hideWindows);
        _signatureStatus = Text("", 13, "MutedBrush"); _signatureStatus.Margin = new Thickness(20, 0, 0, 0); _signatureStatus.VerticalAlignment = VerticalAlignment.Center;
        options.Children.Add(_signatureStatus);
        root.Children.Add(options);

        _autorunsList = new StackPanel();
        root.Children.Add(_autorunsList);

        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
        RefreshAutorunsList();
        if (_autoruns is null) _ = LoadAutorunsAsync();
    }

    private async Task LoadAutorunsAsync()
    {
        if (_autorunsLoading) return;
        _autorunsLoading = true;
        _autorunsError = null;
        if (_autoruns is null) RefreshAutorunsList();
        if (_signatureStatus != null) _signatureStatus.Text = "Lendo o que inicia com o Windows…";
        try
        {
            var entries = await Autoruns.ScanAsync();
            _autoruns = entries;
            _signaturesPending = true;
            RefreshAutorunsList();
            try { await Autoruns.VerifySignaturesAsync(entries); }
            catch (Exception ex) when (ex is InvalidOperationException or TimeoutException or Win32Exception or System.Text.Json.JsonException)
            {
                _log.Write("WARN", "Inicialização: não foi possível verificar as assinaturas digitais: " + ex.Message);
            }
        }
        catch (Exception ex)
        {
            // Ponto de entrada da página: qualquer falha vira aviso na tela em vez de uma lista vazia sem explicação
            _log.Write("ERROR", "Inicialização: " + ex.Message);
            _autorunsError = ex.Message;
        }
        finally
        {
            _signaturesPending = false;
            _autorunsLoading = false;
            RefreshAutorunsList();
        }
    }

    private bool AutorunVisible(AutorunEntry entry)
    {
        if (_hideWindowsEntries && entry.IsWindows) return false;
        var query = _startupFilter.Trim();
        if (query.Length == 0) return true;
        return new[] { entry.Name, entry.Description, entry.Company, entry.Signer, entry.ImagePath ?? "", entry.Command, entry.Location, entry.Detail }
            .Any(text => text.Contains(query, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>Redesenha só a lista e as contagens: a busca e as opções continuam como estão.</summary>
    private void RefreshAutorunsList()
    {
        if (_autorunsList is null || _autorunsTabs is null || _autorunsSummary is null || _signatureStatus is null || !ContentHost.IsAncestorOf(_autorunsList)) return;
        if (_autoruns is null)
        {
            _autorunsList.Children.Clear();
            _signatureStatus.Text = "";
            _autorunsList.Children.Add(_autorunsError is { } reason
                ? ErrorState("Não foi possível ler a inicialização", reason, () => _ = LoadAutorunsAsync())
                : LoadingRows("Lendo o que inicia com o Windows…", 5));
            return;
        }

        var notHidden = _autoruns.Where(e => !_hideWindowsEntries || !e.IsWindows).ToList();
        var hiddenWindows = _autoruns.Count - notHidden.Count;
        var active = notHidden.Count(e => e.Enabled);
        // O que está fora da conta aparece, para o total não parecer completo
        _autorunsSummary.Text = hiddenWindows > 0 ? Plural(hiddenWindows, "item do Windows oculto", "itens do Windows ocultos") : "";
        _autorunsSummary.Visibility = hiddenWindows > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_autorunsReadings != null)
        {
            int On(AutorunCategory category) => notHidden.Count(e => e.Enabled && e.Category == category);
            _autorunsReadings.Children.Clear();
            foreach (var (label, value) in new[]
            {
                ("Abrem no login", On(AutorunCategory.Logon)), ("Tarefas agendadas ativas", On(AutorunCategory.Tasks)),
                ("Serviços automáticos", On(AutorunCategory.Services)), ("Já desativados", notHidden.Count - active),
            })
            {
                var reading = Reading(label, value.ToString(), null, 30).Panel;
                reading.Margin = new Thickness(0, 0, 12, 12);
                _autorunsReadings.Children.Add(reading);
            }
        }

        var unverified = notHidden.Count(e => e.Signature is SignatureStatus.NotSigned or SignatureStatus.NotVerified);
        var missing = notHidden.Count(e => e.ImagePath != null && !e.FileExists);
        _signatureStatus.Text = _signaturesPending ? "Verificando assinaturas digitais…"
            : unverified + missing == 0 ? "Assinaturas verificadas"
            : string.Join(" · ", new[] { unverified > 0 ? Plural(unverified, "sem assinatura válida", "sem assinatura válida") : null, missing > 0 ? Plural(missing, "arquivo não encontrado", "arquivos não encontrados") : null }.Where(t => t != null));

        var visible = _autoruns.Where(AutorunVisible).ToList();
        _autorunsTabs.Children.Clear();
        var tabs = new (AutorunCategory? Key, string Label)[] { (null, "Tudo"), (AutorunCategory.Logon, "Logon"), (AutorunCategory.Tasks, "Tarefas agendadas"), (AutorunCategory.Services, "Serviços") };
        _autorunsTabs.Children.Add(OptChips(tabs.Select(t => (t.Key, $"{t.Label} ({(t.Key is null ? visible.Count : visible.Count(e => e.Category == t.Key))})")), _autorunsCategory,
            category => { _autorunsCategory = category; RefreshAutorunsList(); }));

        _autorunsList.Children.Clear();
        var shown = visible.Where(e => _autorunsCategory is null || e.Category == _autorunsCategory).ToList();
        if (shown.Count == 0)
        {
            _autorunsList.Children.Add(HomeCard(EmptyState(Glyphs.Search, "Nada para mostrar", _hideWindowsEntries && _startupFilter.Trim().Length == 0 ? "Nenhum item fora do Windows nesta categoria." : "Nenhum item encontrado com esses filtros.")));
            return;
        }
        // Grupos na ordem da leitura (como o Autoruns), com as pastas de tarefas em ordem alfabética
        var groups = shown.GroupBy(e => (e.Category, e.Location))
            .OrderBy(g => g.Key.Category)
            .ThenBy(g => g.Key.Category == AutorunCategory.Tasks ? 0 : _autoruns.IndexOf(g.First()))
            .ThenBy(g => g.Key.Location, StringComparer.OrdinalIgnoreCase);
        AutorunCategory? last = null;
        foreach (var group in groups)
        {
            // O impacto de cada origem fica escrito uma vez, no título, em vez de repetido em toda linha
            if (last != group.Key.Category)
            {
                last = group.Key.Category;
                var (title, note) = last switch
                {
                    AutorunCategory.Logon => ("Logon", "Abrem quando você entra no Windows, junto com a área de trabalho."),
                    AutorunCategory.Tasks => ("Tarefas agendadas", "Rodam em horários ou eventos marcados, não o tempo todo."),
                    _ => ("Serviços", "Começam com o Windows e ficam em segundo plano, mesmo antes de alguém entrar."),
                };
                _autorunsList.Children.Add(OptGroupTitle(title, note));
            }
            var header = Text(group.Key.Location, 12, "MutedBrush");
            header.Margin = new Thickness(0, 8, 0, 8); header.ToolTip = group.Key.Location;
            header.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            _autorunsList.Children.Add(header);
            var card = RowList(group.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).Select(AutorunRow));
            card.Margin = new Thickness(0, 0, 0, 8);
            _autorunsList.Children.Add(card);
        }
    }

    private static string Plural(int count, string one, string many) => $"{count} {(count == 1 ? one : many)}";

    private Grid AutorunRow(AutorunEntry entry)
    {
        // Selo só para o que merece atenção: arquivo sumido ou sem assinatura válida (como as cores do Autoruns)
        var (badge, tone) = entry.ImagePath != null && !entry.FileExists ? ("Arquivo não encontrado", "Warning")
            : entry.Signature switch
            {
                SignatureStatus.NotSigned => ("Sem assinatura", "Danger"),
                SignatureStatus.NotVerified => ("Assinatura inválida", "Danger"),
                _ => ("", ""),
            };
        // Editor: o assinante verificado vale mais que o nome gravado no arquivo, que qualquer um pode preencher
        var publisher = entry.Signature == SignatureStatus.Verified && entry.Signer.Length > 0 ? entry.Signer : entry.Company;
        var about = entry.Description.Length > 0 && entry.Description != entry.Name ? entry.Description : Tr(entry.Detail);
        var detail = string.Join(" · ", new[] { publisher, about }.Where(t => t.Length > 0).Distinct());

        var check = new CheckBox { IsChecked = entry.Enabled, IsEnabled = entry.CanToggle, Content = "", Margin = new Thickness(0) };
        check.SetResourceReference(StyleProperty, "SwitchCheckBox");
        check.ToolTip = entry.CanToggle ? "Ativo ao iniciar o Windows" : "Este item não pode ser desativado por aqui";
        System.Windows.Automation.AutomationProperties.SetName(check, entry.Name);
        check.Click += async (_, _) => await ToggleAutorunAsync(entry, check);
        var more = QuietIcon(Glyphs.Dots, "Mais ações");
        System.Windows.Automation.AutomationProperties.SetName(more, Tr("Mais ações") + ": " + entry.Name);
        more.Click += (_, _) => ShowAutorunMenu(entry, more);

        var glyph = entry.Category == AutorunCategory.Tasks ? Glyphs.Clock : entry.Category == AutorunCategory.Services ? Glyphs.Settings : Glyphs.Document;
        var right = new List<FrameworkElement>();
        if (badge.Length > 0) right.Add(Pill(badge, tone));
        right.Add(more); right.Add(check);
        // Nomes, descrições dos fabricantes, editores e caminhos vêm do sistema: o tradutor não mexe neles
        var row = OptSystemRow(BenchRow(glyph, entry.Name, detail, right.ToArray()), detail: true);
        if (entry.Icon is { } source)
        {
            var icon = new Image { Source = source, Width = 20, Height = 20, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            row.Children.RemoveAt(0); row.Children.Insert(0, icon);
        }
        var texts = OptRowTexts(row);
        foreach (var line in texts.Children.OfType<TextBlock>()) { line.TextWrapping = TextWrapping.NoWrap; line.TextTrimming = TextTrimming.CharacterEllipsis; }
        if ((entry.ImagePath ?? entry.Command) is { Length: > 0 } path)
        {
            var where = Text(path, 12, "MutedBrush"); where.Tag = Translator.SystemDataTag; where.Margin = new Thickness(0, 2, 0, 0);
            where.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            texts.Children.Add(where);
        }
        texts.ToolTip = string.Join("\n", new[] { entry.Name, entry.Description, Tr(entry.Detail), entry.Command.Length > 0 ? entry.Command : entry.ImagePath ?? "" }.Where(t => t.Length > 0).Distinct());
        if (!entry.Enabled) { row.Children[0].Opacity = 0.5; texts.Opacity = 0.65; }
        return row;
    }

    /// <summary>Ações de um item: abrir o local, ir para a entrada, pesquisar e, nas tarefas, executar, parar e excluir.</summary>
    private void ShowAutorunMenu(AutorunEntry entry, Button target)
    {
        var menu = new ContextMenu { PlacementTarget = target, Placement = PlacementMode.Bottom, VerticalOffset = 4 };
        MenuItem Add(string text, Action run, bool enabled = true)
        {
            var item = new MenuItem { Header = Tr(text), IsEnabled = enabled };
            item.Click += (_, _) => run();
            menu.Items.Add(item);
            return item;
        }
        if (entry.Category == AutorunCategory.Tasks)
        {
            Add("Executar agora", async () => await TaskActionAsync(entry, Autoruns.RunTaskAsync, "executada"));
            Add("Parar", async () => await TaskActionAsync(entry, Autoruns.StopTaskAsync, "parada"));
        }
        Add("Abrir local do arquivo", () => ShowInFolder(entry.ImagePath!), entry.FileExists && entry.ImagePath != null);
        Add("Ir para a entrada", () =>
        {
            try { AutorunsService.JumpTo(entry); }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException or SecurityException)
            { _log.Write("WARN", "Não foi possível abrir a entrada: " + ex.Message); OperationStatus.Text = "Não foi possível abrir a entrada: " + ex.Message; }
        });
        Add("Pesquisar na internet", () => OpenUrl("https://www.google.com/search?q=" + Uri.EscapeDataString($"{entry.Name} {Path.GetFileName(entry.ImagePath ?? "")}".Trim())));
        // Excluir só tarefas de programas; as do Windows não
        if (entry.Category == AutorunCategory.Tasks && !entry.IsWindows)
        {
            var delete = Add("Excluir tarefa", async () =>
            {
                if (Msg($"Excluir a tarefa \"{entry.Name}\"?\n\nEla é apagada do Agendador de Tarefas e não volta pela reversão. Se só quer que ela pare de rodar, desligue o interruptor.",
                        "Excluir tarefa agendada", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                if (await TaskActionAsync(entry, Autoruns.DeleteTaskAsync, "excluída")) { _autoruns?.Remove(entry); KeepScroll(RefreshAutorunsList); }
            });
            delete.SetResourceReference(ForegroundProperty, "DangerBrush");
        }
        menu.IsOpen = true;
    }

    /// <summary>Executa uma ação numa tarefa agendada e mostra o resultado; devolve se deu certo.</summary>
    private async Task<bool> TaskActionAsync(AutorunEntry entry, Func<AutorunEntry, Task> action, string done)
    {
        try
        {
            await action(entry);
            ShowToast("Tarefa agendada", $"{entry.Name}: {done}.");
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or COMException or InvalidOperationException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            _log.Write("ERROR", $"Tarefa agendada {entry.Key}: {ex.Message}");
            ShowToast("Não foi possível", $"{entry.Name}: {ex.Message}", "Danger");
            return false;
        }
    }

    private async Task ToggleAutorunAsync(AutorunEntry entry, CheckBox check)
    {
        var enable = check.IsChecked == true;
        if (!enable && !ConfirmDisableAutorun(entry)) { check.IsChecked = true; return; }
        check.IsEnabled = false;
        try
        {
            await Autoruns.SetEnabledAsync(entry, enable);
            entry.Enabled = enable;
            OperationStatus.Text = $"{entry.Name}: {(enable ? "ativado" : "desativado")} na inicialização.";
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or COMException or Win32Exception or InvalidOperationException or IOException or SecurityException)
        {
            check.IsChecked = !enable;
            _log.Write("ERROR", $"Inicialização: {entry.Name}: {ex.Message}");
            // Acesso negado mesmo como administrador: o item é protegido pelo Windows ou pelo próprio programa
            var denied = ex is UnauthorizedAccessException || ex.HResult == unchecked((int)0x80070005) || ex is Win32Exception { NativeErrorCode: 5 };
            if (denied)
            {
                var source = entry.Source?.Label ?? "origem desconhecida";
                var user = Environment.UserName;
                var text = $"Não foi possível alterar \"{entry.Name}\" (origem: {source}; conta efetiva: {user}). " +
                    $"O acesso foi negado pelo Windows ou pela origem do item; isso não prova que ele seja imutável.\n\n" +
                    "Você pode conferir o item em Configurações do Windows → Aplicativos → Inicialização. Abrir essa tela agora?";
                if (Msg(text, "Inicialização do Windows", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                    OpenSystemSettings("ms-settings:startupapps");
            }
            else
                Msg("Não foi possível alterar este item: " + ex.Message, "Inicialização do Windows", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        finally
        {
            check.IsEnabled = entry.CanToggle;
            // Redesenha a lista depois da animação do interruptor e sem perder a posição da rolagem
            AfterToggleAnimation(() => KeepScroll(RefreshAutorunsList));
        }
    }

    private void OpenSystemSettings(string? setting)
    {
        if (!string.Equals(setting, "ms-settings:startupapps", StringComparison.OrdinalIgnoreCase))
        {
            _log.Write("WARN", "Configuração do Windows ignorada (não permitida): " + setting);
            OperationStatus.Text = "Configuração do Windows não permitida.";
            return;
        }
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = setting,
                UseShellExecute = true,
            });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _log.Write("ERROR", "Não foi possível abrir as Configurações do Windows: " + ex.Message);
            Msg("Falha ao abrir as Configurações do Windows: " + ex.Message, "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>Serviços e itens do Windows pedem confirmação antes de desativar; os demais são como no Gerenciador de Tarefas.</summary>
    private static bool ConfirmDisableAutorun(AutorunEntry entry)
    {
        var question = entry.Category == AutorunCategory.Services
            ? $"Desativar o início automático de \"{entry.Name}\"?\n\nO serviço passa para Manual: só inicia quando algum programa precisar dele. Drivers, antitrapaças e jogos podem depender de serviços; se algo parar de funcionar, marque o item de novo."
            : entry.IsWindows ? $"\"{entry.Name}\" faz parte do Windows. Desativar pode afetar recursos do sistema.\n\nDeseja continuar?" : null;
        return question is null || Msg(question, "Inicialização do Windows", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }
}
