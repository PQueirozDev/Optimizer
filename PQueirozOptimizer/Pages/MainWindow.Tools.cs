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
    #region Tools Page (Including "Barra de tarefas all black")
    private void ShowTools()
    {
        PageTitle.Text = "Utilitários";
        PageBadge.Visibility = Visibility.Collapsed;
        var root = new StackPanel();
        root.Children.Add(GroupTitle("Ferramentas do Qrztweaks"));
        root.Children.Add(RowList(new UIElement[] { NotebookEnergyRow(), DiskLensRow(), QuickCleanRow(), AllBlackRow() }));

        var tools = new[]
        {
            ("Gerenciador de Tarefas", "taskmgr.exe", Glyphs.Speed),
            ("Gerenciador de Dispositivos", "devmgmt.msc", Glyphs.Chip),
            ("Serviços do Windows", "services.msc", Glyphs.Services),
            ("Configurações do Sistema", "ms-settings:", Glyphs.Settings),
            ("Prompt de Comando", "cmd.exe", Glyphs.Code),
            ("PowerShell", "powershell.exe", Glyphs.Code),
            ("Editor do Registro", "regedit.exe", Glyphs.Repair),
            ("Informações do Sistema", "msinfo32.exe", Glyphs.Info),
            ("Gerenciamento de Disco", "diskmgmt.msc", Glyphs.Drive),
            ("Visualizador de Eventos", "eventvwr.msc", Glyphs.History),
        };
        var windowsTitle = GroupTitle("Utilitários do Windows"); windowsTitle.Margin = new Thickness(0, AppearanceService.Space(24), 0, AppearanceService.Space(12));
        root.Children.Add(windowsTitle);
        root.Children.Add(LinkGrid(tools.Select(t => ActionTile(t.Item3, t.Item1, null, () => Launch(t.Item2)))));

        ContentHost.Children.Clear();
        ContentHost.Children.Add(root);
    }

    /// <summary>Linha de lista cujas ações descem para baixo do texto quando a página está estreita.</summary>
    private static Grid ActionRow(string? glyph, string title, string? detail, params FrameworkElement[] right)
    {
        var row = BenchRow(glyph, title, detail, right);
        if (right.Length > 0) StackWhenNarrow(row, (FrameworkElement)row.Children[row.Children.Count - 1], 300);
        return row;
    }

    /// <summary>Painel completo de notebooks, com modo automático e execução independente na bandeja.</summary>
    private Grid NotebookEnergyRow()
    {
        var hasShortcut = NotebookEnergyService.IsShortcutCreated();
        var shortcut = GhostButton(hasShortcut ? "Remover atalho" : "Criar atalho");
        shortcut.ToolTip = Translator.Tr(hasShortcut ? "Remove o atalho da Área de Trabalho." : "Cria um atalho na Área de Trabalho que abre o painel sem pedir administrador.");
        shortcut.Click += (_, _) =>
        {
            try
            {
                if (hasShortcut) { NotebookEnergyService.RemoveShortcut(_log); OperationStatus.Text = "Atalho de modo de energia removido."; }
                else { NotebookEnergyService.CreateShortcut(_log); OperationStatus.Text = "Atalho de energia para notebooks criado. Ele abre o painel completo sem pedir permissão de administrador."; }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                _log.Write("ERROR", "Atalho de modo de energia: " + ex.Message);
                Msg("Não foi possível alterar os atalhos: " + ex.Message, "Modo de energia", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            ShowTools();
        };
        var plans = GhostButton("Trocar plano");
        plans.ToolTip = Translator.Tr("Seletor rápido de planos");
        plans.Click += (_, _) => new PowerModeWindow(_log, closeAfterChoice: false) { Owner = this }.ShowDialog();
        var open = new Button { Content = "Abrir painel completo" };
        open.Click += (_, _) => OpenNotebookEnergy();
        var actions = new List<FrameworkElement> { shortcut, plans, open };
        if (PowerModeService.GetSource().HasBattery) actions.Insert(0, Pill("Recomendado para este PC", "Accent"));
        return ActionRow(Glyphs.Battery, "Modo de energia para notebooks",
            "Modo automático na tomada e na bateria, desempenho e economia fixos, limite de brilho, Wallpaper Engine, barra transparente, notificações e início com o Windows. Continua na bandeja ao fechar o painel.",
            actions.ToArray());
    }

    private Grid DiskLensRow()
    {
        var open = new Button { Content = "Abrir DiskLens" };
        open.Click += (_, _) => OpenDiskLens();
        return ActionRow(Glyphs.Drive, "DiskLens · Analisador de armazenamento",
            "Descubra pastas gigantes, explore o mapa visual de arquivos e encontre duplicados pelo conteúdo. Limpeza com revisão e envio à Lixeira.", open);
    }

    private Grid QuickCleanRow()
    {
        var configured = _cleaner.IsShortcutConfigured();
        var shortcut = GhostButton(configured ? "Remover atalhos" : "Criar atalho");
        shortcut.ToolTip = Translator.Tr(configured ? "Remove os atalhos da Área de Trabalho e do Menu Iniciar." : "Cria atalhos na Área de Trabalho e no Menu Iniciar que limpam arquivos temporários sem abrir o aplicativo.");
        shortcut.Click += (_, _) =>
        {
            try
            {
                if (configured)
                {
                    _cleaner.RemoveShortcut();
                    Msg("Atalhos de Limpeza Rápida removidos com sucesso.", "Limpeza Rápida", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    _cleaner.CreateShortcut();
                    Msg("Atalho 'Limpeza Rápida' criado na sua Área de Trabalho e no Menu Iniciar.\n\nPara fixá-lo na barra de tarefas, clique com o botão direito no atalho e escolha 'Fixar na barra de tarefas' (o Windows 11 não permite que aplicativos façam isso sozinhos).", "Atalho Criado", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                _log.Write("ERROR", "Atalho de limpeza: " + ex.Message);
                Msg("Não foi possível alterar os atalhos: " + ex.Message, "Limpeza Rápida", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            ShowTools();
        };
        var clean = new Button { Content = "Limpar agora" };
        clean.Click += async (_, _) => await PrepareOperationAsync("quickclean");
        FrameworkElement[] actions = configured ? new FrameworkElement[] { Pill("Atalhos criados", "Success"), shortcut, clean } : new FrameworkElement[] { shortcut, clean };
        return ActionRow(Glyphs.Broom, "Limpeza rápida em um clique", "Limpa arquivos temporários com revisão antes. Pelos atalhos, a limpeza roda sem abrir o aplicativo.", actions);
    }

    private Grid AllBlackRow()
    {
        var active = IsAllBlackTaskbarActive();
        var copy = QuietIcon(Glyphs.Document, "Copiar comando", () => CopyText(AllBlackCommand, "Comando PowerShell copiado para a área de transferência."));
        var revert = active ? new Button { Content = "Restaurar padrão" } : GhostButton("Restaurar padrão");
        revert.Click += async (_, _) => await ApplyAllBlackTaskbarAsync(enable: false, revert);
        var actions = new List<FrameworkElement> { copy, revert };
        if (active) actions.Insert(0, Pill("Ativa", "Success"));
        else
        {
            var apply = new Button { Content = "Aplicar" };
            apply.Click += async (_, _) => await ApplyAllBlackTaskbarAsync(enable: true, apply);
            actions.Add(apply);
        }
        return ActionRow(Glyphs.Monitor, "Barra de tarefas All Black",
            "Deixa a barra de tarefas em preto puro e desliga a transparência. O Explorer reinicia: as pastas abertas fecham.", actions.ToArray());
    }

    private DiskLensWindow? _diskLensWindow;
    private void OpenDiskLens()
    {
        if (_diskLensWindow is not null) { _diskLensWindow.Activate(); return; }
        _diskLensWindow = new DiskLensWindow(_log) { Owner = this };
        _diskLensWindow.Closed += (_, _) => _diskLensWindow = null;
        _diskLensWindow.Show();
    }

    private const string AllBlackCommand = @"$p = [byte[]](0xB0,0xB2,0xB4,0xFF,0xCC,0xCE,0xD0,0xFF,0x00,0x00,0x00,0xFF,0x90,0x92,0x94,0xFF,0x00,0x00,0x00,0xFF,0x00,0x00,0x00,0xFF,0x00,0x00,0x00,0xFF,0x00,0x00,0x00,0xFF); Set-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent' -Name 'AccentPalette' -Value $p; Set-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent' -Name 'AccentColorMenu' -Type DWord -Value 0xFF000000; Set-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent' -Name 'StartColorMenu' -Type DWord -Value 0xFF000000; Set-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize' -Name 'ColorPrevalence' -Type DWord -Value 1; Set-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize' -Name 'EnableTransparency' -Type DWord -Value 0";

    private void OpenNotebookEnergy()
    {
        try
        {
            NotebookEnergyService.Open();
            OperationStatus.Text = "Painel completo de energia aberto. O controle continua na bandeja.";
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            _log.Write("ERROR", "Modo de energia para notebooks: " + ex.Message);
            ShowToast("Modo de energia", ex.Message, "Danger");
        }
    }

    /// <summary>Cabeçalho dos cartões de destaque: ícone, título, status e descrição.</summary>
    private StackPanel FeatureHeader(string glyph, string tone, string title, string description, string status, string statusTone)
    {
        var panel = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12), LastChildFill = false };
        var badge = Pill(status, statusTone); DockPanel.SetDock(badge, Dock.Right); badge.VerticalAlignment = VerticalAlignment.Top;
        head.Children.Add(badge);
        head.Children.Add(IconChip(glyph, tone, 40));
        panel.Children.Add(head);
        var t = Label(title, 16); t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(0, 0, 0, 4);
        panel.Children.Add(t);
        var d = Label(description, 13, true); d.Margin = new Thickness(0); d.LineHeight = 20;
        panel.Children.Add(d);
        return panel;
    }

    private bool IsAllBlackTaskbarActive()
    {
        try
        {
            using var keyThemes = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            using var keyAccent = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent");
            var colorPrev = keyThemes?.GetValue("ColorPrevalence");
            var enableTrans = keyThemes?.GetValue("EnableTransparency");
            var accentMenu = keyAccent?.GetValue("AccentColorMenu");

            return (colorPrev is int cp && cp == 1) &&
                   (enableTrans is int et && et == 0) &&
                   (accentMenu != null);
        }
        catch
        {
            return false;
        }
    }

    private async Task ApplyAllBlackTaskbarAsync(bool enable, Button button)
    {
        SetBusy(button, true);
        try
        {
            string ps;
            if (enable)
            {
                // Exact command provided by user + explorer restart
                ps = @"
if (-not (Test-Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent')) {
    New-Item -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent' -Force | Out-Null
}
$p = [byte[]](0xB0,0xB2,0xB4,0xFF,0xCC,0xCE,0xD0,0xFF,0x00,0x00,0x00,0xFF,0x90,0x92,0x94,0xFF,0x00,0x00,0x00,0xFF,0x00,0x00,0x00,0xFF,0x00,0x00,0x00,0xFF,0x00,0x00,0x00,0xFF);
Set-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent' -Name 'AccentPalette' -Value $p -Force;
Set-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent' -Name 'AccentColorMenu' -Type DWord -Value 0xFF000000 -Force;
Set-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent' -Name 'StartColorMenu' -Type DWord -Value 0xFF000000 -Force;
Set-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize' -Name 'ColorPrevalence' -Type DWord -Value 1 -Force;
Set-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize' -Name 'EnableTransparency' -Type DWord -Value 0 -Force;
Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue
";
            }
            else
            {
                ps = @"
Set-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize' -Name 'ColorPrevalence' -Type DWord -Value 0 -Force;
Set-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Themes\Personalize' -Name 'EnableTransparency' -Type DWord -Value 1 -Force;
Remove-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent' -Name 'AccentPalette' -ErrorAction SilentlyContinue;
Remove-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent' -Name 'AccentColorMenu' -ErrorAction SilentlyContinue;
Remove-ItemProperty -Path 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\Accent' -Name 'StartColorMenu' -ErrorAction SilentlyContinue;
Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue
";
            }

            await PowerShellBridge.RunScriptAsync(ps);
            _log.Write("SUCCESS", enable ? "Barra de tarefas All Black aplicada" : "Barra de tarefas padrão restaurada");

            Msg(
                enable 
                    ? "Barra de tarefas All Black aplicada com sucesso!\nO Windows Explorer foi reiniciado para atualizar o visual." 
                    : "Barra de tarefas padrão restaurada com sucesso!\nO Windows Explorer foi reiniciado.",
                "Barra de Tarefas All Black",
                MessageBoxButton.OK,
                MessageBoxImage.Information
            );

            if (_currentPage == "tools") ShowTools();
        }
        catch (Exception ex)
        {
            Msg($"Falha ao aplicar alteração: {ex.Message}", "Erro", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusy(button, false);
        }
    }
    #endregion
}
