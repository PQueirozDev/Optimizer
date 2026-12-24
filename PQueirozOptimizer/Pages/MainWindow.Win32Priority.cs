using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>Win32 Priority (Modo Jogo → Sistema).</summary>
public partial class MainWindow
{
    // ================= Win32 Priority (Modo Jogo → Sistema) =================
    private FrameworkElement Win32PriorityCard()
    {
        var service = new Win32PriorityService(_log);
        var current = Win32PriorityService.Current();
        FrameworkElement head = SectionHeader("Win32 Priority", $"Quanto o Windows favorece o programa em foco (o jogo). Valor atual: 0x{current:X2}. Vale na hora, sem reiniciar.", "win32priority");
        if (service.IsChanged)
        {
            var restore = GhostButton("Restaurar original", Glyphs.Undo);
            restore.VerticalAlignment = VerticalAlignment.Top; restore.Margin = new Thickness(16, 0, 0, 0);
            restore.Click += (_, _) => { try { service.Restore(); KeepScroll(ShowGaming); } catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException) { ShowToast("Win32 Priority", ex.Message, "Danger"); } };
            var dock = new DockPanel();
            DockPanel.SetDock(restore, Dock.Right); dock.Children.Add(restore); dock.Children.Add(head);
            head = dock;
        }
        var rows = new List<UIElement>();
        foreach (var level in Win32PriorityService.Levels)
        {
            var code = Text($"0x{level.Value:X2}", 13, level.Value == current ? "AccentTextBrush" : "MutedBrush");
            code.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont"); code.Tag = Translator.SystemDataTag;
            FrameworkElement action;
            if (level.Value == current) action = Pill("Em uso", "Success");
            else
            {
                var use = new Button { Content = "Usar" };
                System.Windows.Automation.AutomationProperties.SetName(use, Translator.Tr("Usar") + ": " + Translator.Tr(level.Label));
                use.Click += (_, _) =>
                {
                    try { service.Set(level); ShowToast("Win32 Priority", $"{level.Label} aplicado.", "Success"); KeepScroll(ShowGaming); }
                    catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException) { ShowToast("Win32 Priority", ex.Message, "Danger"); }
                };
                action = use;
            }
            rows.Add(BenchRow(null, level.Label, level.Description, code, action));
        }
        return GamesSection(head, RowList(rows));
    }
}
