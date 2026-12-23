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
    private void ShowSettings()
    {
        PageTitle.Text = "Configurações";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel { MaxWidth = 980, HorizontalAlignment = HorizontalAlignment.Left };
        root.Children.Add(ProjectSection());

        // 1. Profile Manager Header
        var profileSection = Surface(new StackPanel());
        profileSection.Margin = new Thickness(0, 0, 0, 24);

        var profileStack = new StackPanel();

        var secTitle = new TextBlock
        {
            Text = "Modos e perfis de visualização",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold
        };
        secTitle.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        secTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var secDesc = new TextBlock
        {
            Text = "Personalize quais otimizações deseja visualizar no aplicativo. Você pode alternar entre os perfis prontos ou salvar seus próprios modos personalizados.",
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 18)
        };
        secDesc.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        profileStack.Children.Add(secTitle);
        profileStack.Children.Add(secDesc);

        // Profile selector row
        var selectorRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 16) };
        var selectLabel = new TextBlock
        {
            Text = "Perfil Selecionado:",
            FontSize = 12.5,
            FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 8)
        };
        selectLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        selectorRow.Children.Add(selectLabel);

        var profileCombo = new ComboBox
        {
            Width = 260,
            Margin = new Thickness(0, 0, 12, 8)
        };

        var allProfiles = _configService.Config.Profiles;
        foreach (var p in allProfiles)
        {
            profileCombo.Items.Add(ProfileDisplayName(p.Name) + (p.Name == _configService.Config.ActiveProfile ? " (Ativo)" : ""));
        }

        var activeIndex = allProfiles.FindIndex(p => p.Name.Equals(_configService.Config.ActiveProfile, StringComparison.OrdinalIgnoreCase));
        profileCombo.SelectedIndex = activeIndex >= 0 ? activeIndex : 0;
        selectorRow.Children.Add(profileCombo);

        var applyBtn = IconButton(Glyphs.Check, "Ativar Este Perfil");
        applyBtn.Margin = new Thickness(0, 0, 8, 8);
        selectorRow.Children.Add(applyBtn);

        var deleteBtn = IconButton(Glyphs.Delete, "Excluir Perfil");
        deleteBtn.Margin = new Thickness(0, 0, 8, 8);
        selectorRow.Children.Add(deleteBtn);

        profileStack.Children.Add(selectorRow);

        // Checklist of optimizations
        var checkListBorder = new Border
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 0, 0, 18)
        };
        checkListBorder.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
        checkListBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

        var checkListStack = new StackPanel();

        var checkHeaderDock = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var checkListTitle = new TextBlock
        {
            Text = "Otimizações exibidas neste modo:",
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        checkListTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        DockPanel.SetDock(checkListTitle, Dock.Left);
        checkHeaderDock.Children.Add(checkListTitle);

        var quickBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var selectAllBtn = new Button { Content = "Marcar Todas", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 0), FontSize = 11 };
        var deselectAllBtn = new Button { Content = "Desmarcar Todas", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0), FontSize = 11 };
        quickBtns.Children.Add(selectAllBtn);
        quickBtns.Children.Add(deselectAllBtn);
        DockPanel.SetDock(quickBtns, Dock.Right);
        checkHeaderDock.Children.Add(quickBtns);
        checkListStack.Children.Add(checkHeaderDock);

        // Populate checkboxes
        var checkBoxes = new Dictionary<string, CheckBox>();
        var currentProfile = _configService.GetActiveProfile();
        var selectedProfile = (profileCombo.SelectedIndex >= 0 && profileCombo.SelectedIndex < allProfiles.Count)
            ? allProfiles[profileCombo.SelectedIndex]
            : currentProfile;

        var optGrid = new UniformGrid { Columns = 2 };
        foreach (var opt in ConfigService.AllOptimizations)
        {
            var cb = new CheckBox
            {
                IsChecked = selectedProfile.EnabledOptimizations.Contains(opt.Id, StringComparer.OrdinalIgnoreCase),
                Margin = new Thickness(0, 6, 12, 6)
            };

            var cbContent = new StackPanel();
            var cbTitle = new TextBlock { Text = opt.Name, FontSize = 12.5, FontWeight = FontWeights.Medium, VerticalAlignment = VerticalAlignment.Center };
            cbTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            var cbDesc = new TextBlock { Text = opt.Description, FontSize = 11, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) };
            cbDesc.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

            var cbHead = new StackPanel { Orientation = Orientation.Horizontal };
            var cbIcon = GlyphIcon(OptimizationGlyph(opt.Id), 12, "AccentBrush"); cbIcon.Margin = new Thickness(0, 0, 8, 0);
            cbHead.Children.Add(cbIcon); cbHead.Children.Add(cbTitle);
            cbContent.Children.Add(cbHead);
            cbContent.Children.Add(cbDesc);
            cb.Content = cbContent;

            checkBoxes[opt.Id] = cb;
            optGrid.Children.Add(cb);
        }
        checkListStack.Children.Add(optGrid);
        checkListBorder.Child = checkListStack;
        profileStack.Children.Add(checkListBorder);

        // Save current changes or Save as new profile row
        var saveRow = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
        var saveCurrentBtn = IconButton(Glyphs.Check, "Salvar alterações no perfil", primary: true);
        saveCurrentBtn.Margin = new Thickness(0, 0, 24, 8);
        saveCurrentBtn.VerticalAlignment = VerticalAlignment.Center;
        saveRow.Children.Add(saveCurrentBtn);

        var newProfileBox = new TextBox
        {
            Width = 220,
            ToolTip = "Digite o nome do novo perfil"
        };
        // Texto de exemplo enquanto a caixa está vazia
        var placeholder = new TextBlock { Text = "Nome do novo modo…", IsHitTestVisible = false, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 12.5 };
        placeholder.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        newProfileBox.TextChanged += (_, _) => placeholder.Visibility = string.IsNullOrEmpty(newProfileBox.Text) ? Visibility.Visible : Visibility.Collapsed;
        var newProfileField = new Grid { Margin = new Thickness(0, 0, 8, 8), VerticalAlignment = VerticalAlignment.Center };
        newProfileField.Children.Add(newProfileBox);
        newProfileField.Children.Add(placeholder);
        saveRow.Children.Add(newProfileField);

        var saveAsNewBtn = IconButton(Glyphs.Document, "Salvar como novo modo");
        saveAsNewBtn.Margin = new Thickness(0, 0, 8, 8);
        saveAsNewBtn.VerticalAlignment = VerticalAlignment.Center;
        saveRow.Children.Add(saveAsNewBtn);

        profileStack.Children.Add(saveRow);
        // "Padrão" e "Modo Completo" sempre mostram tudo: alterar a lista deles não sobreviveria à próxima abertura
        var fixedHint = Label("Este modo sempre exibe todas as otimizações. Para personalizar, marque o que quiser e salve como novo modo.", 12, true);
        fixedHint.Margin = new Thickness(0, 4, 0, 0);
        profileStack.Children.Add(fixedHint);
        void RefreshProfileActions(OptimizationProfile prof)
        {
            deleteBtn.IsEnabled = !prof.IsBuiltIn;
            saveCurrentBtn.IsEnabled = !ConfigService.ShowsEverything(prof.Name);
            fixedHint.Visibility = saveCurrentBtn.IsEnabled ? Visibility.Collapsed : Visibility.Visible;
        }

        // Actions wiring
        profileCombo.SelectionChanged += (_, _) =>
        {
            if (profileCombo.SelectedIndex >= 0 && profileCombo.SelectedIndex < _configService.Config.Profiles.Count)
            {
                var prof = _configService.Config.Profiles[profileCombo.SelectedIndex];
                RefreshProfileActions(prof);
                foreach (var kv in checkBoxes)
                {
                    kv.Value.IsChecked = prof.EnabledOptimizations.Contains(kv.Key, StringComparer.OrdinalIgnoreCase);
                }
            }
        };

        RefreshProfileActions(selectedProfile);

        selectAllBtn.Click += (_, _) =>
        {
            foreach (var cb in checkBoxes.Values) cb.IsChecked = true;
        };

        deselectAllBtn.Click += (_, _) =>
        {
            foreach (var cb in checkBoxes.Values) cb.IsChecked = false;
        };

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

        profileSection.Child = profileStack;
        root.Children.Add(profileSection);

        // 2. Aparência (tema, roxo, densidade, cards, animações) e tutoriais
        root.Children.Insert(0, AppearanceSection());
        root.Children.Add(TutorialsSection());
        root.Children.Add(WindowBehaviorSection());
        root.Children.Add(PreferencesSection());

        // 3. Language Section (App-wide language switch)
        var langSection = Surface(new StackPanel());
        langSection.Margin = new Thickness(0, 0, 0, 24);

        var langStack = new StackPanel();
        var langTitle = new TextBlock
        {
            Text = "Language / Idioma",
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Tag = Translator.SystemDataTag
        };
        langTitle.SetResourceReference(TextBlock.FontFamilyProperty, "DisplayFont");
        langTitle.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var langDesc = new TextBlock
        {
            Text = _loc.T(
                "Traduz todo o aplicativo (menus, páginas, drivers e mensagens) para o idioma selecionado.",
                "Translates the entire app (menus, pages, drivers and messages) to the selected language."),
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 16)
        };
        langDesc.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");

        langStack.Children.Add(langTitle);
        langStack.Children.Add(langDesc);

        var langBtns = new WrapPanel();
        foreach (var (code, name) in new[] { ("pt", "Português (PT)"), ("en", "English (EN)") })
        {
            var button = IconButton(Glyphs.Check, name, primary: _loc.CurrentLanguage == code);
            // Nome do idioma sempre na própria língua, nunca traduzido
            if (button.Content is StackPanel { Children.Count: > 1 } content && content.Children[1] is TextBlock label) label.Tag = Translator.SystemDataTag;
            button.Click += (_, _) => ChangeLanguage(code);
            langBtns.Children.Add(button);
        }
        langStack.Children.Add(langBtns);

        langSection.Child = langStack;
        root.Children.Add(langSection);
        root.Children.Add(UpdatesSection());

        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    /// <summary>Versão instalada e verificação manual de atualizações (a automática roda ao abrir o app).</summary>
    private Border UpdatesSection()
    {
        var stack = new StackPanel();
        var title = Label(_loc.T("Atualizações", "Updates"), 17.5);
        title.Margin = new Thickness(0);
        stack.Children.Add(title);
        var desc = Label(_loc.T(
            $"Versão instalada: {AppVersion}. O aplicativo procura novas versões ao abrir; use o botão para verificar agora.",
            $"Installed version: {AppVersion}. The app looks for new versions on startup; use the button to check now."), 12.5, true);
        desc.TextWrapping = TextWrapping.Wrap; desc.Margin = new Thickness(0, 4, 0, 16);
        stack.Children.Add(desc);

        var check = IconButton(Glyphs.Refresh, _loc.T("Verificar atualizações", "Check for updates"), primary: true);
        var status = Label("", 12.5, true);
        status.TextWrapping = TextWrapping.Wrap; status.VerticalAlignment = VerticalAlignment.Center; status.Margin = new Thickness(14, 0, 0, 0);
        check.Click += async (_, _) => await CheckForUpdateManuallyAsync(check, status);
        stack.Children.Add(new DockPanel { Children = { check, status } });
        DockPanel.SetDock(check, Dock.Left);

        var section = Surface(stack);
        section.Margin = new Thickness(0, 0, 0, 24);
        section.Tag = "section:updates";
        return section;
    }

    /// <summary>Código aberto: onde ver o código, relatar um problema, contribuir e falar com a comunidade.</summary>
    private Border ProjectSection()
    {
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
        var badge = Pill("Licença MIT", "Success"); badge.Margin = new Thickness(12, 0, 0, 0);
        DockPanel.SetDock(badge, Dock.Right); header.Children.Add(badge);
        var chip = IconChip(Glyphs.Document, "Accent", 40); DockPanel.SetDock(chip, Dock.Left); header.Children.Add(chip);
        var titles = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var title = Label("Gratuito e de código aberto", 17.5); title.FontWeight = FontWeights.Bold; title.Margin = new Thickness(0);
        titles.Children.Add(title);
        var subtitle = Label("Todos os recursos liberados, sem chave, conta ou plano. Você pode ler, modificar e compartilhar o código.", 12.5, true);
        subtitle.Margin = new Thickness(0, 3, 0, 0);
        titles.Children.Add(subtitle);
        header.Children.Add(titles);
        stack.Children.Add(header);

        var actions = new WrapPanel();
        void Add(string glyph, string text, string url, bool primary = false)
        {
            var button = IconButton(glyph, text, primary: primary);
            button.Click += (_, _) => OpenUrl(url);
            actions.Children.Add(button);
        }
        Add(Glyphs.OpenInNew, "Ver o código no GitHub", ProjectLinks.Repository, primary: true);
        Add(Glyphs.Warning, "Relatar problema ou sugerir", ProjectLinks.Issues);
        Add(Glyphs.Repair, "Como contribuir", ProjectLinks.Contributing);
        Add(Glyphs.OpenInNew, "Comunidade no Discord", ProjectLinks.Discord);
        stack.Children.Add(actions);

        var card = Surface(stack);
        card.Margin = new Thickness(0, 0, 0, 24);
        card.Tag = "section:project";
        return card;
    }
    #endregion
}
