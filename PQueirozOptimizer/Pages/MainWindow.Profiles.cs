using System.IO;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Perfis personalizados (fase 15): criar, editar, duplicar, excluir, exportar, importar, aplicar e restaurar.
/// Ativação por jogo: ao abrir um processo do perfil, liga o Modo Jogo temporário e restaura quando o jogo fecha.
/// </summary>
public partial class MainWindow
{
    private UserProfile? _editingProfile;
    private string[]? _smartProfileSelection;
    private GameWatcher? _gameWatcher;
    private string? _autoSessionProfile;

    private void ShowProfiles()
    {
        PageTitle.Text = "Perfis";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        if (_editingProfile is { } editing) { PageActions.Children.Clear(); root.Children.Add(ProfileEditor(editing)); ContentHost.Children.Clear(); ContentHost.Children.Add(root); return; }

        PageActions.Children.Clear();
        var import = IconButton(Glyphs.Upload, "Importar"); import.Margin = new Thickness(0);
        import.Click += (_, _) => ImportProfile();
        var create = IconButton(Glyphs.Add, "Novo perfil"); create.Margin = new Thickness(8, 0, 0, 0);
        create.Click += (_, _) => { _editingProfile = new UserProfile { Name = "Meu perfil" }; ShowProfiles(); };
        PageActions.Children.Add(import); PageActions.Children.Add(create);

        var profiles = ProfileStore.Default.Profiles;
        if (profiles.Count == 0)
            root.Children.Add(Mark(GamesSection(null, EmptyState(Glyphs.Sliders, "Nenhum perfil criado", "Crie um perfil para guardar um objetivo, os ajustes do catálogo e os jogos que ele acompanha.", null)), "profiles.head"));
        else
        {
            // Lista à esquerda para comparar, detalhe do escolhido à direita com a única ação principal
            var selected = profiles.FirstOrDefault(p => p.Id == _selectedProfile) ?? profiles[0];
            var detail = new StackPanel();
            var marks = new Dictionary<string, Action<bool>>();
            void Select(UserProfile profile)
            {
                _selectedProfile = profile.Id;
                foreach (var (id, mark) in marks) mark(id == profile.Id);
                detail.Children.Clear(); detail.Children.Add(ProfileDetail(profile, profiles));
            }
            var list = new StackPanel();
            list.Children.Add(ProfileHeader());
            foreach (var profile in profiles) list.Children.Add(ProfileRow(profile, () => Select(profile), marks));
            Select(selected);
            var card = HomeCard(list); card.Padding = new Thickness(AppearanceService.Space(8)); card.VerticalAlignment = VerticalAlignment.Top;
            root.Children.Add(Mark(GamesSection(null, GamesSplit(card, detail, 820, 16, 1.25)), "profiles.head"));
        }

        var watch = new CheckBox { IsChecked = ProfileStore.Default.WatchGames };
        watch.Checked += (_, _) => { ProfileStore.Default.WatchGames = true; StartGameWatcher(); };
        watch.Unchecked += (_, _) => { ProfileStore.Default.WatchGames = false; StopGameWatcher(); };
        var history = GhostButton("Abrir o Histórico"); history.Click += History_Click;
        root.Children.Add(GamesSection(null, RowList(new UIElement[]
        {
            GamesSwitchRow(watch, "Ativar ao abrir um jogo", "Quando um jogo de um perfil com \"Modo Jogo automático\" abrir, o Modo Jogo temporário liga sozinho e é restaurado quando o jogo fechar. O app só lê a lista de processos: nada é injetado no jogo."),
            BenchRow(null, "Restaurar", "Os ajustes de um perfil são aplicados pela Otimização inteligente, com backup de cada item. Para desfazer, use o Histórico.", history),
        })));
        var about = Text("Cada perfil guarda um objetivo, os ajustes do catálogo e os jogos. Perfis só contêm dados: nenhum script é salvo ou executado a partir deles.", 13, "MutedBrush", wrap: true);
        about.Margin = new Thickness(0, 0, 0, AppearanceService.Space(24));
        if (GameSessionsCard() is { } sessions) root.Children.Add(sessions);
        root.Children.Add(about);
        ContentHost.Children.Clear(); ContentHost.Children.Add(root);
    }

    private string? _selectedProfile, _compareProfile;

