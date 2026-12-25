using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PQueirozOptimizer.Services;

/// <summary>Uma métrica do overlay: qual é e se aparece. A ordem na lista é a ordem na tela.</summary>
public sealed class OverlayMetricSetting
{
    public string Id { get; set; } = "";
    public bool Visible { get; set; } = true;
}

/// <summary>
/// Aparência e conteúdo do overlay. Todo valor lido de arquivo (antigo, importado, editado à mão) passa por
/// <see cref="Sanitize"/>, então a janela nunca recebe escala absurda, cor inválida ou métrica desconhecida.
/// </summary>
public sealed class OverlaySettings
{
    // Posição
    public string Anchor { get; set; } = "TopLeft";
    /// <summary>Posição livre (Anchor = Custom): fração de 0 a 1 do espaço que sobra no monitor.</summary>
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }
    public int MarginX { get; set; } = 16;
    public int MarginY { get; set; } = 16;
    /// <summary>"game" (monitor do jogo), "primary" ou o nome do monitor no Windows (\\.\DISPLAY2).</summary>
    public string Monitor { get; set; } = "game";

    // Aparência
    public string Layout { get; set; } = "Compact";
    public double Scale { get; set; } = 1.0;
    public string Font { get; set; } = "Cascadia Mono";
    public string Weight { get; set; } = "SemiBold";
    public string TextColor { get; set; } = "#FFFFFF";
    public string LabelColor { get; set; } = "#B8B8B8";
    public string BackgroundColor { get; set; } = "#000000";
    public double BackgroundOpacity { get; set; } = 0.72;
    public double TextOpacity { get; set; } = 1;
    public int CornerRadius { get; set; } = 10;
    public bool ShowBorder { get; set; } = true;
    public bool TextShadow { get; set; }

    // Cores por limite
    public bool ColorByLimit { get; set; } = true;
    public string GoodColor { get; set; } = "#4ADE80";
    public string WarnColor { get; set; } = "#FACC15";
    public string BadColor { get; set; } = "#F87171";
    public int FpsGood { get; set; } = 60;
    public int FpsWarn { get; set; } = 30;
    public int UsageWarn { get; set; } = 80;
    public int UsageBad { get; set; } = 95;
    public int TempWarn { get; set; } = 75;
    public int TempBad { get; set; } = 85;

    // Comportamento
    public int IntervalMs { get; set; } = 500;
    /// <summary>Quantos segundos de quadros entram no 1% e no 0,1% low.</summary>
    public int LowWindowSeconds { get; set; } = 30;
    public bool HideWithoutGame { get; set; }
    public bool OledShift { get; set; }

    public List<OverlayMetricSetting> Metrics { get; set; } = new();

    public static readonly string[] Anchors = { "TopLeft", "TopCenter", "TopRight", "MiddleLeft", "MiddleRight", "BottomLeft", "BottomCenter", "BottomRight", "Custom" };
    public static readonly string[] Layouts = { "Compact", "Vertical", "Horizontal" };
    public static readonly string[] Fonts = { "Cascadia Mono", "Consolas", "Segoe UI Variable Display", "Segoe UI", "Bahnschrift", "Arial", "Verdana" };
    public static readonly string[] Weights = { "Normal", "SemiBold", "Bold" };
    public static readonly int[] Intervals = { 250, 500, 1000, 2000 };
    public static readonly int[] LowWindows = { 10, 30, 60 };

    public bool IsVisible(string id) => Metrics.Any(m => m.Id == id && m.Visible);

    public OverlaySettings Clone() => JsonSerializer.Deserialize<OverlaySettings>(JsonSerializer.Serialize(this))!.Sanitize();

    /// <summary>Corrige tudo o que estiver fora do aceito. Devolve a própria instância.</summary>
    public OverlaySettings Sanitize()
    {
        static double Range(double value, double min, double max, double fallback) => double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
        static string OneOf(string? value, string[] options, string fallback) => options.FirstOrDefault(o => o.Equals(value, StringComparison.OrdinalIgnoreCase)) ?? fallback;
        static int Nearest(int value, int[] options) => options.OrderBy(o => Math.Abs((long)o - value)).First();

        Anchor = OneOf(Anchor, Anchors, "TopLeft");
        OffsetX = Range(OffsetX, 0, 1, 0); OffsetY = Range(OffsetY, 0, 1, 0);
        MarginX = Math.Clamp(MarginX, 0, 400); MarginY = Math.Clamp(MarginY, 0, 400);
        Monitor = Monitor is "game" or "primary" || Regex.IsMatch(Monitor ?? "", @"^\\\\\.\\DISPLAY\d{1,3}\z") ? Monitor! : "game";
        Layout = OneOf(Layout, Layouts, "Compact");
        Scale = Range(Scale, 0.6, 3, 1);
        Font = OneOf(Font, Fonts, Fonts[0]);
        Weight = OneOf(Weight, Weights, "SemiBold");
        TextColor = Hex(TextColor, "#FFFFFF"); LabelColor = Hex(LabelColor, "#B8B8B8"); BackgroundColor = Hex(BackgroundColor, "#000000");
        GoodColor = Hex(GoodColor, "#4ADE80"); WarnColor = Hex(WarnColor, "#FACC15"); BadColor = Hex(BadColor, "#F87171");
        BackgroundOpacity = Range(BackgroundOpacity, 0, 1, 0.72);
        // Abaixo de 30% o texto some sobre o jogo e o usuário acha que o overlay parou
        TextOpacity = Range(TextOpacity, 0.3, 1, 1);
        CornerRadius = Math.Clamp(CornerRadius, 0, 24);
        FpsGood = Math.Clamp(FpsGood, 2, 1000); FpsWarn = Math.Clamp(FpsWarn, 1, FpsGood - 1);
        UsageBad = Math.Clamp(UsageBad, 2, 100); UsageWarn = Math.Clamp(UsageWarn, 1, UsageBad - 1);
        TempBad = Math.Clamp(TempBad, 31, 120); TempWarn = Math.Clamp(TempWarn, 30, TempBad - 1);
        IntervalMs = Nearest(IntervalMs, Intervals);
        LowWindowSeconds = Nearest(LowWindowSeconds, LowWindows);

        // Métricas: sem repetidas nem desconhecidas; as que faltam (versão nova do app) entram desligadas no fim
        var clean = new List<OverlayMetricSetting>();
        foreach (var m in Metrics ?? new())
            if (m is not null && OverlayMetrics.Find(m.Id) is { } known && clean.All(c => c.Id != known.Id)) clean.Add(new() { Id = known.Id, Visible = m.Visible });
        if (clean.Count == 0) clean.AddRange(OverlayMetrics.DefaultVisible.Select(id => new OverlayMetricSetting { Id = id }));
        foreach (var known in OverlayMetrics.All.Where(k => clean.All(c => c.Id != k.Id))) clean.Add(new() { Id = known.Id, Visible = false });
        Metrics = clean;
        return this;
    }

    private static string Hex(string? value, string fallback) =>
        value is not null && Regex.IsMatch(value, @"^#[0-9A-Fa-f]{6}\z") ? value.ToUpperInvariant() : fallback;

    public void SetVisible(params string[] ids)
    {
        Metrics = ids.Select(id => new OverlayMetricSetting { Id = id }).ToList();
        Sanitize();
    }
}

