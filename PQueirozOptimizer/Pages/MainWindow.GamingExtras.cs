using System.IO;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Seções da página Modo Jogo: configurações dos jogos, perfil NVIDIA e Windows Defender.</summary>
public partial class MainWindow
{
    private int _gamingTab;
    private GameConfigService? _gameConfigs;
    private readonly Dictionary<string, string> _gameProfileChoice = new();
    private GameConfigService GameConfigs => _gameConfigs ??= new GameConfigService(_log);

    // ================= Capas dos jogos =================
    /// <summary>
    /// Capa do jogo. Começa com o nome sobre um fundo neutro e troca pela imagem quando ela carrega; ícones
    /// (imagens quadradas) aparecem centralizados em vez de esticados.
    /// </summary>
    private Border GameBanner(string title, double height, double radius, Func<Task<System.Windows.Media.Imaging.BitmapSource?>> load)
    {
        var host = new Grid();
        var fallback = new TextBlock { Text = title, FontSize = height > 60 ? 16 : 12, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0), Tag = Translator.SystemDataTag, TextTrimming = TextTrimming.CharacterEllipsis };
        fallback.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        fallback.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        host.Children.Add(fallback);
        var banner = new Border { Height = height, CornerRadius = new CornerRadius(radius), Child = host, ClipToBounds = true };
        banner.SetResourceReference(Border.BackgroundProperty, "PanelHoverBrush");
        _ = FillBannerAsync(banner, host, fallback, height, load);
        return banner;
    }

    private static async Task FillBannerAsync(Border banner, Grid host, TextBlock fallback, double height, Func<Task<System.Windows.Media.Imaging.BitmapSource?>> load)
    {
        System.Windows.Media.Imaging.BitmapSource? image;
        try { image = await load(); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException) { image = null; }
        if (image is null) return;
        if (image.PixelWidth < image.PixelHeight * 1.3)
        {
            // Ícone: centralizado e sem o nome por cima (ele já aparece ao lado ou embaixo da capa)
            fallback.Visibility = Visibility.Collapsed;
            host.Children.Add(new Image { Source = image, Width = height * 0.6, Height = height * 0.6, HorizontalAlignment = HorizontalAlignment.Center });
            return;
        }
        fallback.Visibility = Visibility.Collapsed;
        banner.Background = new System.Windows.Media.ImageBrush(image) { Stretch = System.Windows.Media.Stretch.UniformToFill, AlignmentY = System.Windows.Media.AlignmentY.Center };
        if (AppearanceService.AnimationsEnabled && Application.Current?.MainWindow is { IsVisible: true })
            banner.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = Motion.Ease });
    }

    // ================= Configurações dos jogos =================
    private FrameworkElement GameConfigsCard()
    {
        var found = new List<UIElement>(); var missing = new List<UIElement>();
        foreach (var preset in GameConfigService.Presets)
        {
            var path = GameConfigService.ConfigPath(preset);
            if (path is null) missing.Add(BenchRow(null, preset.Name, preset.Description, Text(L($"{preset.ValuesFor(null).Length} ajustes", $"{preset.ValuesFor(null).Length} tweaks"), 13, "MutedBrush")));
            else found.Add(GameConfigRow(preset));
        }
        var section = GamesSection(GamesHead("Configurações dos jogos", "Preset competitivo gravado direto no arquivo de configuração do jogo: menos efeitos pesados, sem V-Sync e sem desfoque. O original é guardado e volta com um clique."));
        var list = RowList(found.Count > 0 ? found : new List<UIElement> { BenchRow(Glyphs.Game, "Nenhum jogo compatível encontrado", "Abra o jogo uma vez e feche para ele criar o arquivo de configuração.") });
        list.Margin = new Thickness(0, 16, 0, 0);
        section.Children.Add(list);
        if (missing.Count > 0)
        {
            var body = new StackPanel();
            var why = Text("Abra o jogo uma vez e feche para ele criar o arquivo de configuração.", 13, "MutedBrush", wrap: true); why.Margin = new Thickness(0, 0, 0, 8);
            body.Children.Add(why); body.Children.Add(RowList(missing));
            section.Children.Add(GamesDisclosure("gaming.missing", L($"Mostrar {missing.Count} jogos não encontrados neste PC", $"Show {missing.Count} games not found on this PC"), L("Ocultar os jogos não encontrados", "Hide the games not found"), body));
        }
        return section;
    }

    /// <summary>Um jogo com preset: capa, o que muda, o perfil escolhido e as ações.</summary>
    private Grid GameConfigRow(GamePreset preset)
    {
        var applied = GameConfigService.HasBackup(preset);
        var appliedProfile = GameConfigService.AppliedProfile(preset);
        // Jogos com perfis (VALORANT: Otimizado ou Qrz): o escolhido aqui, senão o aplicado, senão o primeiro
        var profile = preset.Profile(_gameProfileChoice.TryGetValue(preset.Id, out var chosen) ? chosen : appliedProfile);
        var isApplied = applied && (profile is null || profile.Id == appliedProfile);

        var row = new Grid { Margin = new Thickness(0, 16, 0, 16) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var art = GameBanner(preset.Name, 72, 8, () => GameArtService.PresetArtAsync(preset.Id));
        art.Width = 144; art.VerticalAlignment = VerticalAlignment.Top; art.Margin = new Thickness(0, 0, 16, 0);
        row.Children.Add(art);

        var body = new StackPanel();
        var appliedName = preset.Profiles?.FirstOrDefault(p => p.Id == appliedProfile)?.Name;
        var head = new DockPanel();
        // Selo só no que foge do normal: um jogo pronto para aplicar não precisa dizer "Pronto"
        if (applied) { var pill = Pill(appliedName is null ? "Preset ativo" : $"Perfil {appliedName} ativo", "Success"); DockPanel.SetDock(pill, Dock.Right); head.Children.Add(pill); }
        head.Children.Add(Text(preset.Name, 14, "TextBrush", FontWeights.SemiBold, wrap: true));
        body.Children.Add(head);
        var count = Text($"{preset.ValuesFor(profile?.Id).Length} ajustes", 13, "MutedBrush"); count.Margin = new Thickness(0, 2, 0, 0);
        body.Children.Add(count);
        if (preset.Profiles is { } profiles && profile != null)
        {
            var choice = Segmented(profiles.Select(p => p.Name).ToArray(), Array.IndexOf(profiles, profile), i => { _gameProfileChoice[preset.Id] = profiles[i].Id; KeepScroll(ShowGaming); });
            choice.HorizontalAlignment = HorizontalAlignment.Left; choice.Margin = new Thickness(0, 10, 0, 0);
            body.Children.Add(choice);
        }
        var description = Text(profile?.Description ?? preset.Description, 13, "TextSecondaryBrush", wrap: true); description.Margin = new Thickness(0, 8, 0, 0);
        body.Children.Add(description);
        var note = Text(preset.Notes[0], 13, "MutedBrush", wrap: true); note.Margin = new Thickness(0, 4, 0, 0);
        body.Children.Add(note);

        var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        void Act(Button button, Action run)
        {
            button.Margin = new Thickness(0, 0, 8, 0);
            button.Click += (_, _) =>
            {
                try { run(); KeepScroll(ShowGaming); }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException) { ShowToast(preset.Name, ex.Message, "Danger"); }
            };
            actions.Children.Add(button);
        }
        var applyText = profile is null ? (applied ? "Reaplicar" : "Aplicar preset") : isApplied ? $"Reaplicar perfil {profile.Name}" : $"Aplicar perfil {profile.Name}";
        Act(new Button { Content = applyText }, () =>
        {
            var changes = GameConfigs.Apply(preset, profile?.Id);
            var what = profile is null ? "Preset" : $"Perfil {profile.Name}";
            ShowToast(preset.Name, changes == 0 ? $"{what}: o arquivo já estava assim." : $"{what} aplicado: {changes} ajustes.", "Success");
        });
        if (applied)
        {
            Act(GhostButton("Restaurar original", Glyphs.Undo), () => { GameConfigs.Restore(preset); ShowToast(preset.Name, "Configurações originais restauradas.", "Success"); });
            var locked = GameConfigService.IsLocked(preset);
            var lockButton = GhostButton(locked ? "Destravar arquivo" : "Travar arquivo", Glyphs.Lock);
            lockButton.ToolTip = locked
                ? "O arquivo está como somente leitura: o jogo não desfaz o preset, mas também não salva o que você mudar no menu dele."
                : "Deixa o arquivo como somente leitura para o jogo não desfazer o preset ao abrir. Mudanças feitas no menu do jogo deixam de ser salvas até destravar.";
            Act(lockButton, () =>
            {
                GameConfigs.SetLocked(preset, !locked);
                ShowToast(preset.Name, locked ? "Arquivo destravado: o jogo volta a salvar as configurações." : "Arquivo travado: o jogo não consegue mais desfazer o preset.", "Success");
            });
        }
        body.Children.Add(actions);
        Grid.SetColumn(body, 1); row.Children.Add(body);
        return row;
    }

    // ================= Perfil NVIDIA =================
    private FrameworkElement NvidiaCard()
    {
        if (!NvidiaProfileService.IsAvailable())
            return EmptyState(Glyphs.Gpu, "Perfil NVIDIA indisponível", "Nenhuma placa de vídeo NVIDIA com driver instalado foi encontrada neste PC.", null);
        Dictionary<uint, uint?> current;
        try { current = NvidiaProfileService.ReadCurrent(); }
        catch (InvalidOperationException ex) { return ErrorState("Perfil NVIDIA", ex.Message, ShowGaming); }
        var applied = NvidiaProfileService.IsApplied();

        var checks = new List<(CheckBox Check, uint Id)>();
        var rows = new List<UIElement>();
        var done = 0;
        foreach (var s in NvidiaProfileService.Settings)
        {
            var now = current.TryGetValue(s.Id, out var v) ? v : null;
            var already = now == s.Value;
            if (already) done++;
            var check = new CheckBox { IsChecked = !already };
            rows.Add(GamesSwitchRow(check, s.Title, $"{s.Description}\nAtual: {s.Describe(now)}  →  Novo: {s.ValueLabel}", already ? Pill("Já aplicado", "Success") : null));
            checks.Add((check, s.Id));
        }

        var apply = IconButton(Glyphs.Check, "Aplicar perfil", primary: true);
        apply.Click += async (_, _) =>
        {
            var ids = checks.Where(c => c.Check.IsChecked == true).Select(c => c.Id).ToList();
            if (ids.Count == 0) { ShowToast("Perfil NVIDIA", "Marque pelo menos uma configuração.", "Warning"); return; }
            SetBusy(apply, true);
            try { await ExecuteTrackedAsync("Aplicando perfil NVIDIA", async _ => await Task.Run(() => new NvidiaProfileService(_log).Apply(ids))); }
            finally { SetBusy(apply, false); }
            if (_currentPage == "gaming") ShowGaming();
        };
        var buttons = new List<Button> { apply };
        if (applied)
        {
            var restore = SecondaryButton(Glyphs.Undo, "Restaurar");
            restore.Click += async (_, _) =>
            {
                await ExecuteTrackedAsync("Restaurando configurações NVIDIA", async _ => await Task.Run(() => new NvidiaProfileService(_log).Restore()));
                if (_currentPage == "gaming") ShowGaming();
            };
            buttons.Add(restore);
        }
        var scope = Text("Vale para todos os jogos. Perfis específicos de jogo no painel da NVIDIA continuam tendo prioridade.", 13, "MutedBrush", wrap: true);
        scope.Margin = new Thickness(0, 6, 0, 0);
        var root = new StackPanel();
        root.Children.Add(GamesLead("Perfil NVIDIA para jogos",
            "Grava as configurações globais do Painel de Controle NVIDIA direto no driver, sem programas extras. Cada valor anterior é guardado e volta com Restaurar.",
            Reading("Já no valor do perfil", done.ToString(), "/ " + checks.Count, 30).Panel, scope, buttons.ToArray()));
        root.Children.Add(GamesSection(GroupTitle("Configurações do driver"), RowList(rows)));
        root.Children.Add(NvidiaGameProfileRow(() => checks.Where(c => c.Check.IsChecked == true).Select(c => c.Id).ToList()));
        return root;
    }

    private string _nvidiaGameChoice = GameConfigService.Presets[0].Id;

    /// <summary>
    /// O perfil que a NVIDIA traz para cada jogo tem prioridade sobre o global: aplicar só nele garante o valor
    /// naquele jogo, sem mexer nos demais. Usa as mesmas configurações marcadas acima.
    /// </summary>
    private FrameworkElement NvidiaGameProfileRow(Func<List<uint>> selectedIds)
    {
        var box = new StackPanel();
        box.Children.Add(GamesHead("Só para um jogo", "Grava as configurações marcadas no perfil que o driver tem para o jogo escolhido. Útil quando o perfil do jogo sobrepõe o global."));
        var preset = GameConfigService.Presets.FirstOrDefault(p => p.Id == _nvidiaGameChoice) ?? GameConfigService.Presets[0];
        var exe = preset.Processes[0] + ".exe";
        var combo = new ComboBox { Width = 220, VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(combo, Translator.Tr("Jogo"));
        foreach (var p in GameConfigService.Presets) combo.Items.Add(new ComboBoxItem { Content = p.Name, Tag = p.Id, IsSelected = p.Id == preset.Id });
        combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is ComboBoxItem { Tag: string id } && id != _nvidiaGameChoice) { _nvidiaGameChoice = id; KeepScroll(ShowGaming); } };

        var applied = NvidiaProfileService.IsAppliedToGame(exe);
        var apply = IconButton(Glyphs.Check, applied ? "Reaplicar no jogo" : "Aplicar no jogo");
        apply.Click += async (_, _) =>
        {
            var ids = selectedIds();
            if (ids.Count == 0) { ShowToast("Perfil NVIDIA", "Marque pelo menos uma configuração.", "Warning"); return; }
            var found = true;
            await ExecuteTrackedAsync($"Aplicando perfil NVIDIA no {preset.Name}", async _ => found = await Task.Run(() => new NvidiaProfileService(_log).ApplyToGame(exe, preset.Name, ids)));
            if (!found) ShowToast(preset.Name, "O driver não tem um perfil para este jogo; o perfil global já vale para ele.", "Info");
            if (_currentPage == "gaming") ShowGaming();
        };
        var row = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
        row.Children.Add(combo);
        apply.Margin = new Thickness(10, 0, 0, 0);
        row.Children.Add(apply);
        if (applied)
        {
            var restore = IconButton(Glyphs.Undo, "Restaurar o jogo");
            restore.Margin = new Thickness(8, 0, 0, 0);
            restore.Click += async (_, _) =>
            {
                await ExecuteTrackedAsync($"Restaurando o perfil NVIDIA do {preset.Name}", async _ => await Task.Run(() => new NvidiaProfileService(_log).RestoreGame(exe, preset.Name)));
                if (_currentPage == "gaming") ShowGaming();
            };
            row.Children.Add(restore);
            var pill = Pill("Aplicado neste jogo", "Success"); pill.Margin = new Thickness(10, 0, 0, 0); pill.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(pill);
        }
        box.Children.Add(row);
        return Surface(box);
    }

    // ================= Windows Defender =================
    private FrameworkElement DefenderCard()
    {
        var body = new StackPanel();
        body.Children.Add(LoadingRows("Lendo o estado do Defender...", 2));
        _ = FillDefenderAsync(body);
        return GamesSection(SectionHeader("Windows Defender", "Exclua as pastas dos seus jogos da verificação em tempo real (seguro e recomendado) ou desligue a proteção temporariamente.", "defender"), body);
    }

    private async Task FillDefenderAsync(StackPanel body)
    {
        DefenderStatus status;
        try { status = await DefenderService.ReadStatusAsync(); }
        // Ninguém espera esta tarefa: sem a captura, a página ficaria em "Lendo" para sempre
        catch (Exception ex)
        {
            _log.Write("ERROR", "Windows Defender: falha ao ler o estado: " + ex.Message);
            body.Children.Clear();
            body.Children.Add(ErrorState("Não foi possível ler o estado do Defender", ex.Message, () =>
            {
                body.Children.Clear(); body.Children.Add(LoadingRows("Lendo o estado do Defender...", 2));
                _ = FillDefenderAsync(body);
            }));
            return;
        }
        body.Children.Clear();
        if (!status.Available)
        {
            body.Children.Add(RowList(new UIElement[] { BenchRow(Glyphs.Shield, "Windows Defender inativo", "O Windows Defender não está ativo neste PC (outro antivírus pode estar no lugar dele).") }));
            return;
        }
        var defender = new DefenderService(_log);

        // Desligada é o estado anormal: aí religar vira a ação principal
        var toggle = IconButton(status.RealTimeOn ? Glyphs.Power : Glyphs.Shield, status.RealTimeOn ? "Desligar" : "Ligar", primary: !status.RealTimeOn);
        toggle.IsEnabled = !status.TamperProtected;
        toggle.ToolTip = status.TamperProtected
            ? "A Proteção contra Adulteração está ativa. Altere esta opção na Segurança do Windows."
            : null;
        toggle.Click += async (_, _) =>
        {
            DefenderStatus current;
            try { current = await DefenderService.ReadStatusAsync(); }
            catch (Exception ex) { ShowToast("Windows Defender", ex.Message, "Danger"); return; }
            if (!current.Available || current.TamperProtected)
            {
                ShowToast("Windows Defender", "A Proteção contra Adulteração impede esta alteração. Use a Segurança do Windows.", "Warning");
                return;
            }
            if (status.RealTimeOn && Msg("Desligar a proteção em tempo real deixa o PC sem verificação de vírus até ela ser religada (o Windows a religa sozinho depois de um tempo). Continuar?",
                    "Windows Defender", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            await ExecuteTrackedAsync(status.RealTimeOn ? "Desligando a proteção em tempo real" : "Ligando a proteção em tempo real", async _ => await defender.SetRealTimeAsync(!status.RealTimeOn));
            await FillDefenderAsync(body);
        };
        var side = new List<FrameworkElement>();
        if (!status.RealTimeOn) side.Add(Pill("Desligada", "Danger"));
        if (status.TamperProtected)
        {
            var open = IconButton(Glyphs.OpenInNew, "Segurança do Windows");
            open.Click += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("windowsdefender://threatsettings") { UseShellExecute = true }); } catch (System.ComponentModel.Win32Exception) { } };
            side.Add(open);
        }
        side.Add(toggle);
        var rows = new List<UIElement>
        {
            BenchRow(Glyphs.Shield, "Proteção em tempo real", (status.RealTimeOn ? "Ligada." : "Desligada.") +
                (status.TamperProtected ? " A Proteção contra Adulteração está ativa; o Windows gerencia esta configuração. Use a Segurança do Windows para revisar a proteção." : ""), side.ToArray()),
        };
        var add = IconButton(Glyphs.Add, "Adicionar pasta");
        add.Click += async (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Tr("Escolha a pasta do jogo") };
            if (dialog.ShowDialog(this) != true) return;
            if (DefenderService.ExclusionProblem(dialog.FolderName) is { } problem) { ShowToast("Windows Defender", problem, "Warning"); return; }
            await ExecuteTrackedAsync("Adicionando exclusão no Defender", async _ => await defender.AddExclusionAsync(dialog.FolderName));
            await FillDefenderAsync(body);
        };
        rows.Add(BenchRow(Glyphs.Folder, "Pastas excluídas", status.Exclusions.Length == 0
            ? "O Defender deixa de escanear essas pastas até você remover a exclusão. Use só na pasta do jogo.\nNenhuma pasta excluída."
            : "O Defender deixa de escanear essas pastas até você remover a exclusão. Use só na pasta do jogo.", add));
        foreach (var folder in status.Exclusions)
        {
            var remove = QuietIcon(Glyphs.Delete, "Remover exclusão");
            remove.Click += async (_, _) =>
            {
                await ExecuteTrackedAsync("Removendo exclusão do Defender", async _ => await defender.RemoveExclusionAsync(folder));
                await FillDefenderAsync(body);
            };
            rows.Add(GamesData(BenchRow(null, folder, null, remove)));
        }
        body.Children.Add(RowList(rows));
    }
}
