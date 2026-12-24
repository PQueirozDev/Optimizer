using System.IO;
using System.Text.Json;

namespace PQueirozOptimizer.Services;

/// <summary>Resumo medido de uma partida. Só números de quadros: nada do jogo é lido.</summary>
public sealed record MatchReport(string Game, DateTime Start, double Seconds, int Frames, double AverageFps, double Low1Fps, double? Low01Fps, int Stutters, bool Turbo)
{
    public double StuttersPerMinute => Seconds > 0 ? Stutters / (Seconds / 60) : 0;
}

/// <summary>
/// Junta os quadros do jogo em primeiro plano enquanto o overlay está ligado. Guarda um histograma de tamanho fixo em vez
/// de cada quadro: uma noite inteira de jogo ocupa a mesma memória que um minuto.
/// </summary>
public sealed class MatchRecorder
{
    // Faixas de 0,05 ms até 200 ms; acima disso cai na última
    private const double BucketMs = 0.05;
    private const int Buckets = 4000;
    /// <summary>Acima de 1 s não é quadro lento: é carregamento, pausa ou Alt+Tab.</summary>
    public const double PauseMs = 1000;
    public const int MinimumSeconds = 120, MinimumFrames = 1000;

    private readonly int[] _histogram = new int[Buckets + 1];
    private double _lastPresent, _sumMs, _smooth;
    private int _frames, _stutters;
    private DateTime _start;
    private bool _turbo;

    public string? Game { get; private set; }
    public int ProcessId { get; private set; }

    public void Begin(int pid, string game, DateTime now, bool turbo)
    {
        Array.Clear(_histogram);
        _lastPresent = _sumMs = _smooth = 0; _frames = _stutters = 0;
        Game = game; ProcessId = pid; _start = now; _turbo = turbo; _resync = false;
    }

    private bool _resync;

    /// <summary>O jogo saiu da frente (Alt+Tab): os quadros que ele desenhou em segundo plano não entram na conta.</summary>
    public void Pause() => _resync = true;

    /// <summary>Recebe os instantes de apresentação da janela atual e conta só os que ainda não entraram.</summary>
    public void Add(IReadOnlyList<double> presents, bool turbo)
    {
        // Ligar ou desligar o Turbo no meio da partida: o resumo só diz "com Turbo" se valeu do início ao fim
        _turbo &= turbo;
        if (_resync) { _resync = false; if (presents.Count > 0) _lastPresent = presents[^1]; return; }
        foreach (var at in presents)
        {
            if (at <= _lastPresent) continue;
            var delta = at - _lastPresent;
            var first = _lastPresent == 0;
            _lastPresent = at;
            if (first || delta >= PauseMs) continue;
            _histogram[Math.Min(Buckets, (int)(delta / BucketMs))]++;
            _sumMs += delta; _frames++;
            // Engasgo: quadro que demorou mais que o dobro da média recente e pelo menos 25 ms
            if (_smooth > 0 && delta > 25 && delta > _smooth * 2) _stutters++;
            else _smooth = _smooth == 0 ? delta : _smooth * 0.95 + delta * 0.05;
        }
    }

    /// <summary>Fecha a partida. Null se foi curta demais para dizer algo.</summary>
    public MatchReport? End()
    {
        var game = Game; Game = null; ProcessId = 0;
        if (game is null || _frames < MinimumFrames || _sumMs < MinimumSeconds * 1000) return null;
        return new MatchReport(game, _start, Math.Round(_sumMs / 1000, 1), _frames, Math.Round(_frames * 1000 / _sumMs, 1),
            Math.Round(1000 / Percentile(0.99), 1), Math.Round(1000 / Percentile(0.999), 1), _stutters, _turbo);
    }

    private double Percentile(double p)
    {
        var target = (long)Math.Floor(_frames * p); long seen = 0;
        for (var i = 0; i <= Buckets; i++) { seen += _histogram[i]; if (seen > target) return (i + 0.5) * BucketMs; }
        return Buckets * BucketMs;
    }
}

/// <summary>As últimas 200 partidas, em disco.</summary>
public sealed class MatchStore
{
    public const int Max = 200;
    private readonly string _path;
    private readonly object _gate = new();
    public static MatchStore Default { get; } = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PQueirozOptimizer", "matches.json"));
    public MatchStore(string path) => _path = path;

    public IReadOnlyList<MatchReport> List()
    {
        lock (_gate)
        {
            try { return File.Exists(_path) ? JsonSerializer.Deserialize<List<MatchReport>>(File.ReadAllText(_path)) ?? new() : new(); }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new List<MatchReport>(); }
        }
    }

    public void Add(MatchReport report)
    {
        lock (_gate)
        {
            var list = List().Append(report).TakeLast(Max).ToList();
            try { Directory.CreateDirectory(Path.GetDirectoryName(_path)!); SafeFile.WriteAllText(_path, JsonSerializer.Serialize(list)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public void Clear() { lock (_gate) { try { File.Delete(_path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } } }

    public sealed record Comparison(string Game, int With, int Without, double Low1With, double Low1Without, double AverageWith, double AverageWithout);

    /// <summary>
    /// Com e sem Turbo, por jogo, pela mediana. Só compara com pelo menos duas partidas de cada lado: uma partida isolada
    /// muda mais pelo mapa do que pelo Windows.
    /// </summary>
    public static IReadOnlyList<Comparison> Compare(IEnumerable<MatchReport> matches) =>
        matches.GroupBy(m => m.Game, StringComparer.OrdinalIgnoreCase).Select(g =>
        {
            var with = g.Where(m => m.Turbo).ToList(); var without = g.Where(m => !m.Turbo).ToList();
            return with.Count < 2 || without.Count < 2 ? null
                : new Comparison(g.Key, with.Count, without.Count, Median(with.Select(m => m.Low1Fps)), Median(without.Select(m => m.Low1Fps)), Median(with.Select(m => m.AverageFps)), Median(without.Select(m => m.AverageFps)));
        }).OfType<Comparison>().ToList();

    private static double Median(IEnumerable<double> values)
    {
        var v = values.OrderBy(x => x).ToArray();
        return v.Length % 2 == 1 ? v[v.Length / 2] : (v[v.Length / 2 - 1] + v[v.Length / 2]) / 2;
    }
}