/// <summary>Uma métrica disponível, com a origem do dado (mostrada na página, para ninguém achar que é estimativa).</summary>
public sealed record OverlayMetric(string Id, string Short, string Title, string Source);

/// <summary>O que o overlay desenha num instante. Null = não há leitura agora.</summary>
public sealed record OverlayReading(FrameStats? Frames, HardwareSample? Hardware, DateTime Now, string? Message = null);

public enum OverlayTone { Neutral, Good, Warn, Bad }

/// <summary>Valor já formatado de uma métrica. Sem leitura, o texto é "—", nunca zero nem estimativa.</summary>
public sealed record OverlayValue(string Text, string Unit, OverlayTone Tone)
{
    public bool HasValue => Text != OverlayMetrics.Missing;
}

public static class OverlayMetrics
{
    public const string Missing = "—";

    public static readonly OverlayMetric[] All =
    {
        new("fps", "FPS", "FPS", "Quadros apresentados no último segundo, contados pelo Windows (ETW)."),
        new("frametime", "MS", "Tempo de quadro", "Média do último segundo, em milissegundos."),
        new("avg", "MÉD", "FPS médio", "Média da janela escolhida abaixo."),
        new("low1", "1%", "1% low", "FPS do quadro no percentil 99 da janela. Precisa de 100 quadros."),
        new("low01", "0,1%", "0,1% low", "FPS do quadro no percentil 99,9 da janela. Precisa de 1.000 quadros."),
        new("graph", "", "Gráfico de tempo de quadro", "Os últimos quadros, um a um. Picos são engasgos."),
        new("cpu", "CPU", "Uso da CPU", "Contador do Windows."),
        new("cpuclock", "CLK", "Clock da CPU", "Frequência real informada pelo Windows."),
        new("gpu", "GPU", "Uso da GPU", "Motor 3D, o mesmo contador do Gerenciador de Tarefas."),
        new("gputemp", "TEMP", "Temperatura da GPU", "Sensor do driver NVIDIA. Em outras placas fica sem leitura."),
        new("vram", "VRAM", "Memória de vídeo", "Driver NVIDIA ou contador do Windows."),
        new("ram", "RAM", "Uso da RAM", "Memória física em uso."),
        new("ping", "PING", "Ping", "Resposta de 1.1.1.1 a cada 5 s. Não é o ping do servidor do jogo."),
        new("game", "JOGO", "Nome do jogo", "Processo em primeiro plano."),
        new("clock", "HORA", "Relógio", "Hora do Windows."),
    };

