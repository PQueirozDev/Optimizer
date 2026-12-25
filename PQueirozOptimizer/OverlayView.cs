using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PQueirozOptimizer.Services;

namespace PQueirozOptimizer;

/// <summary>
/// O desenho do overlay. É o mesmo controle na janela sobre o jogo e na prévia da página, então a prévia mostra
/// exatamente o que vai aparecer. Os elementos são criados uma vez; cada leitura só troca o texto que mudou.
/// As cores são as do usuário, não as do tema: precisa ser legível por cima de qualquer jogo.
/// </summary>
public sealed class OverlayView : Border
{
    private readonly OverlaySettings _s;
    private readonly List<(string Id, OverlayText Value, OverlayText? Unit)> _cells = new();
    private readonly Brush _text, _label, _good, _warn, _bad;
    private readonly FontFamily _font;
    private readonly FontWeight _weight;
    private FrameTimeGraph? _graph;
    private readonly OverlayText _message;

    public OverlayView(OverlaySettings settings)
    {
        _s = settings;
        _text = Paint(settings.TextColor); _label = Paint(settings.LabelColor);
        _good = Paint(settings.GoodColor); _warn = Paint(settings.WarnColor); _bad = Paint(settings.BadColor);
        _font = new FontFamily(settings.Font + ", Segoe UI");
        _weight = settings.Weight switch { "Bold" => FontWeights.Bold, "Normal" => FontWeights.Normal, _ => FontWeights.SemiBold };
        CornerRadius = new CornerRadius(settings.CornerRadius);
        Background = Paint(settings.BackgroundColor, settings.BackgroundOpacity);
        BorderThickness = new Thickness(settings.ShowBorder ? 1 : 0);
        BorderBrush = Paint("#FFFFFF", 0.22);
        Padding = settings.Layout == "Horizontal" ? new Thickness(12, 6, 12, 6) : new Thickness(12, 8, 14, 9);
        LayoutTransform = new ScaleTransform(settings.Scale, settings.Scale);
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        _message = Text("", 11, _label); _message.Visibility = Visibility.Collapsed;

        var visible = settings.Metrics.Where(m => m.Visible).Select(m => m.Id).ToList();
        var body = settings.Layout switch { "Horizontal" => Horizontal(visible), "Vertical" => Vertical(visible), _ => Compact(visible) };
        body.Opacity = settings.TextOpacity;
        Child = body;
    }

    private double _fit = 1;
    /// <summary>Encolhe só se não couber na largura (todas as métricas em linha, no tamanho máximo). True se mudou.</summary>
    public bool Fit(double maxWidth)
    {
        if (maxWidth <= 0 || DesiredSize.Width <= 0 || LayoutTransform is not ScaleTransform scale) return false;
        var fit = Math.Min(1, maxWidth / (DesiredSize.Width / _fit));
        if (Math.Abs(fit - _fit) < 0.01) return false;
        var baseScale = scale.ScaleX / _fit;
        _fit = fit;
        LayoutTransform = new ScaleTransform(baseScale * fit, baseScale * fit);
        return true;
    }

