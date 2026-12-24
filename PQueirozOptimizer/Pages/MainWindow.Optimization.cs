using System.IO;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Models;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;
public partial class MainWindow
{
    #region Optimization Page
    // Intenção de cada categoria, na ordem da página
    private static readonly (string Category, string Title, string Note)[] OptimizationGroups =
    {
        ("Desempenho", "Ganhar desempenho", "Você escolhe cada ajuste antes de aplicar. Todos passam por ponto de restauração."),
        ("Limpeza", "Limpar e remover o que sobra", "Mostra a lista antes. O que for apagado não volta pelo backup."),
        ("Diagnóstico", "Medir e diagnosticar", "Só leitura: nenhum ajuste é alterado."),
        ("Manutenção", "Reparar o Windows", "Ferramentas do próprio Windows. Começam assim que você clica."),
        ("Segurança", "Voltar atrás", "Desfaz o que tem backup, tudo de uma vez ou item por item."),
    };

    private readonly Dictionary<string, int> _optStepCounts = new();

    /// <summary>Quantos ajustes a operação oferece neste PC (0 se não houver lista ou o script não puder ser lido).</summary>
    private int OptStepCount(string operation)
    {
        if (_optStepCounts.TryGetValue(operation, out var known)) return known;
        int count;
        try { count = _powershell.GetSteps(operation).Count; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _log.Write("WARN", "Não foi possível contar os ajustes: " + ex.Message);
            return 0;
        }
        return _optStepCounts[operation] = count;
    }

    /// <summary>Linha de apoio: quantos ajustes, quanto demora e o que acontece com o que mudar.</summary>
    private string OptimizationMeta(OptimizationDef opt)
    {
        var parts = new List<string>();
        if (opt.Operation is "padrao" or "gamer" or "gamerservicos" or "debloat" && OptStepCount(opt.Operation) is > 0 and var count)
            parts.Add(OptFmt("{0} ajustes para escolher", count));
        parts.Add(Tr(opt.Operation switch
        {
            "sfc" or "dism" => "Demorado",
            "quickclean" or "update" or "reparar" or "reverter" => "Rápido",
            _ => "Alguns minutos",
        }));
        if (opt.Operation switch
        {
            "padrao" or "gamer" or "gamerservicos" => "Reversível pelo Histórico",
            "debloat" => "Aplicativos removidos não voltam pelo backup",
            "quickclean" => "Exclusão permanente",
            _ => null,
        } is { } undo) parts.Add(Tr(undo));
        return string.Join(" · ", parts);
    }

    private Grid OptimizationRow(OptimizationDef opt)
    {
        var run = new Button
        {
            Content = opt.Operation switch
            {
                "padrao" or "gamer" or "gamerservicos" or "debloat" => "Revisar",
                "quickclean" => "Analisar",
                "reverter" => "Abrir",
                _ => "Executar",
            },
            Tag = opt.Operation,
            MinWidth = 92,
        };
        System.Windows.Automation.AutomationProperties.SetName(run, Tr((string)run.Content) + ": " + Tr(opt.Name));
        run.Click += RunOperation_Click;
        var row = BenchRow(OptimizationGlyph(opt.Id), opt.Name, opt.Description, run);
        ((FrameworkElement)row.Children[0]).VerticalAlignment = VerticalAlignment.Top;
        var meta = Text(OptimizationMeta(opt), 12, opt.Operation is "debloat" or "quickclean" ? "WarningBrush" : "TextSecondaryBrush", wrap: true);
        meta.Margin = new Thickness(0, 6, 0, 0);
        OptRowTexts(row).Children.Add(meta);
        return row;
    }