    public static readonly string[] DefaultVisible = { "fps", "frametime", "low1", "cpu", "gpu", "gputemp", "ram" };

    public static OverlayMetric? Find(string? id) => All.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public static OverlayValue Read(string id, OverlayReading r, OverlaySettings s)
    {
        var f = r.Frames; var h = r.Hardware;
        return id switch
        {
            "fps" => Fps(f?.Fps, s),
            "avg" => Fps(f?.AverageFps, s),
            "low1" => Fps(f?.Low1, s),
            "low01" => Fps(f?.Low01, s),
            "frametime" => f is { FrameTimeMs: > 0 } ? new(f.FrameTimeMs.ToString("0.0", CultureInfo.CurrentCulture), "ms", FpsTone(f.Fps, s)) : None("ms"),
            "cpu" => Usage(h?.Cpu, s),
            // GPU perto de 100% é o esperado num jogo: pintar de vermelho assustaria à toa
            "gpu" => h?.Gpu is { } gpu ? new(gpu.ToString("0", CultureInfo.CurrentCulture), "%", OverlayTone.Neutral) : None("%"),
            "ram" => Usage(h is { RamTotalGb: > 0 } ? h.Ram : null, s),
            "vram" => h is { VramUsedGb: { } used } ? new(used.ToString("0.0", CultureInfo.CurrentCulture), h.VramTotalGb is { } total ? $"/{total:0} GB" : "GB",
                h.VramTotalGb is > 0 ? High(used / h.VramTotalGb.Value * 100, s.UsageWarn, s.UsageBad) : OverlayTone.Neutral) : None("GB"),
            "cpuclock" => h?.CpuMhz is { } mhz ? new((mhz / 1000).ToString("0.0", CultureInfo.CurrentCulture), "GHz", OverlayTone.Neutral) : None("GHz"),
            "gputemp" => h?.GpuTempC is { } t ? new(t.ToString("0", CultureInfo.CurrentCulture), "°C", High(t, s.TempWarn, s.TempBad)) : None("°C"),
            "ping" => h?.PingMs is { } p ? new(p.ToString("0", CultureInfo.CurrentCulture), "ms", High(p, 60, 120)) : None("ms"),
            "game" => f is null ? None("") : new(f.ProcessName, "", OverlayTone.Neutral),
            "clock" => new(r.Now.ToString("HH:mm", CultureInfo.InvariantCulture), "", OverlayTone.Neutral),
            _ => None(""),
        };
    }

    private static OverlayValue None(string unit) => new(Missing, unit, OverlayTone.Neutral);
    private static OverlayValue Fps(double? value, OverlaySettings s) =>
        value is > 0 && double.IsFinite(value.Value) ? new(value.Value.ToString("0", CultureInfo.CurrentCulture), "", FpsTone(value.Value, s)) : None("");
    private static OverlayValue Usage(double? value, OverlaySettings s) =>
        value is { } v ? new(v.ToString("0", CultureInfo.CurrentCulture), "%", High(v, s.UsageWarn, s.UsageBad)) : None("%");
    public static OverlayTone FpsTone(double fps, OverlaySettings s) => fps >= s.FpsGood ? OverlayTone.Good : fps >= s.FpsWarn ? OverlayTone.Warn : OverlayTone.Bad;
    private static OverlayTone High(double value, double warn, double bad) => value >= bad ? OverlayTone.Bad : value >= warn ? OverlayTone.Warn : OverlayTone.Neutral;
}

