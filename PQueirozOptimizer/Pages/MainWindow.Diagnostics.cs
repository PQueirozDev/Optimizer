using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Central de diagnóstico: verifica os componentes mais comuns sem alterar o sistema.</summary>
public partial class MainWindow
{
    private sealed record DiagnosticItem(string Name, string Glyph, string Script, string RepairPage, string? RepairId = null);

    private void ShowDiagnostics()
    {
        PageTitle.Text = "Central de diagnóstico";
        PageBadge.Visibility = Visibility.Visible;
        PageBadgeText.Text = "somente leitura";
        var root = new StackPanel();
        // O diagnóstico inteligente abre a página com a única ação principal; a verificação rápida vem depois, em lista
        AddSmartDiagnostics(root);
        var results = new StackPanel();
        var run = IconButton(Glyphs.Play, "Executar diagnóstico completo");
        run.Click += async (_, _) => await RunDiagnosticsAsync(run, results);
        run.Margin = new Thickness(12, 0, 0, 0);
        var head = GroupTitle("Diagnóstico do PC", null, run);
        head.Margin = new Thickness(0, AppearanceService.Space(24), 0, AppearanceService.Space(4));
        root.Children.Add(head);
        var intro = Text("Verifique sistema, drivers, serviços, rede, Bluetooth e integridade do Windows.", 13, "MutedBrush", wrap: true);
        intro.Margin = new Thickness(0, 0, 0, AppearanceService.Space(12));
        root.Children.Add(intro);
        root.Children.Add(results);
        ShowDiagnosticRows(results, DiagnosticItems.Select(item => new DiagnosticState(item, "Ainda não verificado", "Muted")));
        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    /// <summary>Resultado de uma verificação: o texto e o tom (Muted = sem resultado, Success, Warning ou Danger).</summary>
    private sealed record DiagnosticState(DiagnosticItem Item, string Status, string Tone);

    private static readonly DiagnosticItem[] DiagnosticItems =
    {
        new DiagnosticItem("Sistema", Glyphs.Monitor, "$os=(Get-CimInstance Win32_OperatingSystem).Caption; Write-Output $os", "settings"),
        new DiagnosticItem("Drivers", Glyphs.Monitor, "$bad=Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | Where-Object Status -ne 'OK'; if($bad){Write-Output ('Atenção: '+$bad.Count+' dispositivo(s) com problema')}else{Write-Output 'Todos os dispositivos presentes estão funcionando'}", "drivers"),
        new DiagnosticItem("Serviços essenciais", Glyphs.Services, "$s=Get-Service bthserv,wuauserv,AudioSrv -ErrorAction SilentlyContinue; $bad=$s|Where-Object Status -ne 'Running'; if($bad){Write-Output ('Atenção: '+(($bad|% Name)-join ', ')+' parado(s)')}else{Write-Output 'Serviços essenciais em execução'}", "services"),
        new DiagnosticItem("Rede", Glyphs.Network, "if(Test-Connection 1.1.1.1 -Count 1 -Quiet){'Internet acessível'}else{'Atenção: sem resposta da internet'}", "network"),
        new DiagnosticItem("Bluetooth", Glyphs.Bluetooth, "$a=Get-PnpDevice -Class Bluetooth -PresentOnly -ErrorAction SilentlyContinue|? Status -eq 'OK'; if($a){'Adaptador Bluetooth disponível'}else{'Atenção: adaptador Bluetooth não disponível'}", "fixes", "bluetooth"),
        new DiagnosticItem("Integridade do Windows", Glyphs.Shield, "if((Get-Command sfc.exe -ErrorAction SilentlyContinue)){'Ferramentas SFC e DISM disponíveis'}else{'Não disponível neste Windows'}", "fixes")
    };

    private async Task RunDiagnosticsAsync(Button run, Panel results)
    {
        SetBusy(run, true);
        var states = DiagnosticItems.Select(item => new DiagnosticState(item, "Aguardando", "Muted")).ToArray();
        try
        {
            for (var i = 0; i < states.Length; i++)
            {
                var item = states[i].Item;
                states[i] = new(item, "Verificando...", "Muted");
                ShowDiagnosticRows(results, states);
                try
                {
                    var output = (await Services.PowerShellBridge.RunScriptAsync(item.Script, timeout: TimeSpan.FromSeconds(25))).Trim();
                    states[i] = output.Length == 0 ? new(item, "Sem informação retornada.", "Muted") : new(item, output, DiagnosticTone(output));
                }
                catch (Exception ex) { states[i] = new(item, "Não foi possível verificar: " + ex.Message, "Danger"); }
            }
            // Terminou: o que precisa de atenção sobe para o topo
            ShowDiagnosticRows(results, states.OrderBy(s => s.Tone switch { "Danger" => 0, "Warning" => 1, "Muted" => 2, _ => 3 }));
        }
        finally { SetBusy(run, false); }
    }

    private static string DiagnosticTone(string output) =>
        output.Contains("Atenção", StringComparison.OrdinalIgnoreCase) || output.StartsWith("Não", StringComparison.OrdinalIgnoreCase) ? "Warning" : "Success";

    private void ShowDiagnosticRows(Panel results, IEnumerable<DiagnosticState> states)
    {
        results.Children.Clear();
        results.Children.Add(RowList(states.Select(state =>
        {
            var item = state.Item;
            var open = new Button { Content = "Abrir", MinWidth = 88, HorizontalContentAlignment = HorizontalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(open, Tr("Abrir") + ": " + Tr(item.Name));
            open.Click += (_, _) => { if (item.RepairId != null) OpenFixById(item.RepairId); else NavigateTo(item.RepairPage); };
            var row = BenchRow(item.Glyph, item.Name, null, open);
            // Resultado em palavras; a cor só aparece quando algo foge do normal
            var status = HomeText(DiagnosticText(state.Status), 13, state.Tone is "Warning" or "Danger" ? state.Tone + "Brush" : state.Tone == "Success" ? "TextSecondaryBrush" : "MutedBrush", wrap: true);
            status.Margin = new Thickness(0, 2, 0, 0);
            row.Children.OfType<StackPanel>().First().Children.Add(status);
            return (UIElement)row;
        })));
    }

    /// <summary>Traduz as respostas que trazem contagem ou nomes no meio da frase.</summary>
    private static string DiagnosticText(string status)
    {
        if (Regex.Match(status, @"^Atenção: (\d+) dispositivo\(s\) com problema$") is { Success: true } devices) return string.Format(Tr("Atenção: {0} dispositivo(s) com problema"), devices.Groups[1].Value);
        if (Regex.Match(status, @"^Atenção: (.+) parado\(s\)$") is { Success: true } services) return string.Format(Tr("Atenção: {0} parado(s)"), services.Groups[1].Value);
        const string failed = "Não foi possível verificar: ";
        return status.StartsWith(failed, StringComparison.Ordinal) ? Tr("Não foi possível verificar") + ": " + status[failed.Length..] : Tr(status);
    }

    private void OpenFixById(string id)
    {
        NavigateTo("fixes");
        Dispatcher.BeginInvoke(() =>
        {
            // A página mantém a busca simples; o cartão correspondente fica visível para execução.
            OperationStatus.Text = $"Correção disponível: {FixesService.Fixes.FirstOrDefault(f => f.Id == id)?.Name ?? id}.";
        });
    }
}
