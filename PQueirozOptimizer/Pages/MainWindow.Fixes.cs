using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Correções rápidas do Windows.</summary>
public partial class MainWindow
{
    // ================= Correções =================
    private void ShowFixes()
    {
        PageTitle.Text = "Correções";
        PageBadge.Visibility = Visibility.Visible;
        PageBadgeText.Text = $"{FixesService.Fixes.Length} correções";
        var root = new StackPanel();
        var filterBar = new WrapPanel { Margin = new Thickness(0, 0, 0, AppearanceService.Space(8)) };
        var search = new TextBox { Width = 260, Margin = new Thickness(0, 0, 8, 8) };
        QrzUi.SetHint(search, "Buscar correção…");
        System.Windows.Automation.AutomationProperties.SetName(search, Tr("Filtrar correções"));
        var category = new ComboBox { Width = 150, Margin = new Thickness(0, 0, 8, 8) };
        System.Windows.Automation.AutomationProperties.SetName(category, Tr("Categoria"));
        foreach (var value in new[] { "Todos", "Windows", "Hardware", "Rede", "Explorer", "Jogos" }) category.Items.Add(value);
        category.SelectedIndex = 0;
        var sort = new ComboBox { Width = 160, Margin = new Thickness(0, 0, 0, 8) };
        System.Windows.Automation.AutomationProperties.SetName(sort, Tr("Ordenar por"));
        sort.Items.Add("Mais usadas"); sort.Items.Add("Mais seguras"); sort.Items.Add("Nome");
        sort.SelectedIndex = 0;
        filterBar.Children.Add(search);
        filterBar.Children.Add(category);
        filterBar.Children.Add(sort);
        root.Children.Add(filterBar);
        var host = new StackPanel();
        void Render()
        {
            host.Children.Clear();
            var query = search.Text.Trim();
            var selected = category.SelectedItem?.ToString() ?? "Todos";
            var filtered = FixesService.Fixes.Where(f =>
                (selected == "Todos" || f.Category == selected) &&
                (query.Length == 0 || f.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || f.Description.Contains(query, StringComparison.OrdinalIgnoreCase)));
            filtered = sort.SelectedIndex switch
            {
                0 => filtered.OrderByDescending(f => _fixUse.GetValueOrDefault(f.Id)).ThenBy(f => f.Name),
                1 => filtered.OrderBy(f => f.NeedsRestart).ThenBy(f => f.Steps.Length).ThenBy(f => f.Name),
                _ => filtered.OrderBy(f => f.Name)
            };
            var rows = filtered.Select(FixRow).ToList<UIElement>();
            if (rows.Count > 0) { host.Children.Add(RowList(rows)); return; }
            var clear = new Button { Content = "Limpar filtro" };
            clear.Click += (_, _) => { search.Text = ""; category.SelectedIndex = 0; search.Focus(); };
            host.Children.Add(EmptyState(Glyphs.Search, "Nenhuma correção encontrada", "Tente outra palavra ou escolha Todos na categoria.", clear));
        }
        search.TextChanged += (_, _) => Render();
        category.SelectionChanged += (_, _) => Render();
        sort.SelectionChanged += (_, _) => Render();
        Render();
        root.Children.Add(host);
        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    private Grid FixRow(FixDefinition fix)
    {
        var run = new Button { Content = "Executar", MinWidth = 92 };
        System.Windows.Automation.AutomationProperties.SetName(run, Tr("Executar") + ": " + Tr(fix.Name));
        run.Click += async (_, _) =>
        {
            if (fix.NeedsRestart && Msg($"\"{fix.Name}\" precisa reiniciar o PC para terminar. Executar agora?", "Correções", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _fixUse[fix.Id] = _fixUse.GetValueOrDefault(fix.Id) + 1;
            FixResult? result = null;
            var progress = new Progress<string>(line => OperationStatus.Text = line);
            SetBusy(run, true);
            try { await ExecuteTrackedAsync(fix.Name, async _ => result = await new FixesService(_log).RunAsync(fix, progress)); }
            finally { SetBusy(run, false); }
            if (result is { } r && r.Succeeded < r.Total)
                ShowToast(fix.Name, $"{r.Succeeded}/{r.Total} etapas concluídas. Erro: {r.FirstError}", r.Succeeded == 0 ? "Danger" : "Warning");
        };
        return fix.NeedsRestart
            ? ActionRow(fix.Glyph, fix.Name, fix.Description, Pill("Reinicia o PC", "Warning"), Text(fix.Category, 12, "MutedBrush"), run)
            : ActionRow(fix.Glyph, fix.Name, fix.Description, Text(fix.Category, 12, "MutedBrush"), run);
    }
}