/// <summary>Modelos prontos: trocam o visual e as métricas, e mantêm a posição e o monitor que o usuário escolheu.</summary>
public static class OverlayPresets
{
    public static readonly (string Id, string Title, string Detail)[] All =
    {
        ("minimal", "Mínimo", "Só o FPS, sem fundo."),
        ("competitive", "Competitivo", "Uma linha com FPS, tempo de quadro e 1% low."),
        ("complete", "Completo", "Tudo o que tem leitura, com gráfico."),
        ("streamer", "Streamer", "Grande e legível na transmissão."),
    };

    public static OverlaySettings Apply(string id, OverlaySettings current)
    {
        var s = new OverlaySettings
        {
            Anchor = current.Anchor, OffsetX = current.OffsetX, OffsetY = current.OffsetY, MarginX = current.MarginX, MarginY = current.MarginY, Monitor = current.Monitor,
            HideWithoutGame = current.HideWithoutGame, OledShift = current.OledShift, LowWindowSeconds = current.LowWindowSeconds,
            FpsGood = current.FpsGood, FpsWarn = current.FpsWarn, UsageWarn = current.UsageWarn, UsageBad = current.UsageBad, TempWarn = current.TempWarn, TempBad = current.TempBad,
        };
        switch (id)
        {
            case "minimal":
                s.Layout = "Compact"; s.BackgroundOpacity = 0; s.ShowBorder = false; s.TextShadow = true; s.Weight = "Bold";
                s.SetVisible("fps"); break;
            case "competitive":
                s.Layout = "Horizontal"; s.BackgroundOpacity = 0.55; s.CornerRadius = 8; s.IntervalMs = 500; s.ShowBorder = false;
                s.SetVisible("fps", "frametime", "low1"); break;
            case "complete":
                s.Layout = "Vertical"; s.BackgroundOpacity = 0.78;
                s.SetVisible("fps", "graph", "frametime", "avg", "low1", "low01", "cpu", "cpuclock", "gpu", "gputemp", "vram", "ram", "ping"); break;
            case "streamer":
                s.Layout = "Horizontal"; s.Scale = 1.5; s.BackgroundOpacity = 0.9; s.CornerRadius = 14; s.Font = "Bahnschrift"; s.IntervalMs = 1000;
                s.SetVisible("fps", "cpu", "gpu", "gputemp", "ram"); break;
        }
        return s.Sanitize();
    }
}

/// <summary>Tudo o que o overlay guarda: configuração padrão, uma por jogo e os atalhos globais.</summary>
public sealed class OverlayDocument
{
    public int Version { get; set; } = 2;
    public OverlaySettings Default { get; set; } = new();
    /// <summary>Chave: nome do executável em minúsculas, sem ".exe".</summary>
    public Dictionary<string, OverlaySettings> Games { get; set; } = new();
    public string ToggleHotkey { get; set; } = "Ctrl+Shift+F10";
    public string EditHotkey { get; set; } = "Ctrl+Shift+F11";
    public bool StartWithApp { get; set; }
    public bool RecordMatches { get; set; } = true;

    public const int MaxGames = 200;

    public static string GameKey(string? name)
    {
        var key = Path.GetFileName((name ?? "").Trim()).ToLowerInvariant();
        return key.EndsWith(".exe", StringComparison.Ordinal) ? key[..^4] : key;
    }

    /// <summary>Configuração que vale para o jogo em primeiro plano (a dele, se existir, ou a padrão).</summary>
    public OverlaySettings For(string? processName) =>
        processName is not null && Games.TryGetValue(GameKey(processName), out var game) ? game : Default;

    public OverlayDocument Sanitize()
    {
        Version = 2;
        Default = (Default ?? new()).Sanitize();
        Games = (Games ?? new()).Where(g => GameKey(g.Key).Length is > 0 and <= 120 && g.Value is not null)
            .GroupBy(g => GameKey(g.Key)).Take(MaxGames).ToDictionary(g => g.Key, g => g.First().Value.Sanitize());
        ToggleHotkey = OverlayHotkey.Parse(ToggleHotkey)?.ToString() ?? "";
        EditHotkey = OverlayHotkey.Parse(EditHotkey)?.ToString() ?? "";
        if (EditHotkey == ToggleHotkey) EditHotkey = "";
        return this;
    }
}

