using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;
public partial class MainWindow
{
    #region Settings Page
    private int _settingsTab;
    private static readonly (string Glyph, string Title)[] SettingsTabs =
    {
        (Glyphs.Settings, "Geral"), (Glyphs.Palette, "Aparência"), (Glyphs.Home, "Tela inicial"), (Glyphs.Sliders, "Modos"), (Glyphs.CloudDownload, "Atualizações"),
    };

    /// <summary>
    /// Configurações em abas. Todas as seções são montadas, mas só a aba aberta aparece: assim os atalhos "Atualizações" e
    /// "Código aberto" (ScrollToSection) encontram a seção e a página troca sozinha para a aba certa.
    /// </summary>
    private void ShowSettings()
    {
        PageTitle.Text = "Configurações";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        var tabHost = new Border();
        root.Children.Add(tabHost);
        var sections = new[] { GeneralSettings(), AppearanceSection(), HomeSettings(), ModesSettings(), UpdateSettings() };

        void Select(int tab)
        {
            var hadFocus = tabHost.IsKeyboardFocusWithin;
            _settingsTab = Math.Clamp(tab, 0, sections.Length - 1);
            var bar = Tabs(SettingsTabs, _settingsTab, chosen =>
            {
                if (chosen == _settingsTab) return;
                Select(chosen);
                ContentScroll.ScrollToTop();
                RiseIn(sections[chosen]);
            });
            tabHost.Child = bar;
            // A barra é refeita: quem navega pelo teclado continua na mesma aba
            if (hadFocus && bar.Child is Panel buttons) buttons.Children[_settingsTab].Focus();
            for (var i = 0; i < sections.Length; i++) sections[i].Visibility = i == _settingsTab ? Visibility.Visible : Visibility.Collapsed;
        }

        for (var i = 0; i < sections.Length; i++)
        {
            var index = i;
            sections[i].RequestBringIntoView += (_, e) =>
            {
                if (index == _settingsTab || e.TargetObject is not FrameworkElement target) return;
                e.Handled = true;
                Select(index);
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => target.BringIntoView());
            };
            root.Children.Add(sections[i]);
        }
        Select(_settingsTab);

