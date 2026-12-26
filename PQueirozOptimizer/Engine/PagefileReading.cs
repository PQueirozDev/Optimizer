using System.IO;
using Microsoft.Win32;

namespace PQueirozOptimizer.Engine;

public enum PagefileState { Unknown, SystemManaged, Configured, Off }

/// <summary>Configuração do arquivo de paginação. O app só avisa quando ele está desligado; nunca muda nada.</summary>
public static class PagefileReading
{
    public const string OffTitle = "O arquivo de paginação está desligado";
    public const string OffDetail = "Sem ele, programas e jogos podem fechar quando a memória acaba. Deixe o Windows gerenciar o tamanho.";

    /// <param name="value">Conteúdo de PagingFiles; null = ausente ou ilegível, o que não prova nada.</param>
    public static PagefileState Classify(object? value)
    {
        if (value is not string[] lines) return PagefileState.Unknown;
        var files = lines.Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (files.Count == 0) return PagefileState.Off;
        return files.All(f => f.TrimStart().StartsWith("?:", StringComparison.Ordinal) || f.TrimEnd().EndsWith(" 0 0", StringComparison.Ordinal)) ? PagefileState.SystemManaged : PagefileState.Configured;
    }

    public static PagefileState Read()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management");
            return Classify(key?.GetValue("PagingFiles"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return PagefileState.Unknown; }
    }
}
