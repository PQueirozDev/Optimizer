using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PQueirozOptimizer.Controls;

/// <summary>
/// Gráfico de linha leve (QrzChart): um OnRender por leitura, sem animação contínua. Curva suave monotônica
/// (não inventa picos entre os pontos), área em gradiente que some embaixo, grade quase invisível, ponto final
/// destacado e o valor de cada ponto ao passar o mouse. Valores nulos viram buracos: o que não foi medido não é
/// desenhado como se fosse zero. Aceita uma segunda série na mesma escala (sem área), com a dica das duas juntas.
/// </summary>
public sealed class LineChart : FrameworkElement
{
    private readonly List<double?> _values = new();
    private readonly List<double?> _second = new();
    private int? _hover;
    public int Capacity { get; set; } = 60;
    /// <summary>Teto fixo do eixo (ex.: 100 para %). Null = acompanha o maior valor.</summary>
    public double? Maximum { get; set; }
    /// <summary>Piso do teto automático (ex.: 40 ms no ping), para uma linha quase parada não parecer um serrote.</summary>
    public double MinimumScale { get; set; } = 1;
    public string Unit { get; set; } = "";
    public string StrokeKey { get; set; } = "ChartLineBrush";
    /// <summary>Recurso da área; null = gradiente da própria cor da linha, que some embaixo.</summary>
    public string? FillKey { get; set; }
    public bool ShowScale { get; set; } = true;
    public bool ShowGrid { get; set; } = true;
    public bool ShowEndDot { get; set; } = true;
    /// <summary>Eixos com rótulos: escala numa coluna à esquerda e o tempo ("há 5 min" a "agora") embaixo.</summary>
    public bool ShowAxes { get; set; }
    /// <summary>Cor da segunda série (sem área preenchida).</summary>
    public string SecondStrokeKey { get; set; } = "ChartSecondaryBrush";
    /// <summary>Texto da segunda série na dica.</summary>
    public Func<double, string>? SecondFormat { get; set; }
    /// <summary>Intervalo entre leituras, para a dica dizer "há 12 s"; 0 = sem tempo na dica.</summary>
    public double SecondsPerSample { get; set; }
    /// <summary>Texto do valor na dica (padrão: número + unidade).</summary>
    public Func<double, string>? Format { get; set; }

    public LineChart()
    {
        SnapsToDevicePixels = true;
        MinHeight = 40;
        // Fundo transparente para receber o mouse em toda a área do gráfico
        Cursor = Cursors.Cross;
    }

    /// <summary>Sem isto o gráfico não existe para o leitor de tela, mesmo com AutomationProperties.Name.</summary>
    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new System.Windows.Automation.Peers.FrameworkElementAutomationPeer(this);

    public void Push(double? value)
    {
        _values.Add(value is { } v && (double.IsNaN(v) || double.IsInfinity(v)) ? null : value);
        while (_values.Count > Capacity) _values.RemoveAt(0);
        InvalidateVisual();
    }

    public void SetValues(IEnumerable<double?> values) => SetValues(values, null);

    /// <summary>Troca as leituras; a segunda série (opcional) tem o mesmo número de pontos da primeira.</summary>
    public void SetValues(IEnumerable<double?> values, IEnumerable<double?>? second)
    {
        _values.Clear();
        _values.AddRange(values);
        _second.Clear();
        if (second != null) _second.AddRange(second);
        Capacity = Math.Max(Capacity, _values.Count);
        InvalidateVisual();
    }