        ContentHost.Children.Clear();
        ContentHost.Children.Add(ReadingColumn(root, 880));
    }

    /// <summary>Coluna alinhada à esquerda que ocupa a largura toda até <paramref name="maxWidth"/> (linhas de texto não ficam longas demais).</summary>
    private static Grid ReadingColumn(UIElement content, double maxWidth)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = maxWidth });
        grid.Children.Add(content);
        return grid;
    }

    /// <summary>Grupo de configurações: título e nota fora do card e as linhas separadas por fio dentro dele.</summary>
    private static StackPanel SettingsGroup(string title, string? note, params FrameworkElement[] rows)
    {
        var group = new StackPanel { Margin = new Thickness(0, AppearanceService.Space(8), 0, AppearanceService.Space(16)) };
        group.Children.Add(Text(title, 14, "TextBrush", FontWeights.SemiBold, wrap: true));
        if (note != null) { var n = Text(note, 13, "MutedBrush", wrap: true); n.Margin = new Thickness(0, 2, 0, 0); n.MaxWidth = 620; n.HorizontalAlignment = HorizontalAlignment.Left; group.Children.Add(n); }
        foreach (var row in rows) row.Margin = new Thickness(0, AppearanceService.Space(12), 0, AppearanceService.Space(12));
        var card = RowList(rows); card.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0);
        group.Children.Add(card);
        return group;
    }

    // ================= Geral =================
    private FrameworkElement GeneralSettings()
    {
        var panel = new StackPanel();
        if (_configService.LastLoadError is { } loadError)
        {
            var warning = ErrorState("As preferências salvas não puderam ser lidas", loadError);
            warning.Margin = new Thickness(0, 0, 0, AppearanceService.Space(16));
            panel.Children.Add(warning);
        }

        var languages = new[] { ("pt", "Português (PT)"), ("en", "English (EN)") };
        var language = Segmented(languages.Select(l => l.Item2).ToArray(), Math.Max(0, Array.FindIndex(languages, l => l.Item1 == _loc.CurrentLanguage)), i => ChangeLanguage(languages[i].Item1));
        // Nome do idioma sempre na própria língua, nunca traduzido
        foreach (var option in ((Panel)language.Child).Children.OfType<Button>()) if (option.Content is TextBlock label) label.Tag = Translator.SystemDataTag;

        var startup = new Button { Content = "Abrir Inicialização", Margin = new Thickness(0) };
        startup.Click += (_, _) => NavigateTo("startup");
        var tray = Switch(_configService.Config.MinimizeToTray, on => SavePreference(() => _configService.SaveMinimizeToTray(on)));

        panel.Children.Add(SettingsGroup("Idioma e janela", null,
            SettingRow("Idioma", _loc.T("Traduz todo o aplicativo (menus, páginas, drivers e mensagens) para o idioma selecionado.",
                "Translates the entire app (menus, pages, drivers and messages) to the selected language."), language),
            SettingRow("Minimizar para a bandeja", "Ao minimizar, o app sai da barra de tarefas e fica só como ícone perto do relógio. Clique no ícone para abrir de novo.", tray),
            SettingRow("Inicialização do Windows", "Escolha os programas, as tarefas e os serviços que abrem com o PC.", startup)));

        panel.Children.Add(SettingsGroup("Monitor e avisos", null, MonitorIntervalRow(), SuccessNoticesRow(), OnlineArtRow()));

        var replay = new Button { Content = "Rever tutoriais", Margin = new Thickness(0) };
        replay.Click += (_, _) => ReplayTutorials();
        panel.Children.Add(SettingsGroup("Tutoriais e cópia das preferências", null,
            SettingRow("Tutoriais", "Mostra de novo o tour da primeira abertura e libera os tutoriais curtos de cada página (Recursos, Modo Jogo, Rede, Serviços e BIOS).", replay),
            PreferencesBackupRow()));
        return panel;
    }

    /// <summary>Grava uma preferência; com o arquivo bloqueado, avisa em vez de fechar o app.</summary>
    private void SavePreference(Action save)
    {
        try { save(); }
        catch (IOException ex) { ShowToast("Preferências", ex.Message, "Warning"); }
    }

    // ================= Modos de exibição =================
    private FrameworkElement ModesSettings()
    {
        var panel = new StackPanel();
        var allProfiles = _configService.Config.Profiles;
        var profileCombo = new ComboBox { Width = 220, Margin = new Thickness(0, 0, 8, 0) };
        System.Windows.Automation.AutomationProperties.SetName(profileCombo, Translator.Tr("Modo"));
        foreach (var p in allProfiles)
            profileCombo.Items.Add(ProfileDisplayName(p.Name) + (p.Name == _configService.Config.ActiveProfile ? " (Ativo)" : ""));
        var activeIndex = allProfiles.FindIndex(p => p.Name.Equals(_configService.Config.ActiveProfile, StringComparison.OrdinalIgnoreCase));
        profileCombo.SelectedIndex = activeIndex >= 0 ? activeIndex : 0;

        var applyBtn = new Button { Content = "Ativar", Margin = new Thickness(0, 0, 8, 0) };
        var deleteBtn = DangerButton(Glyphs.Delete, "Excluir");
        deleteBtn.Margin = new Thickness(0);
        var selector = new StackPanel { Orientation = Orientation.Horizontal, Children = { profileCombo, applyBtn, deleteBtn } };
        panel.Children.Add(SettingsGroup("Modos de exibição", "Um modo define quais otimizações aparecem no aplicativo. Trocar de modo não altera nada no Windows.",
            SettingRow("Modo", "Escolha um modo pronto ou um que você salvou.", selector)));

        // Otimizações do modo: um card só, em duas colunas quando há espaço
        var selectAllBtn = GhostButton("Marcar todas"); selectAllBtn.Margin = new Thickness(0);
        var deselectAllBtn = GhostButton("Desmarcar todas"); deselectAllBtn.Margin = new Thickness(0);
        panel.Children.Add(GroupTitle("Otimizações exibidas", null, new StackPanel { Orientation = Orientation.Horizontal, Children = { selectAllBtn, deselectAllBtn } }));

        var checkBoxes = new Dictionary<string, CheckBox>();
        var selectedProfile = profileCombo.SelectedIndex >= 0 && profileCombo.SelectedIndex < allProfiles.Count ? allProfiles[profileCombo.SelectedIndex] : _configService.GetActiveProfile();
        var optGrid = Responsive(new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -24, 0) }, 300, 2);
        foreach (var opt in ConfigService.AllOptimizations)
        {
            var content = new StackPanel();
            content.Children.Add(Text(opt.Name, 14, "TextBrush", FontWeights.Medium, wrap: true));
            var detail = Text(opt.Description, 13, "MutedBrush", wrap: true); detail.Margin = new Thickness(0, 2, 0, 0);
            content.Children.Add(detail);
            var cb = new CheckBox
            {
                Content = content, VerticalContentAlignment = VerticalAlignment.Top, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 24, 8),
                IsChecked = selectedProfile.EnabledOptimizations.Contains(opt.Id, StringComparer.OrdinalIgnoreCase),
            };
            System.Windows.Automation.AutomationProperties.SetName(cb, Translator.Tr(opt.Name));
            checkBoxes[opt.Id] = cb;
            optGrid.Children.Add(cb);
        }
        panel.Children.Add(HomeCard(optGrid));

        // Salvar: por cima do modo escolhido (principal) ou com outro nome
        var saveCurrentBtn = IconButton(Glyphs.Save, "Salvar alterações", primary: true);
        var newProfileBox = new TextBox { Width = 220, Margin = new Thickness(0, 0, 8, 8) };
        QrzUi.SetHint(newProfileBox, "Nome do novo modo…");
        System.Windows.Automation.AutomationProperties.SetName(newProfileBox, Translator.Tr("Nome do novo modo…"));
        var saveAsNewBtn = new Button { Content = "Salvar como novo modo", Margin = new Thickness(0, 0, 24, 8) };
        var saveStack = new StackPanel();
        saveStack.Children.Add(new WrapPanel { Margin = new Thickness(0, 0, 0, -8), Children = { newProfileBox, saveAsNewBtn, saveCurrentBtn } });
        // "Padrão" e "Modo Completo" sempre mostram tudo: alterar a lista deles não sobreviveria à próxima abertura
        var fixedHint = Text("Este modo sempre exibe todas as otimizações. Para personalizar, marque o que quiser e salve como novo modo.", 13, "MutedBrush", wrap: true);
        fixedHint.Margin = new Thickness(0, 12, 0, 0);
        saveStack.Children.Add(fixedHint);
        var saveCard = HomeCard(saveStack, "HeroBrush"); saveCard.Margin = new Thickness(0, AppearanceService.Space(12), 0, 0);
        panel.Children.Add(saveCard);

        void RefreshProfileActions(OptimizationProfile prof)
        {
            deleteBtn.IsEnabled = !prof.IsBuiltIn;
            saveCurrentBtn.IsEnabled = !ConfigService.ShowsEverything(prof.Name);
            fixedHint.Visibility = saveCurrentBtn.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
        }

        profileCombo.SelectionChanged += (_, _) =>
        {
            if (SelectedProfile() is not { } prof) return;
            RefreshProfileActions(prof);
            foreach (var kv in checkBoxes) kv.Value.IsChecked = prof.EnabledOptimizations.Contains(kv.Key, StringComparer.OrdinalIgnoreCase);
        };
        RefreshProfileActions(selectedProfile);
        selectAllBtn.Click += (_, _) => { foreach (var cb in checkBoxes.Values) cb.IsChecked = true; };
        deselectAllBtn.Click += (_, _) => { foreach (var cb in checkBoxes.Values) cb.IsChecked = false; };

        OptimizationProfile? SelectedProfile() =>
            profileCombo.SelectedIndex >= 0 && profileCombo.SelectedIndex < _configService.Config.Profiles.Count ? _configService.Config.Profiles[profileCombo.SelectedIndex] : null;
        List<string> CheckedIds() => checkBoxes.Where(c => c.Value.IsChecked == true).Select(c => c.Key).ToList();
        // Grava e mostra a confirmação; se o arquivo estiver bloqueado, avisa em vez de fechar o app
        void SaveAndConfirm(Action save, string message, string caption)
        {
            try { save(); }
            catch (IOException ex)
            {
                Msg("Não foi possível salvar suas preferências: " + (ex.InnerException?.Message ?? ex.Message), "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            UpdateNavBadges();
            Msg(message, caption, MessageBoxButton.OK, MessageBoxImage.Information);
            ShowSettings();
        }

        applyBtn.Click += (_, _) =>
        {
            if (SelectedProfile() is not { } prof) return;
            SaveAndConfirm(() => _configService.SetActiveProfile(prof.Name), $"Perfil '{ProfileDisplayName(prof.Name)}' ativado com sucesso!", "Perfil Ativado");
        };

        saveCurrentBtn.Click += (_, _) =>
        {
            if (SelectedProfile() is not { } prof) return;
            SaveAndConfirm(() => _configService.SaveProfile(prof.Name, prof.Description, CheckedIds()), $"Perfil '{ProfileDisplayName(prof.Name)}' atualizado com sucesso!", "Salvo");
        };

        saveAsNewBtn.Click += (_, _) =>
        {
            var name = newProfileBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                Msg("Por favor, digite um nome para o novo perfil.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (_configService.Config.Profiles.Any(p => p.IsBuiltIn && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                Msg("Já existe um modo pronto com esse nome. Escolha outro nome.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (_configService.Config.Profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                && Msg($"Já existe um modo chamado '{name}'. Substituir pelas opções marcadas agora?", "Substituir modo", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes)
                return;
            SaveAndConfirm(() => _configService.SaveProfile(name, "Perfil personalizado do usuário", CheckedIds()), $"Novo perfil '{name}' criado e ativado com sucesso!", "Perfil Criado");
        };

        deleteBtn.Click += (_, _) =>
        {
            if (SelectedProfile() is not { } prof) return;
            if (prof.IsBuiltIn)
            {
                Msg("Perfis padrão do sistema não podem ser excluídos.", "Aviso", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (Msg($"Deseja realmente excluir o perfil '{ProfileDisplayName(prof.Name)}'?", "Confirmar Exclusão", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                SaveAndConfirm(() => _configService.DeleteProfile(prof.Name), $"Perfil '{ProfileDisplayName(prof.Name)}' excluído.", "Excluído");
        };
        return panel;
    }

    // ================= Atualizações e código aberto =================
    private FrameworkElement UpdateSettings()
    {
        var panel = new StackPanel();
        panel.Children.Add(UpdatesSection());
        panel.Children.Add(ProjectSection());
        return panel;
    }

    /// <summary>Versão instalada e verificação manual de atualizações (a automática roda ao abrir o app).</summary>
    private Border UpdatesSection()
    {
        var check = IconButton(Glyphs.Refresh, _loc.T("Verificar atualizações", "Check for updates"), primary: true);
        check.Margin = new Thickness(0);
        var (reading, _) = Reading(_loc.T("Versão instalada", "Installed version"), AppVersion);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Children = { reading } };
        var status = Text(_loc.T("O aplicativo procura novas versões ao abrir.", "The app looks for new versions on startup."), 13, "MutedBrush", wrap: true);
        status.Margin = new Thickness(0, 8, 0, 0);
        System.Windows.Automation.AutomationProperties.SetLiveSetting(status, System.Windows.Automation.AutomationLiveSetting.Polite);
        left.Children.Add(status);
        grid.Children.Add(left);
        var notes = GhostButton("Ver novidades"); notes.Margin = new Thickness(0, 0, 8, 0);
        notes.Click += (_, _) => NavigateTo("patchnotes");
        var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { notes, check } };
        Grid.SetColumn(actions, 1); grid.Children.Add(actions);
        StackWhenNarrow(grid, actions);
        check.Click += async (_, _) => await CheckForUpdateManuallyAsync(check, status);

        var section = HomeCard(grid, "HeroBrush");
        section.Padding = new Thickness(AppearanceService.Space(24));
        section.Margin = new Thickness(0, AppearanceService.Space(8), 0, AppearanceService.Space(24));
        section.Tag = "section:updates";
        return section;
    }

    /// <summary>Código aberto: onde ver o código, relatar um problema, contribuir e falar com a comunidade.</summary>
    private Border ProjectSection()
    {
        Grid Link(string glyph, string title, string detail, string action, string url)
        {
            var button = IconButton(Glyphs.OpenInNew, action); button.Margin = new Thickness(0);
            button.Click += (_, _) => OpenUrl(url);
            return BenchRow(glyph, title, detail, button);
        }
        var stack = new StackPanel();
        stack.Children.Add(SectionHeader("Gratuito e de código aberto", "Licença MIT: todos os recursos liberados, sem chave, conta ou plano. Você pode ler, modificar e compartilhar o código."));
        var rows = new[]
        {
            Link(Glyphs.Code, "Código no GitHub", "Leia o código e baixe as versões.", "Abrir GitHub", ProjectLinks.Repository),
            Link(Glyphs.Bug, "Problemas e sugestões", "Relate um erro ou peça um recurso.", "Abrir lista", ProjectLinks.Issues),
            Link(Glyphs.Edit, "Como contribuir", "Passo a passo para enviar uma mudança.", "Abrir guia", ProjectLinks.Contributing),
            Link(Glyphs.Discord, "Comunidade no Discord", "Tire dúvidas e converse com outros usuários.", "Abrir Discord", ProjectLinks.Discord),
        };
        foreach (var row in rows) { stack.Children.Add(Hairline()); stack.Children.Add(row); }
        var card = HomeCard(stack);
        card.Tag = "section:project";
        return card;
    }
    #endregion
}