/// <summary>
/// Leitura e gravação do overlay. A versão 3 do app usava overlay.json; a nova grava overlay-v2.json e só lê o antigo
/// uma vez, para trazer as preferências. O antigo não é apagado: voltar para a versão anterior continua funcionando.
/// </summary>
public sealed class OverlayStore
{
    public const int MaxImportBytes = 256 * 1024;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, NumberHandling = JsonNumberHandling.AllowReadingFromString, PropertyNameCaseInsensitive = true };
    private readonly string _path, _legacyPath;

    public static OverlayStore Default { get; } = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PQueirozOptimizer"));

    public OverlayStore(string directory)
    {
        _path = Path.Combine(directory, "overlay-v2.json");
        _legacyPath = Path.Combine(directory, "overlay.json");
    }

    /// <summary>Aviso da última leitura (arquivo danificado), para a página mostrar.</summary>
    public string? LastWarning { get; private set; }

    public OverlayDocument Load()
    {
        LastWarning = null;
        _unreadable = false;
        if (File.Exists(_path))
        {
            if (Read(_path) is { } current) return current;
            if (IsLocked(_path))
            {
                // Preso por outro programa não é o mesmo que danificado: não grava por cima do que não deu para ler
                _unreadable = true;
                LastWarning = "O arquivo do overlay está em uso por outro programa. As mudanças desta vez não serão gravadas.";
                return new OverlayDocument().Sanitize();
            }
            // Danificado: guarda uma cópia para o usuário e segue com a gravação anterior, se ela estiver boa
            try { File.Copy(_path, _path + ".danificado", true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (File.Exists(_path + ".bak") && Read(_path + ".bak") is { } backup) { LastWarning = "O arquivo do overlay estava danificado. A configuração anterior foi recuperada."; return backup; }
            LastWarning = "O arquivo do overlay estava danificado e foi substituído pela configuração padrão.";
        }
        return MigrateLegacy();
    }

    private bool _unreadable;

    private static bool IsLocked(string path)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try { using var _ = File.OpenRead(path); return false; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(60); }
        }
        return true;
    }

    private static OverlayDocument? Read(string path)
    {
        try { return JsonSerializer.Deserialize<OverlayDocument>(File.ReadAllText(path), Options)?.Sanitize(); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException or ArgumentException) { return null; }
    }

    private OverlayDocument MigrateLegacy()
    {
        try
        {
            if (File.Exists(_legacyPath)) return new OverlayDocument { Default = FromLegacy(File.ReadAllText(_legacyPath)) }.Sanitize();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return new OverlayDocument().Sanitize();
    }

    /// <summary>Converte o overlay.json da versão 3 (canto, escala e seis linhas). Campos ilegíveis ficam no padrão.</summary>
    public static OverlaySettings FromLegacy(string json)
    {
        var s = new OverlaySettings();
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return s.Sanitize();
            bool Flag(string name, bool fallback) => root.TryGetProperty(name, out var v) ? v.ValueKind switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => fallback } : fallback;
            if (root.TryGetProperty("Corner", out var corner) && corner.ValueKind == JsonValueKind.String) s.Anchor = corner.GetString()!;
            if (root.TryGetProperty("Scale", out var scale) && scale.ValueKind == JsonValueKind.Number && scale.TryGetDouble(out var value)) s.Scale = value;
            var gpu = Flag("ShowGpu", true);
            var rows = new (string Id, bool On)[]
            {
                ("fps", true), ("frametime", Flag("ShowFrameTime", true)), ("low1", Flag("ShowLow", true)), ("game", true), ("cpu", Flag("ShowCpu", true)),
                ("cpuclock", Flag("ShowClock", false)), ("gpu", gpu), ("gputemp", gpu), ("ram", Flag("ShowRam", true)),
            };
            s.Metrics = rows.Select(r => new OverlayMetricSetting { Id = r.Id, Visible = r.On }).ToList();
        }
        catch (JsonException) { }
        return s.Sanitize();
    }

    public bool Save(OverlayDocument document)
    {
        if (_unreadable) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            // A gravação boa anterior fica como reserva
            if (File.Exists(_path) && Read(_path) is not null) File.Copy(_path, _path + ".bak", true);
            SafeFile.WriteAllText(_path, JsonSerializer.Serialize(document.Sanitize(), Options));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    public static string Export(OverlaySettings settings) => JsonSerializer.Serialize(new ExportFile { Format = ExportFile.Name, Settings = settings }, Options);

    /// <summary>Lê um arquivo exportado. Erro claro se não for do overlay; valores fora do limite são corrigidos.</summary>
    public static OverlaySettings Import(string json)
    {
        if (json.Length > MaxImportBytes) throw new InvalidDataException("O arquivo é grande demais para ser uma configuração do overlay.");
        ExportFile? file;
        try { file = JsonSerializer.Deserialize<ExportFile>(json, Options); }
        catch (Exception ex) when (ex is JsonException or NotSupportedException) { throw new InvalidDataException("O arquivo não é uma configuração de overlay válida.", ex); }
        if (file is not { Format: ExportFile.Name, Settings: { } settings }) throw new InvalidDataException("O arquivo não é uma configuração de overlay do Qrztweaks.");
        return settings.Sanitize();
    }

    private sealed class ExportFile
    {
        public const string Name = "qrztweaks-overlay";
        public string Format { get; set; } = "";
        public int Version { get; set; } = 2;
        public OverlaySettings? Settings { get; set; }
    }
}