    public double? Latest => _values.LastOrDefault(v => v.HasValue);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var left = ShowAxes ? AxisWidth : 0;
        var w = ActualWidth - left;
        if (w <= 0 || _values.Count == 0) return;
        var step = w / Math.Max(1, Capacity - 1);
        var offset = Capacity - _values.Count;
        var index = (int)Math.Round((e.GetPosition(this).X - left) / step) - offset;
        index = Math.Clamp(index, 0, _values.Count - 1);
        if (_hover != index) { _hover = index; InvalidateVisual(); }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover is null) return;
        _hover = null;
        InvalidateVisual();
    }

    private const double AxisWidth = 48, AxisHeight = 22;

    /// <summary>Tempo por extenso: segundos até 2 min, minutos depois disso.</summary>
    private static string Ago(double seconds)
    {
        var total = (int)Math.Round(seconds);
        if (total < 60 || (total < 120 && total % 60 != 0)) return string.Format(Services.Translator.Tr("há {0} s"), total);
        return string.Format(Services.Translator.Tr("há {0} min"), total % 60 == 0 ? (total / 60).ToString(CultureInfo.CurrentCulture) : $"{total / 60}:{total % 60:00}");
    }

    private string Describe(double value) => Format?.Invoke(value) ?? Number(value);

    // Textos da escala se repetem a cada desenho: ficam guardados até o tema (ou a resolução) mudar
    private readonly Dictionary<string, FormattedText> _labels = new();
    private Brush? _labelBrush; private double _labelDpi;
    private FormattedText AxisLabel(string text, Brush brush, double dpi)
    {
        if (!ReferenceEquals(_labelBrush, brush) || _labelDpi != dpi || _labels.Count > 24) { _labels.Clear(); _labelBrush = brush; _labelDpi = dpi; }
        if (!_labels.TryGetValue(text, out var label)) _labels[text] = label = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, ScaleFace, 12, brush, dpi);
        return label;
    }

    private string Number(double value) => $"{value.ToString(value < 10 && value % 1 != 0 ? "0.#" : "0", CultureInfo.CurrentCulture)}{Unit}";

    private Pen? _baselinePen;
    private Brush? _baselineBrush;
    // Canetas e pincéis derivados do tema: refeitos só quando o tema troca o pincel (o gráfico redesenha a cada segundo)
    private Pen? _gridPen; private Brush? _gridBrush;
    private Pen? _linePen; private Brush? _ringBrush, _strokeBrush;
    private Typeface? _scaleFace;
    private Typeface ScaleFace => _scaleFace ??= new Typeface(TryFindResource("MonoFont") as FontFamily ?? new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private Pen? _secondPen; private Brush? _secondBrush;
    private readonly List<Point> _segment = new();

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight)); // área de mouse
        // Área da curva: com eixos, sobra uma coluna à esquerda e uma linha embaixo para os rótulos
        var left = ShowAxes ? AxisWidth : 0;
        var w = ActualWidth - left; var h = ActualHeight - (ShowAxes ? AxisHeight : 0);
        if (w <= 0 || h <= 0) return;
        var stroke = TryFindResource(StrokeKey) as Brush ?? Brushes.SteelBlue;
        var fill = FillKey is { } key ? TryFindResource(key) as Brush : AreaFor(stroke);
        var grid = TryFindResource("ChartGridBrush") as Brush ?? Brushes.Transparent;
        var muted = TryFindResource("MutedBrush") as Brush ?? Brushes.Gray;
        var text = TryFindResource("TextBrush") as Brush ?? Brushes.White;
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var presentCount = 0; var highest = double.MinValue;
        foreach (var v in _values) if (v is { } value) { presentCount++; if (value > highest) highest = value; }
        foreach (var v in _second) if (v is { } value) { presentCount++; if (value > highest) highest = value; }
        var max = Maximum ?? (presentCount == 0 ? 1 : Math.Max(MinimumScale, highest * 1.2));
        double Y(double v) => h - Math.Clamp(v / max, 0, 1) * (h - 8) - 4;
        if (ShowGrid)
        {
            if (_gridPen is null || !ReferenceEquals(_gridBrush, grid)) { _gridPen = new Pen(grid, 1); _gridPen.Freeze(); _gridBrush = grid; }
            for (var i = ShowAxes ? 0 : 1; i < (ShowAxes ? 5 : 4); i++)
            {
                var y = Math.Round(ShowAxes ? Y(max * i / 4) : h * i / 4) + 0.5;
                dc.DrawLine(_gridPen, new Point(left, y), new Point(left + w, y));
            }
        }
        // Sem dados e sem teto fixo, a escala ("1") não significa nada
        if (Maximum is not null || presentCount > 0)
        {
            if (ShowAxes)
            {
                for (var i = 0; i <= 2; i++)
                {
                    var label = AxisLabel(Number(max * i / 2), muted, dpi);
                    dc.DrawText(label, new Point(left - 10 - label.Width, Math.Clamp(Y(max * i / 2) - label.Height / 2, 0, h - label.Height + 4)));
                }
            }
            else if (ShowScale) dc.DrawText(AxisLabel(Number(max), muted, dpi), new Point(4, 2));
        }
        if (ShowAxes && SecondsPerSample > 0 && presentCount > 0)
        {
            dc.DrawText(AxisLabel(Ago(Capacity * SecondsPerSample), muted, dpi), new Point(left, h + 6));
            var now = AxisLabel(Services.Translator.Tr("agora"), muted, dpi);
            dc.DrawText(now, new Point(left + w - now.Width, h + 6));
        }
        if (presentCount == 0)
        {
            // Ainda sem leitura: linha de base tracejada onde a curva vai aparecer, em vez de um vazio. A caneta só é
            // recriada quando o tema troca o pincel (sem sensor, o gráfico redesenha a cada amostra vazia)
            var baseBrush = TryFindResource("BorderBrush") as Brush ?? Brushes.Gray;
            if (_baselinePen is null || !ReferenceEquals(_baselineBrush, baseBrush))
            {
                _baselinePen = new Pen(baseBrush, 1) { DashStyle = new DashStyle(new double[] { 3, 4 }, 0) };
                _baselinePen.Freeze();
                _baselineBrush = baseBrush;
            }
            dc.DrawLine(_baselinePen, new Point(left, Math.Round(h - 4) + 0.5), new Point(left + w, Math.Round(h - 4) + 0.5));
            return;
        }
        var step = w / Math.Max(1, Capacity - 1);
        var offset = Capacity - _values.Count;
        if (_linePen is null || !ReferenceEquals(_strokeBrush, stroke))
        {
            _linePen = LinePen(stroke);
            var ringBrush = stroke.Clone(); ringBrush.Opacity = 0.28; ringBrush.Freeze();
            _ringBrush = ringBrush;
            _strokeBrush = stroke;
        }

        // A segunda série fica por baixo e sem área: só a principal é preenchida
        if (_second.Count > 0)
        {
            var second = TryFindResource(SecondStrokeKey) as Brush ?? muted;
            if (_secondPen is null || !ReferenceEquals(_secondBrush, second)) { _secondPen = LinePen(second); _secondBrush = second; }
            DrawSeries(dc, _second, _secondPen, second, null, left, offset, step, h, max);
        }
        var last = DrawSeries(dc, _values, _linePen, stroke, fill, left, offset, step, h, max);

        // Ponto final: miolo na cor da linha com um anel translúcido (sem desfoque, custa o mesmo que um círculo)
        if (ShowEndDot && _hover is null && last is { } end && _values[^1] is not null)
        {
            dc.DrawEllipse(_ringBrush, null, end, 6, 6);
            dc.DrawEllipse(stroke, null, end, 3, 3);
        }

        // Dica do ponto sob o mouse: linha guia, ponto e o valor (com há quanto tempo foi lido)
        if (_hover is not { } index || index >= _values.Count) return;
        var hv = _values[index]; var hs = index < _second.Count ? _second[index] : null;
        if (hv is null && hs is null) return;
        var x = left + (index + offset) * step;
        var guide = new Pen(muted, 1) { DashStyle = new DashStyle(new double[] { 2, 3 }, 0) }; guide.Freeze();
        dc.DrawLine(guide, new Point(Math.Round(x) + 0.5, 0), new Point(Math.Round(x) + 0.5, h));
        if (hs is { } sv) dc.DrawEllipse(text, new Pen(_secondBrush, 2), new Point(x, Y(sv)), 3.6, 3.6);
        if (hv is { } mv) dc.DrawEllipse(text, new Pen(stroke, 2), new Point(x, Y(mv)), 3.6, 3.6);
        var ago = SecondsPerSample > 0 ? (_values.Count - 1 - index) * SecondsPerSample : -1;
        var parts = new List<string>(3);
        if (hv is { } a) parts.Add(Describe(a));
        if (hs is { } b) parts.Add(SecondFormat?.Invoke(b) ?? Number(b));
        if (ago > 0.5) parts.Add(Ago(ago));
        var ft = new FormattedText(string.Join("  ·  ", parts), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, ScaleFace, 12, text, dpi);
        var boxW = ft.Width + 16; var boxH = ft.Height + 10;
        var top = Math.Min(hv is { } m1 ? Y(m1) : h, hs is { } s1 ? Y(s1) : h);
        var bx = Math.Clamp(x - boxW / 2, 0, Math.Max(0, ActualWidth - boxW));
        var by = top - boxH - 10 < 0 ? Math.Min(top + 10, Math.Max(0, h - boxH)) : top - boxH - 10;
        var bg = TryFindResource("CardElevatedBrush") as Brush ?? Brushes.Black;
        var border = TryFindResource("BorderBrush") as Brush ?? Brushes.Gray;
        dc.DrawRoundedRectangle(bg, new Pen(border, 1), new Rect(bx, by, boxW, boxH), 4, 4);
        dc.DrawText(ft, new Point(bx + 8, by + 5));
    }

    private static Pen LinePen(Brush brush)
    {
        var pen = new Pen(brush, 1.75) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    /// <summary>Desenha uma série: cada trecho contínuo (sem nulos) vira uma curva. Devolve o último ponto medido.</summary>
    private Point? DrawSeries(DrawingContext dc, List<double?> values, Pen pen, Brush stroke, Brush? fill, double left, int offset, double step, double h, double max)
    {
        Point? last = null;
        _segment.Clear();
        for (var i = 0; i < values.Count; i++)
        {
            if (values[i] is not { } v) { DrawSegment(dc, pen, stroke, fill, h); continue; }
            var p = new Point(left + (i + offset) * step, h - Math.Clamp(v / max, 0, 1) * (h - 8) - 4);
            _segment.Add(p);
            last = p;
        }
        DrawSegment(dc, pen, stroke, fill, h);
        return last;
    }

    private void DrawSegment(DrawingContext dc, Pen pen, Brush stroke, Brush? fill, double h)
    {
        var segment = _segment;
        if (segment.Count >= 2)
        {
            // Com dois pontos colados na borda direita a área vira um bloco sólido: só a linha até haver três
            if (fill != null && segment.Count >= 3)
            {
                var area = new StreamGeometry();
                using (var ctx = area.Open())
                {
                    ctx.BeginFigure(new Point(segment[0].X, h), true, true);
                    ctx.LineTo(segment[0], false, false);
                    Smooth(ctx, segment);
                    ctx.LineTo(new Point(segment[^1].X, h), false, false);
                }
                area.Freeze();
                dc.DrawGeometry(fill, null, area);
            }
            var line = new StreamGeometry();
            using (var ctx = line.Open())
            {
                ctx.BeginFigure(segment[0], false, false);
                Smooth(ctx, segment);
            }
            line.Freeze();
            dc.DrawGeometry(null, pen, line);
        }
        else if (segment.Count == 1) dc.DrawEllipse(stroke, null, segment[0], 2, 2);
        segment.Clear();
    }

    private double[] _dx = Array.Empty<double>(), _slope = Array.Empty<double>(), _m = Array.Empty<double>();
    private Brush? _area;
    private Color _areaColor;

    /// <summary>Malha de pontos da cor da linha sob a curva (o mesmo desenho do ChartFillBrush, para qualquer cor).</summary>
    private Brush? AreaFor(Brush stroke)
    {
        if (stroke is not SolidColorBrush solid) return TryFindResource("ChartFillBrush") as Brush;
        if (_area != null && _areaColor == solid.Color) return _area;
        _areaColor = solid.Color;
        return _area = Services.ThemeService.DotPattern(Color.FromArgb(0x80, solid.Color.R, solid.Color.G, solid.Color.B));
    }

    /// <summary>
    /// Curva cúbica monotônica (Fritsch–Carlson): passa por todos os pontos e não ultrapassa os valores vizinhos,
    /// então a linha fica suave sem desenhar máximos ou mínimos que não foram medidos.
    /// </summary>
    private void Smooth(StreamGeometryContext ctx, List<Point> p)
    {
        var n = p.Count;
        if (n < 3) { for (var i = 1; i < n; i++) ctx.LineTo(p[i], true, true); return; }
        // Rascunhos reaproveitados entre desenhos (o gráfico redesenha a cada segundo)
        if (_m.Length < n) { _dx = new double[n]; _slope = new double[n]; _m = new double[n]; }
        var dx = _dx; var slope = _slope; var m = _m;
        for (var i = 0; i < n - 1; i++) { dx[i] = p[i + 1].X - p[i].X; slope[i] = dx[i] == 0 ? 0 : (p[i + 1].Y - p[i].Y) / dx[i]; }
        m[0] = slope[0]; m[n - 1] = slope[n - 2];
        for (var i = 1; i < n - 1; i++) m[i] = slope[i - 1] * slope[i] <= 0 ? 0 : (slope[i - 1] + slope[i]) / 2;
        for (var i = 0; i < n - 1; i++)
        {
            if (slope[i] == 0) { m[i] = 0; m[i + 1] = 0; continue; }
            var a = m[i] / slope[i]; var b = m[i + 1] / slope[i];
            var s = a * a + b * b;
            if (s > 9) { var t = 3 / Math.Sqrt(s); m[i] = t * a * slope[i]; m[i + 1] = t * b * slope[i]; }
        }
        for (var i = 0; i < n - 1; i++)
        {
            var c1 = new Point(p[i].X + dx[i] / 3, p[i].Y + m[i] * dx[i] / 3);
            var c2 = new Point(p[i + 1].X - dx[i] / 3, p[i + 1].Y - m[i + 1] * dx[i] / 3);
            ctx.BezierTo(c1, c2, p[i + 1], true, true);
        }
    }
}