    private static Brush Paint(string hex, double opacity = 1)
    {
        var color = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(Color.FromArgb((byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255), color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }

    private OverlayText Text(string text, double size, Brush brush, bool strong = false) => new(_s.TextShadow)
    {
        FontFamily = _font, FontSize = size, FontWeight = strong ? _weight : FontWeights.Normal, Foreground = brush, Text = text, VerticalAlignment = VerticalAlignment.Bottom,
    };

    private OverlayText ValueCell(string id, double size)
    {
        var value = Text(OverlayMetrics.Missing, size, _text, strong: true);
        _cells.Add((id, value, null));
        return value;
    }

    private FrameworkElement Pair(string id, double size, double labelSize, bool unit = true)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var value = Text(OverlayMetrics.Missing, size, _text, strong: true);
        OverlayText? unitText = null;
        row.Children.Add(value);
        if (unit) { unitText = Text("", labelSize, _label); unitText.Margin = new Thickness(2, 0, 0, size > 16 ? 2 : 0); row.Children.Add(unitText); }
        _cells.Add((id, value, unitText));
        return row;
    }

    private FrameTimeGraph Graph(double width, double height) => _graph = new FrameTimeGraph(_good, _warn, _bad, _label, _s) { Width = width, Height = height };

    // Número grande de FPS e, embaixo, o resto numa linha que quebra
    private Panel Compact(List<string> ids)
    {
        var stack = new StackPanel();
        if (ids.Contains("fps"))
        {
            var head = new StackPanel { Orientation = Orientation.Horizontal };
            var value = ValueCell("fps", 26); value.MinWidth = 34;
            head.Children.Add(value);
            var label = Text("FPS", 12, _label); label.Margin = new Thickness(6, 0, 0, 4);
            head.Children.Add(label);
            stack.Children.Add(head);
        }
        var wrap = new WrapPanel { MaxWidth = 330 };
        foreach (var id in ids.Where(i => i is not ("fps" or "graph")))
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 12, 1) };
            if (id != "game") { var label = Text(ShortLabel(id), 11, _label); label.Margin = new Thickness(0, 0, 5, 0); item.Children.Add(label); }
            item.Children.Add(Pair(id, 13, 11));
            wrap.Children.Add(item);
        }
        if (wrap.Children.Count > 0) stack.Children.Add(wrap);
        if (ids.Contains("graph")) { var graph = Graph(210, 34); graph.Margin = new Thickness(0, 5, 0, 1); graph.HorizontalAlignment = HorizontalAlignment.Left; stack.Children.Add(graph); }
        _message.Margin = new Thickness(0, 3, 0, 0);
        stack.Children.Add(_message);
        return stack;
    }

    private Panel Vertical(List<string> ids)
    {
        var grid = new Grid { MinWidth = 168 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var row = 0;
        void Add(UIElement element, int column, int span = 1) { Grid.SetRow(element, row); Grid.SetColumn(element, column); Grid.SetColumnSpan(element, span); grid.Children.Add(element); }
        foreach (var id in ids)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            if (id == "graph") { var graph = Graph(double.NaN, 36); graph.Margin = new Thickness(0, 4, 0, 5); Add(graph, 0, 2); row++; continue; }
            var big = id == "fps";
            var label = Text(ShortLabel(id), big ? 13 : 11.5, _label); label.Margin = new Thickness(0, 1, 18, big ? 4 : 1);
            Add(label, 0);
            var value = Pair(id, big ? 24 : 13, 11); value.HorizontalAlignment = HorizontalAlignment.Right; value.Margin = new Thickness(0, 1, 0, 1);
            Add(value, 1);
            row++;
        }
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _message.Margin = new Thickness(0, 3, 0, 0);
        Add(_message, 0, 2);
        return grid;
    }

    private Panel Horizontal(List<string> ids)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var id in ids)
        {
            if (line.Children.Count > 0)
                line.Children.Add(new Border { Width = 1, Margin = new Thickness(10, 4, 10, 4), Background = Paint("#FFFFFF", 0.22) });
            if (id == "graph") { var graph = Graph(130, 20); graph.VerticalAlignment = VerticalAlignment.Center; line.Children.Add(graph); continue; }
            if (id != "game") { var label = Text(ShortLabel(id), 11, _label); label.Margin = new Thickness(0, 0, 6, 1); line.Children.Add(label); }
            line.Children.Add(Pair(id, id == "fps" ? 17 : 14, 11));
        }
        _message.Margin = new Thickness(line.Children.Count > 0 ? 12 : 0, 0, 0, 1);
        line.Children.Add(_message);
        return line;
    }

    private static string ShortLabel(string id) => Translator.Tr(OverlayMetrics.Find(id)?.Short ?? "");

    /// <summary>Troca só o que mudou. Devolve true se algum texto mudou (a janela pode ter mudado de tamanho).</summary>
    public bool Update(OverlayReading reading)
    {
        var changed = false;
        foreach (var (id, value, unit) in _cells)
        {
            var v = OverlayMetrics.Read(id, reading, _s);
            changed |= value.Set(v.Text, !_s.ColorByLimit ? _text : v.Tone switch { OverlayTone.Good => _good, OverlayTone.Warn => _warn, OverlayTone.Bad => _bad, _ => _text });
            // Sem leitura, só o traço: "— GB" parece um valor
            if (unit is not null) changed |= unit.Set(v.HasValue ? v.Unit : "", _label);
        }
        _graph?.Update(reading.Frames?.Recent ?? Array.Empty<double>());
        changed |= _message.Set(reading.Message ?? "", _label);
        var visibility = string.IsNullOrEmpty(reading.Message) ? Visibility.Collapsed : Visibility.Visible;
        if (_message.Visibility != visibility) { _message.Visibility = visibility; changed = true; }
        return changed;
    }

    /// <summary>
    /// Texto com sombra opcional. A sombra é o mesmo texto 1 px abaixo, em preto: o efeito de desfoque do WPF custaria
    /// uma passada de renderização inteira a cada atualização.
    /// </summary>
    private sealed class OverlayText : Grid
    {
        private readonly TextBlock _front = new() { Tag = Translator.SystemDataTag }, _back;
        public OverlayText(bool shadow)
        {
            _back = new TextBlock { Foreground = Brushes.Black, Margin = new Thickness(1, 1, -1, -1), Visibility = shadow ? Visibility.Visible : Visibility.Collapsed, Tag = Translator.SystemDataTag };
            Children.Add(_back); Children.Add(_front);
        }
        private IEnumerable<TextBlock> Both => new[] { _back, _front };
        public FontFamily FontFamily { set { foreach (var t in Both) t.FontFamily = value; } }
        public double FontSize { set { foreach (var t in Both) t.FontSize = value; } }
        public FontWeight FontWeight { set { foreach (var t in Both) t.FontWeight = value; } }
        public Brush Foreground { set => _front.Foreground = value; }
        public string Text { set => Set(value, _front.Foreground); }
        public bool Set(string text, Brush brush)
        {
            if (!ReferenceEquals(_front.Foreground, brush)) _front.Foreground = brush;
            if (_front.Text == text) return false;
            _front.Text = text; if (_back.Visibility == Visibility.Visible) _back.Text = text;
            return true;
        }
    }

    /// <summary>Tempo de cada quadro, em barras. Uma linha marca o limite "bom" de FPS.</summary>
    private sealed class FrameTimeGraph : FrameworkElement
    {
        private readonly Brush _good, _warn, _bad;
        private readonly Pen _line;
        private readonly OverlaySettings _s;
        private IReadOnlyList<double> _values = Array.Empty<double>();

        public FrameTimeGraph(Brush good, Brush warn, Brush bad, Brush line, OverlaySettings s)
        {
            _good = good; _warn = warn; _bad = bad; _s = s;
            _line = new Pen(line, 1) { DashStyle = new DashStyle(new double[] { 3, 4 }, 0) }; _line.Freeze();
        }

        public void Update(IReadOnlyList<double> values) { if (values.Count == 0 && _values.Count == 0) return; _values = values; InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            double width = ActualWidth, height = ActualHeight;
            if (width <= 0 || height <= 0) return;
            var target = 1000.0 / _s.FpsGood;
            // Escala: três vezes o alvo, para o quadro normal ocupar um terço e o engasgo aparecer inteiro
            var max = target * 3;
            var y = height - target / max * height;
            dc.DrawLine(_line, new Point(0, y), new Point(width, y));
            if (_values.Count == 0) return;
            var bars = Math.Min(_values.Count, (int)(width / 2));
            var step = width / Math.Max(bars, (int)(width / 2));
            StreamGeometry? good = null, warn = null, bad = null;
            StreamGeometryContext? goodC = null, warnC = null, badC = null;
            for (var i = 0; i < bars; i++)
            {
                var ms = _values[_values.Count - bars + i];
                var tone = !_s.ColorByLimit ? OverlayTone.Good : OverlayMetrics.FpsTone(ms > 0 ? 1000 / ms : 0, _s);
                ref var geometry = ref good; ref var context = ref goodC;
                if (tone == OverlayTone.Warn) { geometry = ref warn; context = ref warnC; }
                else if (tone == OverlayTone.Bad) { geometry = ref bad; context = ref badC; }
                context ??= (geometry = new StreamGeometry()).Open();
                var h = Math.Clamp(ms / max, 0.03, 1) * height;
                var x = width - (bars - i) * step;
                context.BeginFigure(new Point(x, height), true, true);
                context.PolyLineTo(new[] { new Point(x, height - h), new Point(x + step * 0.7, height - h), new Point(x + step * 0.7, height) }, false, false);
            }
            foreach (var (geometry, context, brush) in new[] { (good, goodC, _good), (warn, warnC, _warn), (bad, badC, _bad) })
            {
                if (context is null) continue;
                context.Close(); geometry!.Freeze();
                dc.DrawGeometry(brush, null, geometry);
            }
        }
    }
}
