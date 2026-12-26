using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using PQueirozOptimizer;
using PQueirozOptimizer.Engine;
using PQueirozOptimizer.Services;

/// <summary>Telas do "Otimizar agora", do "Desfazer tudo" e da pergunta da taxa com dados inventados: nada é lido nem aplicado no Windows.</summary>
internal static class AutoScreens
{
    const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
    static void Set(MainWindow window, string field, object? value) => typeof(MainWindow).GetField(field, Flags)!.SetValue(window, value);
    static void Stage(MainWindow window, string field, string stage) { var f = typeof(MainWindow).GetField(field, Flags)!; f.SetValue(window, Enum.Parse(f.FieldType, stage)); }
    static void Open(MainWindow window, string page) => typeof(MainWindow).GetMethod("NavigateTo", Flags)!.Invoke(window, new object[] { page });

    public static IEnumerable<(string Name, Action Show)> All(MainWindow window, string root)
    {
        var (plan, good, partial, nothing, blocked) = Task.Run(AutoOptimizeTests.SampleRuns).GetAwaiter().GetResult(); // fora da thread da tela, que as esperas travariam
        var (undoPlan, undoGood, partialPlan, undoPartial) = Task.Run(() => AutoOptimizeTests.SampleUndo(root)).GetAwaiter().GetResult();
        void Auto(string stage, AutoPlan? p, AutoResult? r = null, AutoBlock? block = null)
        {
            Stage(window, "_autoStage", stage); Set(window, "_autoPlan", p); Set(window, "_autoResult", r); Set(window, "_autoBlock", block); Open(window, "auto");
        }
        void Undo(string stage, UndoResult? r = null, UndoPlan? p = null) { Stage(window, "_undoStage", stage); Set(window, "_undoPlan", p ?? undoPlan); Set(window, "_undoResult", r); Set(window, "_undoBlock", null); Open(window, "undo"); }
        yield return ("auto-confirmacao", () => Auto("Ready", plan));
        yield return ("auto-andamento", () =>
        {
            var steps = (Dictionary<string, AutoStepState>)typeof(MainWindow).GetField("_autoSteps", Flags)!.GetValue(window)!;
            steps.Clear();
            foreach (var id in new[] { AutoOptimizer.RestoreStep, "power.qrz" }) steps[id] = AutoStepState.Done;
            steps["net.deliveryopt"] = AutoStepState.Failed; steps["privacy.suggestions"] = AutoStepState.Running;
            Auto("Running", plan);
        });
        yield return ("auto-resultado-bom", () => Auto("Finished", plan, good));
        yield return ("auto-resultado-parcial", () => Auto("Finished", plan, partial));
        yield return ("auto-nada-a-fazer", () => Auto("Ready", nothing));
        yield return ("auto-ponto-falhou", () => Auto("Finished", plan, blocked));
        yield return ("desfazer-confirmacao", () => Undo("Ready"));
        yield return ("desfazer-confirmacao-com-restos", () => Undo("Ready", null, partialPlan));
        yield return ("desfazer-andamento", () => { Set(window, "_undoCurrent", "Ajustes do Windows"); Undo("Running"); });
        yield return ("desfazer-tudo-voltou", () => Undo("Finished", undoGood));
        yield return ("desfazer-parcial", () => Undo("Finished", undoPartial));
        yield return ("novidades", () => Open(window, "patchnotes"));
        yield return ("manter-taxa", () =>
        {
            Undo("Ready");
            var args = new object?[] { 144, null, (Action<bool>)(_ => { }) };
            var content = (UIElement)typeof(MainWindow).GetMethod("RefreshRatePromptContent", Flags)!.Invoke(window, args)!;
            var card = new Border { Child = content, Width = 440, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            card.SetResourceReference(Border.BackgroundProperty, "CardBgBrush");
            var host = (Panel)typeof(MainWindow).GetField("ContentHost", Flags)!.GetValue(window)!;
            host.Children.Clear(); host.Children.Add(card);
        });
    }

    /// <summary>Volta ao estado inicial para as páginas seguintes não mostrarem os dados inventados.</summary>
    public static void Reset(MainWindow window) { Stage(window, "_autoStage", "Idle"); Stage(window, "_undoStage", "Idle"); }
}