/// <summary>Atalho global: pelo menos um modificador e uma tecla. Texto no formato "Ctrl+Shift+F10".</summary>
public sealed record OverlayHotkey(bool Ctrl, bool Alt, bool Shift, string Key)
{
    public static OverlayHotkey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        bool ctrl = false, alt = false, shift = false; string? key = null;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) ctrl = true;
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) alt = true;
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) shift = true;
            else if (key is null && VirtualKeyOf(part.ToUpperInvariant()) != 0) key = part.ToUpperInvariant();
            else return null;
        }
        // Sem Ctrl nem Alt o atalho roubaria uma tecla de jogo ou de digitação
        return key is null || !(ctrl || alt) ? null : new(ctrl, alt, shift, key);
    }

    public uint Modifiers => (Alt ? 1u : 0) | (Ctrl ? 2u : 0) | (Shift ? 4u : 0) | 0x4000; // MOD_NOREPEAT
    public uint VirtualKey => VirtualKeyOf(Key);

    private static uint VirtualKeyOf(string key)
    {
        if (key.Length == 1 && (key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9')) return key[0];
        if (Regex.Match(key, @"^F([1-9]|1\d|2[0-4])$") is { Success: true } f) return 0x6F + uint.Parse(f.Groups[1].Value, CultureInfo.InvariantCulture);
        return key switch { "INSERT" => 0x2D, "DELETE" => 0x2E, "HOME" => 0x24, "END" => 0x23, "PAGEUP" => 0x21, "PAGEDOWN" => 0x22, _ => 0 };
    }

    public override string ToString() => (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + Key;
}

/// <summary>Conta de posição do overlay, em pixels do monitor. Separada da janela para poder ser testada.</summary>
public static class OverlayPlacement
{
    public readonly record struct Area(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    public static (int X, int Y) Compute(OverlaySettings s, Area monitor, int width, int height, double dpi = 1, int shift = 0)
    {
        int freeX = Math.Max(0, monitor.Width - width), freeY = Math.Max(0, monitor.Height - height);
        int marginX = Math.Min(freeX, (int)Math.Round(s.MarginX * dpi)), marginY = Math.Min(freeY, (int)Math.Round(s.MarginY * dpi));
        double x, y;
        if (s.Anchor == "Custom") { x = freeX * s.OffsetX; y = freeY * s.OffsetY; }
        else
        {
            x = s.Anchor.EndsWith("Right", StringComparison.Ordinal) ? freeX - marginX : s.Anchor.EndsWith("Center", StringComparison.Ordinal) ? freeX / 2.0 : marginX;
            y = s.Anchor.StartsWith("Bottom", StringComparison.Ordinal) ? freeY - marginY : s.Anchor.StartsWith("Middle", StringComparison.Ordinal) ? freeY / 2.0 : marginY;
        }
        // Proteção OLED: poucos pixels para dentro da tela, nunca para fora
        x += x > freeX / 2.0 ? -shift : shift; y += y > freeY / 2.0 ? -shift : shift;
        return (monitor.Left + (int)Math.Clamp(Math.Round(x), 0, freeX), monitor.Top + (int)Math.Clamp(Math.Round(y), 0, freeY));
    }

    /// <summary>Onde o usuário soltou a janela vira fração do espaço livre: vale em qualquer resolução.</summary>
    public static (double X, double Y) ToFraction(int left, int top, Area monitor, int width, int height)
    {
        double freeX = monitor.Width - width, freeY = monitor.Height - height;
        return (freeX <= 0 ? 0 : Math.Clamp((left - monitor.Left) / freeX, 0, 1), freeY <= 0 ? 0 : Math.Clamp((top - monitor.Top) / freeY, 0, 1));
    }
}
