using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>"Manter esta taxa?" com contagem: sem resposta em 15 s (tela preta, por exemplo) a taxa anterior volta sozinha.</summary>
public partial class MainWindow
{
    internal const int RefreshPromptSeconds = 15;

    private Task<bool> ConfirmRefreshRateAsync(int hz, CancellationToken token)
    {
        var window = new Window
        {
            Title = "Qrztweaks", Width = 440, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
            Owner = IsVisible ? this : null, WindowStartupLocation = IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
        };
        window.SetResourceReference(BackgroundProperty, "BackgroundBrush");
        window.SetResourceReference(FontFamilyProperty, "UiFont");
        var keep = false;
        window.Content = RefreshRatePromptContent(hz, out var seconds, choice => { keep = choice; window.Close(); });
        var ends = Environment.TickCount64 + RefreshPromptSeconds * 1000L;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            var left = (int)Math.Ceiling((ends - Environment.TickCount64) / 1000d);
            if (left <= 0 || token.IsCancellationRequested) { keep = false; window.Close(); }
            else seconds.Text = RefreshCountdown(left);
        };
        window.Closed += (_, _) => timer.Stop();
        timer.Start();
        window.ShowDialog();
        return Task.FromResult(keep);
    }

    private static string RefreshCountdown(int left) => string.Format(Tr("A taxa anterior volta em {0} s."), left);

    private StackPanel RefreshRatePromptContent(int hz, out TextBlock seconds, Action<bool> choose)
    {
        var panel = new StackPanel { Margin = new Thickness(AppearanceService.Space(24)) };
        panel.Children.Add(Text("Manter esta taxa?", 20, "TextBrush", FontWeights.SemiBold));
        var body = Text($"O monitor está em {hz} Hz. Mantenha só se a imagem estiver normal.", 13, "TextSecondaryBrush", wrap: true);
        body.Margin = new Thickness(0, 6, 0, 0); panel.Children.Add(body);
        seconds = Text(RefreshCountdown(RefreshPromptSeconds), 13, "MutedBrush");
        seconds.Tag = Translator.SystemDataTag;
        seconds.Margin = new Thickness(0, 12, 0, 16); panel.Children.Add(seconds);
        // Enter e Esc voltam: manter exige um clique consciente, com a imagem à vista
        var back = SecondaryButton(Glyphs.Undo, "Voltar"); back.IsDefault = true; back.IsCancel = true; back.Margin = new Thickness(0);
        var keep = IconButton(Glyphs.Check, "Manter", primary: true); keep.Margin = new Thickness(0, 0, 8, 0);
        back.Click += (_, _) => choose(false); keep.Click += (_, _) => choose(true);
        var row = new WrapPanel(); row.Children.Add(keep); row.Children.Add(back);
        panel.Children.Add(row);
        return panel;
    }
}
