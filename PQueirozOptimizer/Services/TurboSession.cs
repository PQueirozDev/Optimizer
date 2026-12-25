namespace PQueirozOptimizer.Services;

/// <summary>
/// Vida da sessão do Turbo dentro do app: recupera na abertura, observa o jogo para devolver tudo quando ele fechar e
/// devolve ao sair. É do processo, não da janela (que é recriada na troca de idioma).
/// </summary>
public static class TurboSession
{
    private static System.Threading.Timer? _timer;
    private static int _polling;

    /// <summary>A sessão mudou fora da página (jogo fechou, recuperação). Chega fora da thread da interface.</summary>
    public static event Action? Changed;
    /// <summary>Texto do último encerramento automático, para a página mostrar.</summary>
    public static string? LastNotice { get; private set; }

    public static void Watch(TurboService service, Func<bool> gameRunning, int periodMs = 10_000)
    {
        StopWatching();
        LastNotice = null;
        var watch = new TurboGameWatch();
        var attempts = 0; var stopping = false;
        System.Threading.Timer? own = null;
        own = new System.Threading.Timer(_ =>
        {
            if (Interlocked.Exchange(ref _polling, 1) == 1) return;
            try
            {
                // Um disparo atrasado de uma sessão anterior não pode encerrar a nova
                if (!ReferenceEquals(_timer, own)) return;
                service.ReleaseChildren();
                var ended = watch.Poll(gameRunning());
                if (!ended) attempts = 0; // leitura boa: um erro passageiro antigo não conta mais
                if (!ended || !ReferenceEquals(_timer, own)) return;
                stopping = true;
                var done = service.Stop().Count == 0;
                // Falhou: tenta de novo nas próximas verificações antes de desistir
                if (!done && ++attempts < 3) return;
                StopWatching();
                LastNotice = done ? "O jogo fechou e o Turbo devolveu tudo." : "O jogo fechou, mas parte da restauração ficou pendente.";
                Changed?.Invoke();
            }
            catch (Exception ex) when (TurboService.Expected(ex))
            {
                // Sem conseguir ler os processos, continua observando: só desiste se a falha for ao devolver
                if (!stopping || ++attempts < 3) return;
                StopWatching();
                LastNotice = "O jogo fechou, mas parte da restauração ficou pendente.";
                Changed?.Invoke();
            }
            finally { Volatile.Write(ref _polling, 0); }
        }, null, Timeout.Infinite, Timeout.Infinite);
        _timer = own;
        own.Change(periodMs, periodMs);
    }

    public static void StopWatching() { _timer?.Dispose(); _timer = null; }

    /// <summary>Abertura do app: devolve o que sobrou de uma queda ou de um reinício.</summary>
    public static Task RecoverAsync(ActivityLog log) => Task.Run(() =>
    {
        try
        {
            if (TurboService.Default(log).Recover() is not { } pending) return;
            LastNotice = pending.Count == 0 ? "O app foi fechado com o Turbo ligado. Tudo já foi devolvido." : "Parte do que o Turbo mudou ainda não voltou. Tente devolver de novo.";
            Changed?.Invoke();
        }
        catch (Exception ex) when (TurboService.Expected(ex)) { log.Write("ERROR", "Modo Turbo: a recuperação falhou: " + ex.Message); }
    });

    /// <summary>Fechamento do app: ninguém ficaria cuidando da sessão, então devolve tudo antes de sair.</summary>
    public static void Shutdown()
    {
        StopWatching();
        if (TurboService.Current is not { } service) return;
        try { if (service.Load() is { } journal && service.OwnedByThisProcess(journal)) service.Stop(); }
        catch (Exception ex) when (TurboService.Expected(ex)) { } // o diário fica para a próxima abertura
    }
}
