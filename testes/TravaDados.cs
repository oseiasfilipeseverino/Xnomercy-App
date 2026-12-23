#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using XnomercyApp.Network;

/// <summary>
/// Trava dos dados de verdade. Entra em todo teste desta pasta pelo Directory.Build.targets e
/// roda antes da primeira linha dele: se o app fosse usar uma pasta de dados fora da
/// temporária, o teste para aqui, sem criar, gravar nem apagar nada. Quando o teste acaba,
/// ela confere se as pastas de verdade ficaram como estavam; se não ficaram, ele reprova.
///
/// Mora do lado do teste porque o código do app é justamente o que está à prova. Em 22/12/2026
/// a escolha da pasta estava quebrada, e um teste apagou dados de quem desenvolve.
/// </summary>
internal static class TravaDados
{
    /// <summary>A pasta de dados deste teste, sempre dentro da temporária.</summary>
    internal static string Pasta { get; private set; } = "";

    /// <summary>
    /// As pastas de verdade: a dos dados, a de passagem dela e a antiga, que é a do instalador
    /// (MudancaDosDados.cs). Nenhuma pode nascer, mudar nem sumir por causa de um teste.
    /// </summary>
    internal static readonly string[] DeVerdade = new[] { "XnomercyApp-dados", "XnomercyApp-dados.vindo", "XnomercyApp" }
        .Select(n => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), n)).ToArray();

    [ModuleInitializer]
    internal static void Conferir()
    {
        Vigiar(DeVerdade);
        string temp = Path.GetFullPath(Path.GetTempPath());
        string? pedida = Environment.GetEnvironmentVariable("XNOMERCY_DADOS");
#if PASTA_PROPRIA
        pedida = null;   // PastaPropria no .csproj: uma pasta só deste teste, mesmo dentro do rodar.ps1
#endif
        if (string.IsNullOrWhiteSpace(pedida))
            Environment.SetEnvironmentVariable("XNOMERCY_DADOS", Path.Combine(temp, "xnomercy_teste_" + Guid.NewGuid().ToString("N")));

        // O valor que o app vai usar de verdade, e não o que foi pedido a ele.
        Pasta = Path.GetFullPath(PastaDados.Raiz);
        if (Pasta.StartsWith(temp, StringComparison.OrdinalIgnoreCase)) return;

        Console.WriteLine($"  FALHA  os dados deste teste iriam para fora da pasta temporaria ({Pasta}); parei antes de tocar em qualquer arquivo");
        Environment.Exit(1);
    }

    /// <summary>Olha as pastas agora e de novo quando o teste acabar. Mudou: o teste reprova.</summary>
    internal static void Vigiar(string[] pastas)
    {
        var antes = Olhar(pastas);
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            var depois = Olhar(pastas);
            var mudou = antes.Except(depois).Select(x => "antes   " + x).Concat(depois.Except(antes).Select(x => "depois  " + x)).ToList();
            if (mudou.Count == 0) return;
            Console.WriteLine("  FALHA  uma pasta de dados de verdade mudou durante este teste (se o app estava aberto, foi ele)");
            foreach (var m in mudou) Console.WriteLine("         " + m);
            Environment.ExitCode = 1;
        };
    }

    // Só o primeiro nível, só lendo: nome, tamanho e data. De uma pasta de dentro, só se existe,
    // porque o conteúdo delas muda sozinho com o app aberto (navegador, instalador).
    private static string[] Olhar(string[] pastas) => pastas.SelectMany(p => new[] { $"{p} existe: {Directory.Exists(p)}" }
        .Concat(!Directory.Exists(p) ? Array.Empty<string>() : new DirectoryInfo(p).GetFileSystemInfos()
            .Select(i => i is FileInfo f ? $"{f.FullName}  {f.Length} bytes  {f.LastWriteTime:dd/MM/yyyy HH:mm:ss}" : i.FullName + "\\"))).ToArray();
}