    // Larguras das colunas da lista, iguais no cabeçalho e nas linhas
    private const double ProfileCountWidth = 56, ProfileModeWidth = 92;

    /// <summary>Títulos das colunas da lista de perfis, uma vez só no alto.</summary>
    private static Grid ProfileHeader()
    {
        var count = Text("Ajustes", 12, "MutedBrush"); count.Width = ProfileCountWidth;
        var mode = Text("Modo Jogo", 12, "MutedBrush"); mode.Width = ProfileModeWidth;
        var row = BenchRow(null, "Perfil", null, count, mode);
        var name = row.Children.OfType<StackPanel>().First().Children.OfType<TextBlock>().First();
        name.FontSize = 12; name.FontWeight = FontWeights.Normal; name.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        // 1 px a mais que a linha: é a borda transparente dela
        row.Margin = new Thickness(13, 8, 13, 6);
        return row;
    }

    /// <summary>Um perfil na lista: nome, objetivo, quantidade de ajustes e se liga o Modo Jogo sozinho.</summary>
    private static Border ProfileRow(UserProfile profile, Action select, Dictionary<string, Action<bool>> marks)
    {
        var count = Text(profile.Tweaks.Length.ToString(), 14, "TextBrush", FontWeights.Medium); count.Width = ProfileCountWidth;
        count.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont"); count.Tag = Translator.SystemDataTag;
        var mode = Text(profile.AutoGameMode ? "Automático" : "Manual", 13, profile.AutoGameMode ? "TextBrush" : "MutedBrush"); mode.Width = ProfileModeWidth;
        var row = GamesData(BenchRow(null, profile.Name, GoalTitle(profile.Goal), count, mode));
        row.Margin = new Thickness(12, 10, 12, 10);
        var bar = new Border { Width = 2, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 10) };
        bar.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        var host = new Grid(); host.Children.Add(row); host.Children.Add(bar);
        var tile = new Border { Child = host, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 2), Background = System.Windows.Media.Brushes.Transparent, BorderBrush = System.Windows.Media.Brushes.Transparent };
        tile.SetResourceReference(Border.CornerRadiusProperty, "InsetRadius");
        MakeClickable(tile, select);
        System.Windows.Automation.AutomationProperties.SetName(tile, profile.Name);
        // Sem o rótulo em cada linha, o leitor de tela recebe os dois valores por extenso
        System.Windows.Automation.AutomationProperties.SetHelpText(tile, L($"{profile.Tweaks.Length} ajustes, Modo Jogo {(profile.AutoGameMode ? "automático" : "manual")}", $"{profile.Tweaks.Length} tweaks, {(profile.AutoGameMode ? "automatic" : "manual")} Game Mode"));
        marks[profile.Id] = on =>
        {
            bar.Opacity = on ? 1 : 0;
            tile.SetResourceReference(Border.BackgroundProperty, on ? "PanelHoverBrush" : "CardBgBrush");
            System.Windows.Automation.AutomationProperties.SetItemStatus(tile, on ? L("Selecionado", "Selected") : "");
        };
        return tile;
    }

    /// <summary>Detalhe do perfil escolhido, com as ações e a comparação dos ajustes com outro perfil.</summary>
    private Border ProfileDetail(UserProfile profile, IReadOnlyList<UserProfile> all)
    {
        var panel = new StackPanel();
        var name = Text(profile.Name, 20, "TextBrush", FontWeights.SemiBold, wrap: true); name.Tag = Translator.SystemDataTag;
        panel.Children.Add(name);
        if (profile.Description.Length > 0) { var d = Text(profile.Description, 13, "TextSecondaryBrush", wrap: true); d.Margin = new Thickness(0, 4, 0, 0); panel.Children.Add(d); }
        if (profile.Processes.Length > 0)
        {
            var games = Text(string.Join(", ", profile.Processes), 13, "MutedBrush", wrap: true); games.Margin = new Thickness(0, 6, 0, 0); games.Tag = Translator.SystemDataTag;
            games.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
            panel.Children.Add(games);
        }
        var apply = IconButton(Glyphs.Lightning, "Aplicar perfil", primary: true);
        apply.Click += (_, _) => ApplyProfile(profile);
        var edit = SecondaryButton(Glyphs.Edit, "Editar");
        edit.Click += (_, _) => { _editingProfile = profile; ShowProfiles(); };
        var actions = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
        apply.Margin = edit.Margin = new Thickness(0, 0, 8, 8);
        actions.Children.Add(apply); actions.Children.Add(edit);
        void Quiet(string glyph, string tip, Action run) { var b = QuietIcon(glyph, tip, run); b.Margin = new Thickness(0, 0, 4, 8); actions.Children.Add(b); }
        Quiet(Glyphs.Copy, "Duplicar", () => { ProfileStore.Default.Duplicate(profile.Id); KeepScroll(ShowProfiles); });
        Quiet(Glyphs.Save, "Exportar", () => ExportProfile(profile));
        Quiet(Glyphs.Delete, "Excluir", () =>
        {
            if (Msg($"Excluir o perfil \"{profile.Name}\"? Os ajustes já aplicados continuam no backup.", "Perfis", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            ProfileStore.Default.Delete(profile.Id); KeepScroll(ShowProfiles);
        });
        panel.Children.Add(actions);
        panel.Children.Add(Hairline(8));

        // Comparação: o que muda de um perfil para o outro, sem precisar abrir os dois
        var others = all.Where(p => p.Id != profile.Id).ToList();
        var body = new StackPanel();
        void Names(string title, IEnumerable<string> ids)
        {
            var names = ids.Select(id => TweakCatalog.Find(id)?.Name ?? id).ToList();
            if (names.Count == 0) return;
            var t = Text(title, 13, "TextBrush", FontWeights.SemiBold, wrap: true); t.Margin = new Thickness(0, 12, 0, 4); t.Tag = Translator.SystemDataTag;
            body.Children.Add(t);
            foreach (var n in names) { var line = Text(n, 13, "TextSecondaryBrush", wrap: true); line.Margin = new Thickness(0, 0, 0, 4); body.Children.Add(line); }
        }
        void Compare(UserProfile? other)
        {
            body.Children.Clear();
            if (other is null)
            {
                if (profile.Tweaks.Length == 0) body.Children.Add(Text("Este perfil não tem ajustes escolhidos.", 13, "MutedBrush", wrap: true));
                Names(L($"Ajustes deste perfil · {profile.Tweaks.Length}", $"Tweaks in this profile · {profile.Tweaks.Length}"), profile.Tweaks);
                return;
            }
            var only = profile.Tweaks.Except(other.Tweaks).ToList(); var theirs = other.Tweaks.Except(profile.Tweaks).ToList(); var both = profile.Tweaks.Intersect(other.Tweaks).ToList();
            if (only.Count == 0 && theirs.Count == 0) { var same = Text("Os dois perfis têm os mesmos ajustes.", 13, "TextSecondaryBrush", wrap: true); same.Margin = new Thickness(0, 12, 0, 0); body.Children.Add(same); }
            Names(L($"Só em {profile.Name} · {only.Count}", $"Only in {profile.Name} · {only.Count}"), only);
            Names(L($"Só em {other.Name} · {theirs.Count}", $"Only in {other.Name} · {theirs.Count}"), theirs);
            Names(L($"Nos dois · {both.Count}", $"In both · {both.Count}"), both);
        }
        if (others.Count > 0)
        {
            var pick = new ComboBox { MinWidth = 180 };
            System.Windows.Automation.AutomationProperties.SetName(pick, Tr("Comparar com"));
            pick.Items.Add(new ComboBoxItem { Content = "Nenhum: mostrar os ajustes", IsSelected = others.All(o => o.Id != _compareProfile) });
            foreach (var o in others) pick.Items.Add(new ComboBoxItem { Content = new TextBlock { Text = o.Name, Tag = Translator.SystemDataTag }, Tag = o.Id, IsSelected = o.Id == _compareProfile });
            pick.SelectionChanged += (_, _) => { _compareProfile = (pick.SelectedItem as ComboBoxItem)?.Tag as string; Compare(others.FirstOrDefault(o => o.Id == _compareProfile)); };
            var field = GamesField("Comparar com", pick); field.Margin = new Thickness(0, 4, 0, 0); field.HorizontalAlignment = HorizontalAlignment.Left;
            panel.Children.Add(field);
        }
        Compare(others.FirstOrDefault(o => o.Id == _compareProfile));
        panel.Children.Add(body);
        return HomeCard(panel, "HeroBrush");
    }

    private Border ProfileEditor(UserProfile profile)
    {
        var panel = new StackPanel();
        panel.Children.Add(SectionHeader(ProfileStore.Default.Profiles.Any(p => p.Id == profile.Id) ? "Editar perfil" : "Novo perfil"));
        var name = new TextBox { Text = profile.Name, MaxLength = ProfileValidation.MaxName, Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
        System.Windows.Automation.AutomationProperties.SetName(name, Tr("Nome do perfil"));
        panel.Children.Add(SettingRow("Nome", "Até 60 caracteres.", name));
        var description = new TextBox { Text = profile.Description, MaxLength = ProfileValidation.MaxDescription, Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
        System.Windows.Automation.AutomationProperties.SetName(description, Tr("Descrição"));
        panel.Children.Add(SettingRow("Descrição", "Opcional.", description));
        var goal = new ComboBox { Width = 300 };
        System.Windows.Automation.AutomationProperties.SetName(goal, Tr("Objetivo"));
        foreach (var g in Goals) goal.Items.Add(new ComboBoxItem { Content = g.Title, Tag = g.Goal });
        goal.SelectedIndex = Array.FindIndex(Goals, g => g.Goal == profile.Goal);
        panel.Children.Add(SettingRow("Objetivo", "Usado nas recomendações da Otimização inteligente.", goal));
        var processes = new TextBox { Text = string.Join(", ", profile.Processes), Width = 300, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = Tr("Ex.: cs2.exe, VALORANT-Win64-Shipping.exe") };
        System.Windows.Automation.AutomationProperties.SetName(processes, Tr("Processos dos jogos"));
        panel.Children.Add(SettingRow("Processos dos jogos", "Nomes dos executáveis, separados por vírgula.", processes));
        CheckBox Option(string title, string hint, bool value) { var c = new CheckBox { IsChecked = value }; panel.Children.Add(Hairline()); panel.Children.Add(GamesSwitchRow(c, title, hint)); return c; }
        var auto = Option("Modo Jogo automático", "Liga o Modo Jogo temporário quando um dos jogos abrir (requer \"Ativar ao abrir um jogo\").", profile.AutoGameMode);
        var close = Option("Fechar programas em segundo plano", "No Modo Jogo automático, fecha os programas da lista do Modo Jogo que estiverem abertos.", profile.CloseBackgroundApps);
        var pause = Option("Pausar serviços", "Pausa os serviços marcados por padrão no Modo Jogo.", profile.PauseServices);
        var plan = Option("Plano de alto desempenho", "Troca o plano de energia durante o jogo.", profile.HighPerformancePlan);
        var purge = Option("Liberar memória em espera", "Limpa a memória em espera ao iniciar.", profile.PurgeStandby);

        var tweaksTitle = GroupTitle("Ajustes do perfil"); tweaksTitle.Margin = new Thickness(0, 16, 0, 4); panel.Children.Add(tweaksTitle);
        var checks = new List<(string Id, CheckBox Box)>();
        foreach (var group in TweakCatalog.All.GroupBy(t => t.Category))
        {
            var g = Text(group.Key, 13, "MutedBrush"); g.Margin = new Thickness(0, 12, 0, 6); panel.Children.Add(g);
            // Colunas alinhadas: soltos em fila, os nomes de tamanhos diferentes não formavam uma lista legível
            var columns = Responsive(new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 }, 260, 3);
            foreach (var t in group)
            {
                var box = new CheckBox { Content = Text(t.Name, 13, "TextBrush", wrap: true), IsChecked = profile.Tweaks.Contains(t.Id), Margin = new Thickness(0, 0, 16, 8), VerticalAlignment = VerticalAlignment.Top, ToolTip = t.Description };
                System.Windows.Automation.AutomationProperties.SetName(box, Tr(t.Name));
                checks.Add((t.Id, box)); columns.Children.Add(box);
            }
            panel.Children.Add(columns);
        }
        var save = IconButton(Glyphs.Save, "Salvar", primary: true);
        var cancel = GhostButton("Cancelar"); cancel.Margin = new Thickness(0);
        save.Margin = new Thickness(0, 0, 8, 0);
        cancel.Click += (_, _) => { _editingProfile = null; ShowProfiles(); };
        save.Click += (_, _) =>
        {
            var procs = processes.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p : p + ".exe").ToArray();
            var invalid = procs.Where(p => !ProfileValidation.IsValidProcess(p)).ToList();
            if (invalid.Count > 0) { ShowToast("Perfis", "Nome de processo inválido: " + string.Join(", ", invalid), "Warning"); return; }
            if (string.IsNullOrWhiteSpace(name.Text)) { ShowToast("Perfis", "Dê um nome ao perfil.", "Warning"); return; }
            ProfileStore.Default.Upsert(profile with
            {
                Name = name.Text.Trim(), Description = description.Text.Trim(), Goal = (OptimizationGoal)((ComboBoxItem)goal.SelectedItem).Tag, Processes = procs,
                Tweaks = checks.Where(c => c.Box.IsChecked == true).Select(c => c.Id).ToArray(),
                AutoGameMode = auto.IsChecked == true, CloseBackgroundApps = close.IsChecked == true, PauseServices = pause.IsChecked == true,
                HighPerformancePlan = plan.IsChecked == true, PurgeStandby = purge.IsChecked == true,
            });
            _editingProfile = null;
            ShowToast("Perfis", "Perfil salvo.", "Success");
            ShowProfiles();
        };
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        bar.Children.Add(save); bar.Children.Add(cancel);
        panel.Children.Add(bar);
        return Surface(panel);
    }

    private void ExportProfile(UserProfile profile)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { FileName = string.Concat(profile.Name.Split(Path.GetInvalidFileNameChars())) + ".qrzprofile.json", Filter = L("Perfil do Qrztweaks|*.json", "Qrztweaks profile|*.json") };
        if (dialog.ShowDialog(this) != true) return;
        try { File.WriteAllText(dialog.FileName, ProfileValidation.Export(profile)); ShowToast("Perfil exportado", dialog.FileName, "Success"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ShowToast("Exportação", ex.Message, "Danger"); }
    }

    private void ImportProfile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = L("Perfil do Qrztweaks|*.json", "Qrztweaks profile|*.json") };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            var (profile, warnings) = ProfileValidation.Import(dialog.FileName);
            ProfileStore.Default.Upsert(profile);
            ShowToast("Perfil importado", warnings.Count == 0 ? profile.Name : profile.Name + " · " + string.Join(" ", warnings), warnings.Count == 0 ? "Success" : "Warning");
            ShowProfiles();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { ShowToast("Importação", ex.Message, "Danger"); }
    }

    /// <summary>Aplica pela Otimização inteligente: a análise lê o estado e só os ajustes do perfil que fazem sentido ficam marcados.</summary>
    private void ApplyProfile(UserProfile profile)
    {
        // A análise não roda durante outra operação: a seleção do perfil ficaria guardada e vazaria para a próxima análise
        if (_operationRunning) { OperationStatus.Text = "Aguarde a operação em andamento."; return; }
        _smartGoal = profile.Goal == OptimizationGoal.Custom ? OptimizationGoal.Custom : profile.Goal;
        _smartProfileSelection = profile.Tweaks;
        NavigateTo("smart");
        _ = RunSmartAnalysisAsync(rereadSystem: _smartReading is null);
    }

    // ---------- Ativação automática por jogo ----------
    private void StartGameWatcher()
    {
        if (_gameWatcher is not null) return;
        _gameWatcher = new GameWatcher();
        _gameWatcher.GameStarted += profile => { GameSessionLog.Default.Started(profile, DateTime.Now); Dispatcher.BeginInvoke(async () => await OnProfileGameStarted(profile)); };
        _gameWatcher.GameExited += id => { GameSessionLog.Default.Ended(id, DateTime.Now); Dispatcher.BeginInvoke(async () => await OnProfileGameExited(id)); };
    }

    private void StopGameWatcher() { _gameWatcher?.Dispose(); _gameWatcher = null; }

    private async Task OnProfileGameStarted(UserProfile profile)
    {
        if (GamingService.ActiveSession() is not null || _operationRunning || _autoSessionProfile is not null) return; // sessão manual em andamento: não mexe
        // A posse é registrada antes de esperar: se o jogo fechar enquanto o Modo Jogo liga, a saída não se perde
        _autoSessionProfile = profile.Id;
        _autoSessionStarting = true;
        _autoSessionExitPending = false;
        try
        {
            var apps = profile.CloseBackgroundApps ? GamingService.RunningBackgroundApps().ToList() : new List<string>();
            var services = profile.PauseServices ? GamingService.PausableServices.Where(s => s.Default).Select(s => s.Name).ToList() : new List<string>();
            await Gaming.StartSessionAsync(apps, services, profile.HighPerformancePlan, profile.PurgeStandby);
            UpdateGameModeBadge();
            _log.Write("SUCCESS", $"Perfil {profile.Name}: Modo Jogo ativado ao abrir o jogo");
            ShowToast(profile.Name, "Modo Jogo temporário ativado. Ele é restaurado quando o jogo fechar.", "Success");
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _log.Write("WARN", $"Perfil {profile.Name}: não foi possível ativar o Modo Jogo: {ex.Message}");
        }
        finally { _autoSessionStarting = false; }
        // O jogo fechou durante a ativação: restaura agora (a sessão pode ter sido criada parcialmente)
        if (_autoSessionExitPending || GamingService.ActiveSession() is null)
        {
            if (GamingService.ActiveSession() is not null) await OnProfileGameExited(profile.Id);
            else _autoSessionProfile = null;
        }
    }

    private bool _autoSessionStarting, _autoSessionExitPending;

    private async Task OnProfileGameExited(string profileId)
    {
        if (_autoSessionProfile != profileId) return; // só restaura o que ele mesmo ativou
        if (_autoSessionStarting) { _autoSessionExitPending = true; return; } // termina quando a ativação acabar
        if (GamingService.ActiveSession() is null) { _autoSessionProfile = null; return; }
        try
        {
            var restored = await Gaming.EndSessionAsync();
            _autoSessionProfile = null;
            UpdateGameModeBadge();
            _log.Write("SUCCESS", $"Jogo fechado: Modo Jogo restaurado ({restored} item(ns))");
            ShowToast("Modo Jogo restaurado", "O jogo fechou e os ajustes temporários foram desfeitos.", "Success");
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _log.Write("WARN", "Não foi possível restaurar o Modo Jogo automaticamente: " + ex.Message);
        }
    }

    /// <summary>Partidas recentes dos jogos com perfil (abertura, duração) e o tempo total por perfil nos últimos 30 dias.</summary>
    private FrameworkElement? GameSessionsCard()
    {
        var sessions = GameSessionLog.Default.Sessions;
        if (sessions.Count == 0) return null;
        var month = sessions.Where(s => s.Start >= DateTime.Now.AddDays(-30) && s.Duration is not null).GroupBy(s => s.ProfileName)
            .Select(g => (Name: g.Key, Count: g.Count(), Total: TimeSpan.FromTicks(g.Sum(s => s.Duration!.Value.Ticks)))).OrderByDescending(g => g.Total).ToList();
        TextBlock Value(string text, string brush) { var t = Text(text, 13, brush); t.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont"); t.Tag = Translator.SystemDataTag; return t; }
        var head = GamesHead("Sessões de jogo", "Registradas quando um jogo de um perfil com ativação automática abre e fecha. Só datas: nada do jogo é lido.");
        head.Margin = new Thickness(0, 0, 0, 12);
        var section = GamesSection(head);
        if (month.Count > 0)
        {
            section.Children.Add(GroupTitle("Últimos 30 dias"));
            section.Children.Add(RowList(month.Select(m => (UIElement)GamesData(BenchRow(null, m.Name, L($"{m.Count} partida(s)", $"{m.Count} session(s)"), Value($"{(int)m.Total.TotalHours} h {m.Total.Minutes:00} min", "TextBrush"))))));
            section.Children.Add(GroupTitle("Partidas recentes"));
        }
        section.Children.Add(RowList(sessions.OrderByDescending(s => s.Start).Take(8).Select(s => (UIElement)GamesData(BenchRow(null, s.ProfileName, $"{s.Start:dd/MM/yyyy HH:mm}",
            Value(s.Duration is { } d ? $"{(int)d.TotalHours} h {d.Minutes:00} min" : Tr("sem registro do fim"), "TextSecondaryBrush"))))));
        return section;
    }
}