    private void ShowOptimization()
    {
        PageTitle.Text = "Otimizações";
        var activeProfile = _configService.GetActiveProfile();
        var allowedIds = new HashSet<string>(activeProfile.EnabledOptimizations, StringComparer.OrdinalIgnoreCase);
        // Perfis salvos antes da otimização sem parar serviços: ela aparece junto com a Versão Avançada
        if (allowedIds.Contains("gamer")) allowedIds.Add("gamerservicos");

        var visibleOptimizations = ConfigService.AllOptimizations
            .Where(o => allowedIds.Contains(o.Id))
            .ToList();

        PageBadge.Visibility = Visibility.Visible;
        PageBadgeText.Text = $"{ProfileDisplayName(activeProfile.Name)} · {visibleOptimizations.Count} ativas";

        var root = new StackPanel();
        var all = _currentOptCategory.Equals("todas", StringComparison.OrdinalIgnoreCase);

        // 1. A recomendada: o único botão principal da página
        var featured = all ? visibleOptimizations.FirstOrDefault(o => o.Id == "padrao") : null;
        if (featured != null)
        {
            var review = IconButton(Glyphs.Lightning, "Revisar ajustes", primary: true);
            review.Tag = featured.Operation; review.Click += RunOperation_Click;
            var smart = SecondaryButton(Glyphs.Target, "Escolher pelo meu objetivo");
            smart.Click += (_, _) => NavigateTo("smart");
            var count = OptStepCount(featured.Operation);
            var lead = Lead("Comece pela Versão Padrão", "Ajustes de energia, impressão, rede e armazenamento, revisados um a um. O app cria um ponto de restauração antes, e a volta fica no Histórico.",
                count > 0 ? Reading("Ajustes neste PC", count.ToString(), null, 48).Panel : null, review, smart);
            lead.Margin = new Thickness(0, 0, 0, 16);
            root.Children.Add(lead);
        }

        // 2. Filtro por intenção; o perfil decide o que aparece
        var filterRow = new DockPanel { Margin = new Thickness(0, 0, 0, 0) };
        var customize = GhostButton("Escolher o que aparece", Glyphs.Sliders);
        customize.Margin = new Thickness(12, 0, 0, 0); customize.VerticalAlignment = VerticalAlignment.Top;
        customize.ToolTip = Tr("Perfil ativo") + ": " + Tr(ProfileDisplayName(activeProfile.Name)) + (string.IsNullOrWhiteSpace(activeProfile.Description) ? "" : "\n" + Tr(activeProfile.Description));
        customize.Click += (_, _) => NavigateTo("settings");
        DockPanel.SetDock(customize, Dock.Right); filterRow.Children.Add(customize);
        var categories = new[] { "todas" }.Concat(OptimizationGroups.Select(g => g.Category));
        filterRow.Children.Add(OptChips(categories.Select(cat => (cat, $"{(cat == "todas" ? "Todas" : cat)}  {(cat == "todas" ? visibleOptimizations.Count : visibleOptimizations.Count(o => o.Category.Equals(cat, StringComparison.OrdinalIgnoreCase)))}")),
            all ? "todas" : _currentOptCategory, cat => { _currentOptCategory = cat; ShowOptimization(); }));
        root.Children.Add(filterRow);

        // 3. Listas por intenção
        var shown = 0;
        foreach (var (category, title, note) in OptimizationGroups)
        {
            if (!all && !_currentOptCategory.Equals(category, StringComparison.OrdinalIgnoreCase)) continue;
            var items = visibleOptimizations.Where(o => o != featured && o.Category.Equals(category, StringComparison.OrdinalIgnoreCase)).ToList();
            if (items.Count == 0) continue;
            shown += items.Count;
            root.Children.Add(OptGroupTitle(title, note));
            root.Children.Add(RowList(items.Select(OptimizationRow)));
        }
        if (shown == 0 && featured is null)
        {
            var btn = new Button { Content = "Ver todas" };
            btn.Click += (_, _) => { _currentOptCategory = "todas"; ShowOptimization(); };
            var empty = EmptyState(Glyphs.Sliders, "Nenhuma otimização nesta categoria", "Ative mais otimizações em Configurações ou veja todas as categorias.", btn);
            empty.Margin = new Thickness(0, 12, 0, 0);
            root.Children.Add(empty);
        }

        // 4. O passo a passo completo, na ordem certa: aparece com qualquer filtro
        root.Children.Add(OptGroupTitle("Otimização completa", "Siga na ordem para revisar, aplicar e conferir as otimizações recomendadas."));
        root.Children.Add(OptimizationGuide());

        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    /// <summary>Os seis passos da otimização completa (como o "Fix All" do Paragon), numa lista numerada.</summary>
    private Border OptimizationGuide()
    {
        var steps = new (string Title, string Detail, Action Run)[]
        {
            ("Limpeza", "Arquivos temporários seguros", () => _ = PrepareOperationAsync("quickclean")),
            ("Driver de vídeo", "Instalação limpa recomendada", () => NavigateTo("drivers")),
            ("Ajustes recomendados", "Revisados item por item", () => _ = PrepareOperationAsync("padrao")),
            ("Serviços", "Segundo plano mais leve", () => NavigateTo("services")),
            ("Perfis de jogos", "Presets dos jogos instalados", () => OpenGamingTab(1)),
            ("BIOS", "Grupos de ajustes da placa", () => NavigateTo("bios")),
        };
        return RowList(steps.Select((step, i) =>
        {
            var open = GhostButton("Abrir");
            System.Windows.Automation.AutomationProperties.SetName(open, Tr("Abrir") + ": " + Tr(step.Title));
            open.Click += (_, _) => step.Run();
            return OptNumberedRow(i + 1, step.Title, step.Detail, open);
        }));
    }
    #endregion
}
