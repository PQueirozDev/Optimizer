using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using PQueirozOptimizer;
using PQueirozOptimizer.Services;

/// <summary>Opções novas de Personalizar Windows: cada uma liga, desliga e é lida de volta, num registro de teste.</summary>
internal static class CustomizeTests
{
    [DllImport("advapi32.dll")] private static extern int RegOverridePredefKey(IntPtr hive, IntPtr replacement);

    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
        Console.WriteLine("PASS " + message);
    }

    public static void Run()
    {
        var all = ((IEnumerable<WindowsSetting>)typeof(WindowsCustomizeService).GetMethod("AllSettings", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!).ToList();
        Check(all.Select(s => s.Title).Distinct().Count() == all.Count, $"Personalizar: {all.Count} opções sem título repetido");
        Translator.IsEnglish = true;
        var missing = all.SelectMany(s => new[] { s.Category, s.Title, s.Description }).Distinct().Where(text => Translator.Tr(text) == text && text != "Widgets").ToList();
        Translator.IsEnglish = false;
        Check(missing.Count == 0, "Personalizar: toda opção tem tradução para o inglês" + (missing.Count == 0 ? "" : ": " + string.Join(" | ", missing)));

        var titles = new[]
        {
            "Nunca combinar as janelas", "Dicas e sugestões no menu Iniciar", "Abas do navegador no Alt + Tab", "Início no painel lateral", "Galeria no painel lateral",
            "Detectar o tipo de cada pasta", "Rede ligada na suspensão, com a bateria", "Barras de rolagem sempre visíveis", "Detalhes técnicos na tela azul", "Drivers pelo Windows Update",
            "Aplicativos do fabricante ao conectar aparelhos", "Programas instalados pela placa-mãe (WPBT)", "Sobreposição multiplano (MPO)",
        };
        // HKCU e HKLM deste processo passam a apontar para uma chave temporária: nada do Windows real é alterado
        var path = @"Software\QrztweaksTeste-" + Guid.NewGuid().ToString("N");
        using (var sandbox = Registry.CurrentUser.CreateSubKey(path))
        using (var user = sandbox.CreateSubKey("HKCU"))
        using (var machine = sandbox.CreateSubKey("HKLM"))
        {
            var failures = new List<string>();
            try
            {
                if (RegOverridePredefKey((IntPtr)unchecked((int)0x80000001), user.Handle.DangerousGetHandle()) != 0
                    || RegOverridePredefKey((IntPtr)unchecked((int)0x80000002), machine.Handle.DangerousGetHandle()) != 0) throw new Exception("Registro de teste indisponível");
                foreach (var title in titles)
                {
                    var setting = all.Single(s => s.Title == title);
                    var initial = setting.Read();
                    setting.Write(!initial); if (setting.Read() == initial) failures.Add(title + " (alterar)");
                    setting.Write(initial); if (setting.Read() != initial) failures.Add(title + " (voltar)");
                }
            }
            finally
            {
                RegOverridePredefKey((IntPtr)unchecked((int)0x80000001), IntPtr.Zero);
                RegOverridePredefKey((IntPtr)unchecked((int)0x80000002), IntPtr.Zero);
            }
            Check(failures.Count == 0, $"Personalizar: {titles.Length} opções novas ligam, desligam e voltam ao padrão" + (failures.Count == 0 ? "" : ": " + string.Join(", ", failures)));
        }
        Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);

        Check(MainWindow.MatchesSearch("Rede ligada na suspensão, com a bateria", "SUSPENSAO rede") && !MainWindow.MatchesSearch("Barra de tarefas", "mouse") && MainWindow.MatchesSearch("Qualquer", " "),
            "Personalizar: a busca ignora acentos, maiúsculas e a ordem das palavras");
    }
}
