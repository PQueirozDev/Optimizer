using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using PQueirozOptimizer.BiosAdvisor.Detector;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// Modo compacto (fase 13): janela pequena e externa para um segundo monitor, com CPU, GPU, RAM, temperatura da
/// GPU, perfil e Modo Jogo. Não é um overlay dentro do jogo: não injeta nada em processos (seguro com anti-cheat).
/// Clique direito: sempre no topo, opacidade e fechar. A posição fica salva.
/// </summary>
public sealed class CompactMonitorWindow : Window
{
    private sealed class Prefs { public double Left { get; set; } = double.NaN; public double Top { get; set; } = double.NaN; public bool Topmost { get; set; } = true; public double Opacity { get; set; } = 0.95; }
    private static readonly string PrefsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PQueirozOptimizer", "compact.json");

    private readonly TextBlock _cpu = Value(), _gpu = Value(), _ram = Value(), _temp = Value(), _fps = Value(), _profile = Small(), _game = Small();
    private readonly ProgressBar _cpuBar = Bar(), _gpuBar = Bar(), _ramBar = Bar();
    private readonly Func<double?> _liveFps;
    private readonly Func<string> _profileName;
    private int _tick;

    public CompactMonitorWindow(Func<double?> liveFps, Func<string> profileName)
    {
        _liveFps = liveFps; _profileName = profileName;
        Title = "Qrztweaks · Modo compacto";
        Width = 270; SizeToContent = SizeToContent.Height;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = true;
        AllowsTransparency = true; Background = Brushes.Transparent;
        var prefs = Load();
        Topmost = prefs.Topmost; Opacity = Math.Clamp(prefs.Opacity, 0.5, 1);
        if (!double.IsNaN(prefs.Left) && !double.IsNaN(prefs.Top) && OnScreen(prefs.Left, prefs.Top)) { WindowStartupLocation = WindowStartupLocation.Manual; Left = prefs.Left; Top = prefs.Top; }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var grid = new Grid { Margin = new Thickness(16, 12, 16, 14) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        var row = 0;
        void Line(string label, UIElement middle, TextBlock value)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });
            var l = Small(); l.Text = Translator.Tr(label); l.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(l, row); grid.Children.Add(l);
            Grid.SetRow(middle, row); Grid.SetColumn(middle, 1); grid.Children.Add(middle);
            Grid.SetRow(value, row); Grid.SetColumn(value, 2); grid.Children.Add(value);
            row++;
        }
        Line("CPU", _cpuBar, _cpu);
        Line("GPU", _gpuBar, _gpu);
        Line("RAM", _ramBar, _ram);
        // Temperatura e FPS não têm régua: dividem uma linha, separada por um fio
        var pair = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        pair.ColumnDefinitions.Add(new ColumnDefinition()); pair.ColumnDefinitions.Add(new ColumnDefinition());
        void Half(string label, TextBlock value, int column)
        {
            var cell = new StackPanel { Orientation = Orientation.Horizontal };
            var l = Small(); l.Text = Translator.Tr(label); l.VerticalAlignment = VerticalAlignment.Center; l.Margin = new Thickness(0, 0, 10, 0);
            cell.Children.Add(l); cell.Children.Add(value);
            Grid.SetColumn(cell, column); pair.Children.Add(cell);
        }
        Half("Temp.", _temp, 0); Half("FPS", _fps, 1);
        var footer = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        footer.Children.Add(_profile); _game.Margin = new Thickness(0, 2, 0, 0); footer.Children.Add(_game);
        var rule = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 8, 0, 0), Child = new StackPanel { Children = { pair, footer } } };
        rule.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(rule, row); Grid.SetColumnSpan(rule, 3); grid.Children.Add(rule);

        var card = new Border { Child = grid, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1) };
        card.SetResourceReference(Border.BackgroundProperty, "PanelBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        Content = card;
        SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState != MouseButtonState.Pressed) return; DragMove(); Save(); }; // grava a posição ao soltar, não a cada pixel
        ToolTip = Translator.Tr("Arraste para mover. Clique direito: opções.");
        ContextMenu = Menu();

        Action<HardwareSample> onSample = s => Dispatcher.BeginInvoke(() => Update(s));
        // Minimizada (ou fechada), a janela sai do monitor: sem ninguém ouvindo, ele não lê o hardware à toa
        var listening = false;
        void Listen(bool on)
        {
            if (listening == on) return;
            listening = on;
            if (on) HardwareMonitorService.Shared.Sampled += onSample; else HardwareMonitorService.Shared.Sampled -= onSample;
        }
        Listen(true);
        StateChanged += (_, _) =>
        {
            var visible = WindowState != WindowState.Minimized;
            if (visible) _tick = 0; // ao voltar, relê também o objetivo e o Modo Jogo
            Listen(visible);
        };
        Closed += (_, _) => { Listen(false); Save(); };
        if (HardwareMonitorService.Shared.Latest is { } latest) Update(latest);
    }

    private ContextMenu Menu()
    {
        var menu = new ContextMenu();
        var top = new MenuItem { Header = Translator.Tr("Sempre no topo"), IsCheckable = true, IsChecked = Topmost };
        top.Click += (_, _) => { Topmost = top.IsChecked; Save(); };
        menu.Items.Add(top);
        foreach (var o in new[] { 1.0, 0.85, 0.7 })
        {
            var item = new MenuItem { Header = string.Format(Translator.Tr("Opacidade {0}%"), (int)(o * 100)) };
            item.Click += (_, _) => { Opacity = o; Save(); };
            menu.Items.Add(item);
        }
        menu.Items.Add(new Separator());
        var close = new MenuItem { Header = Translator.Tr("Fechar") };
        close.Click += (_, _) => Close();
        menu.Items.Add(close);
        return menu;
    }

    private void Update(HardwareSample s)
    {
        if (WindowState == WindowState.Minimized) return; // minimizada: nada a redesenhar
        _cpuBar.Value = s.Cpu; _cpu.Text = $"{s.Cpu:0}%";
        _gpuBar.Value = s.Gpu ?? 0; _gpu.Text = s.Gpu is { } g ? $"{g:0}%" : "--";
        _ramBar.Value = s.Ram; _ram.Text = $"{s.Ram:0}%";
        _fps.Text = _liveFps() is { } f ? $"{f:0}" : "--";
        _fps.ToolTip = Translator.Tr("FPS só aparece durante uma captura do Laboratório de desempenho com o PresentMon.");
        // A temperatura já vem na leitura do monitor (NVML): abrir o nvidia-smi a cada 3 s era trabalho repetido
        _temp.Text = s.GpuTempC is { } c ? $"{c:0} °C" : "--";
        _temp.ToolTip = s.GpuTempC is null ? Translator.Tr("Sem sensor de temperatura disponível (só GPUs NVIDIA pelo driver).") : null;
        // O objetivo e a sessão do Modo Jogo vêm de arquivos: relidos a cada 10 leituras
        if (_tick++ % 10 != 0) return;
        _profile.Text = Translator.Tr("Objetivo: ") + _profileName();
        var session = GamingService.ActiveSession();
        _game.Text = Translator.Tr(session is null ? "Modo Jogo desligado" : session.RecoveryPending ? "Modo Jogo: restauração pendente" : "Modo Jogo ativo");
    }

    private static bool OnScreen(double left, double top) =>
        left >= SystemParameters.VirtualScreenLeft - 50 && top >= SystemParameters.VirtualScreenTop - 50 &&
        left <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 80 && top <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60;

    private static Prefs Load()
    {
        try { return File.Exists(PrefsPath) ? JsonSerializer.Deserialize<Prefs>(File.ReadAllText(PrefsPath)) ?? new() : new(); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    private void Save()
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(PrefsPath)!); File.WriteAllText(PrefsPath, JsonSerializer.Serialize(new Prefs { Left = Left, Top = Top, Topmost = Topmost, Opacity = Opacity })); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static TextBlock Value()
    {
        var t = new TextBlock { FontSize = 13, FontWeight = FontWeights.Medium, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Text = "--", Tag = Translator.SystemDataTag };
        t.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        t.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
        return t;
    }

    private static TextBlock Small()
    {
        var t = new TextBlock { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
        t.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        return t;
    }

    private static ProgressBar Bar() => new() { Height = 8, Maximum = 100, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
}
