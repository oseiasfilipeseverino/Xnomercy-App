using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using XnomercyApp.Network;

// Tudo aqui acontece entre pastas inventadas, dentro da temporária. As de verdade só aparecem
// no Program.Main do app, que nenhum teste chama (ver TravaDados.cs).
int falhas = 0;
void Checar(bool cond, string rotulo) { if (!cond) falhas++; Console.WriteLine($"  {(cond ? "ok   " : "FALHA")}  {rotulo}"); }

// O que a 1.1.14 deixa na pasta: os arquivos da pessoa, o login e o que é do instalador.
string[] daPessoa = { "adaptadores.log", "baus.json", "baus.json.bak", "energia_pendente.json", "errors.log", "errors.log.1", "items_cache.json",
                      "items_cache.json.etag", "sessions.json", "sessions.json.bak", "versao_vista.txt", @"outra\dentro\nota.txt" };
string[] doVelopack = { "Update.exe", "XnomercyApp.exe", ".portable", @"current\XnomercyApp.exe", @"current\sq.version", @"packages\XnomercyApp-1.1.14-full.nupkg", @"packages\.betaId" };
const string Cookies = @"WebView2\EBWebView\Default\Network\Cookies";

// Cada caso tem o seu par de pastas.
(string Antiga, string Nova) Caso(string nome)
{
    var aqui = Directory.CreateDirectory(Path.Combine(TravaDados.Pasta, nome)).FullName;
    return (Path.Combine(aqui, "XnomercyApp"), Path.Combine(aqui, "XnomercyApp-dados"));
}
void Escrever(string pasta, IEnumerable<string> nomes, string conteudo, int horas = 0)
{
    foreach (var nome in nomes)
    {
        var p = Path.Combine(pasta, nome);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, $"{nome}: {conteudo}");
        File.SetLastWriteTimeUtc(p, new DateTime(2026, 12, 1, 12, 34, 56, DateTimeKind.Utc).AddHours(horas++));
    }
}
void Como1114(string pasta, string conteudo = "inventado", int horas = 0) =>
    Escrever(pasta, daPessoa.Concat(doVelopack).Append(Cookies), conteudo, horas);

// Nome, data e conteúdo de tudo o que há numa pasta.
string[] Foto(string pasta, string[]? so = null) =>
    !Directory.Exists(pasta) ? new[] { "a pasta não existe" }
    : Directory.GetFiles(pasta, "*", SearchOption.AllDirectories)
        .Select(p => (Cheio: p, Nome: Path.GetRelativePath(pasta, p))).Where(x => so == null || so.Contains(x.Nome))
        .OrderBy(x => x.Nome, StringComparer.Ordinal)
        .Select(x => $"{x.Nome} {File.GetLastWriteTimeUtc(x.Cheio):O} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(x.Cheio)))}").ToArray();
bool Igual(string[] a, string[] b) => a.SequenceEqual(b);
string Log(string pasta) => File.Exists(Path.Combine(pasta, "errors.log")) ? File.ReadAllText(Path.Combine(pasta, "errors.log")) : "";

// Segura um arquivo aberto, sem deixar mudar de lugar: o navegador saindo, o antivírus.
FileStream Preso(string pasta, string nome, FileShare deixa = FileShare.ReadWrite) =>
    new(Path.Combine(pasta, nome), FileMode.Open, FileAccess.Read, deixa);
// O mesmo, mas esperando o arquivo aparecer. Devolve se chegou a segurar.
Task<bool> PrenderQuandoAparecer(string arquivo, int ms) => Task.Run(() =>
{
    for (var relogio = Stopwatch.StartNew(); relogio.ElapsedMilliseconds < 10000;)
        try { using (new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { Thread.Sleep(ms); return true; } }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Yield(); }
    return false;
});

Console.WriteLine("-- 1. primeira abertura da versao nova: os dados mudam de pasta");
{
    var (a, n) = Caso("1");
    Como1114(a);
    var eram = Foto(a, daPessoa); var tudo = Foto(a);
    // Um atalho de pasta (juncao) para fora: nao e' para ir atras do que esta do outro lado.
    string fora = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(a)!, "de fora")).FullName, atalho = Path.Combine(a, "atalho");
    File.WriteAllText(Path.Combine(fora, "x.txt"), "x");
    Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{atalho}\" \"{fora}\"") { RedirectStandardOutput = true })!.WaitForExit();
    Checar(File.Exists(Path.Combine(atalho, "x.txt")), "preparo: ha um atalho para outra pasta");
    PastaDados.Escolher(a, n);
    Checar(!Directory.Exists(Path.Combine(n, "atalho")) && File.Exists(Path.Combine(fora, "x.txt")), "o atalho nao e' seguido");
    Directory.Delete(atalho);   // so' o atalho
    Checar(PastaDados.Raiz == n && Environment.GetEnvironmentVariable("XNOMERCY_DADOS") != n, "o app passa a usar a pasta nova, e nao a que a XNOMERCY_DADOS pede");
    Checar(Igual(Foto(n, daPessoa), eram) && eram.Length == daPessoa.Length, $"foi tudo o que e' da pessoa, igual e com a mesma data ({Foto(n, daPessoa).Length} de {daPessoa.Length} arquivos: .bak, logs e pasta de dentro)");
    Checar(Foto(n, doVelopack).Length == 0, $"nada do instalador foi ({string.Join(", ", Foto(n, doVelopack).Select(x => x.Split(' ')[0]))})");
    Checar(File.Exists(Path.Combine(n, Cookies)) && !Directory.Exists(Path.Combine(a, "WebView2")), "o login foi junto e nao ficou nenhum para tras");
    Checar(Igual(Foto(a), tudo.Where(x => !x.StartsWith("WebView2")).ToArray()), "os arquivos antigos continuam la, iguais");
    Checar(!Directory.Exists(n + ".vindo"), "nao sobrou pasta de passagem");
}

Console.WriteLine("\n-- 2. pessoa nova");
{
    var (a, n) = Caso("2");
    Escrever(a, doVelopack, "inventado");
    PastaDados.Escolher(a, n);
    Checar(PastaDados.Raiz == n && Directory.Exists(n) && Foto(n).Length == 0, "instalou agora: a pasta nova nasce vazia, e o app a usa");
    var (a2, n2) = Caso("2b");
    PastaDados.Escolher(a2, n2);
    Checar(PastaDados.Raiz == n2 && Directory.Exists(n2) && !Directory.Exists(a2), "sem a pasta antiga (versao portatil): igual, e ela nao e' criada");
}

Console.WriteLine("\n-- 3. a pasta nova ja existe: nao mexe em nada");
{
    var (a, n) = Caso("3");
    Escrever(a, daPessoa.Concat(doVelopack), "antigo", horas: 500);   // mais novo que o da pasta nova, e mesmo assim nao vale
    Escrever(n, new[] { "sessions.json", Cookies }, "novo");
    var antes = Foto(a).Concat(Foto(n)).ToArray();
    PastaDados.Escolher(a, n);
    Checar(PastaDados.Raiz == n && Igual(Foto(a).Concat(Foto(n)).ToArray(), antes), "as duas pastas ficam como estavam");
}

Console.WriteLine("\n-- 4. um arquivo preso: usa a antiga inteira, e a abertura seguinte conclui");
foreach (var (como, deixa) in new[] { ("fechado para todos", FileShare.None), ("outro programa gravando nele", FileShare.ReadWrite) })
{
    var (a, n) = Caso("4-" + deixa);
    Como1114(a);
    var antes = Foto(a);
    using (new FileStream(Path.Combine(a, "sessions.json"), FileMode.Open, deixa == FileShare.None ? FileAccess.Read : FileAccess.ReadWrite, deixa))
        PastaDados.Escolher(a, n);
    Checar(PastaDados.Raiz == a && !Directory.Exists(n) && !Directory.Exists(n + ".vindo"), $"{como}: nada pela metade ({Path.GetFileName(PastaDados.Raiz)})");
    string log = Log(a);
    Checar(log.Contains("sessions.json") && !log.Contains(TravaDados.Pasta), "o errors.log diz qual arquivo, sem o caminho da pessoa");
    Checar(Igual(Foto(a).Where(x => !x.StartsWith("errors.log ")).ToArray(), antes.Where(x => !x.StartsWith("errors.log ")).ToArray()), "a antiga continua inteira, com o login");
    PastaDados.Escolher(a, n);
    Checar(PastaDados.Raiz == n && Foto(n, daPessoa).Length == daPessoa.Length && File.Exists(Path.Combine(n, Cookies)), "na abertura seguinte, foi tudo");
}
{
    var (a, n) = Caso("4b");
    Como1114(a);
    File.WriteAllText(n, "um arquivo com o nome da pasta");
    PastaDados.Escolher(a, n);
    Checar(PastaDados.Raiz == a && !Directory.Exists(n + ".vindo"), "nome ja ocupado por um arquivo: o app abre com a antiga");
}

Console.WriteLine("\n-- 5. o PC desligou no meio da copia: recomeca do zero");
{
    var (a, n) = Caso("5");
    Como1114(a);
    Escrever(n + ".vindo", new[] { "sessions.json", "sobra.txt", @"sobra\x.txt" }, "pela met");
    var eram = Foto(a, daPessoa);
    PastaDados.Escolher(a, n);
    Checar(PastaDados.Raiz == n && Igual(Foto(n, daPessoa), eram) && !File.Exists(Path.Combine(n, "sobra.txt")) && !Directory.Exists(Path.Combine(n, "sobra")), "a pasta de passagem velha nao entra na nova");

    var (a2, n2) = Caso("5b");
    Como1114(a2);
    Escrever(n2 + ".vindo", new[] { "sobra.txt" }, "pela met");
    using (Preso(n2 + ".vindo", "sobra.txt")) PastaDados.Escolher(a2, n2);
    Checar(PastaDados.Raiz == a2 && !Directory.Exists(n2), "a velha presa por outro programa: usa a antiga");
    PastaDados.Escolher(a2, n2);
    Checar(PastaDados.Raiz == n2 && Foto(n2, daPessoa).Length == daPessoa.Length && !File.Exists(Path.Combine(n2, "sobra.txt")), "e a abertura seguinte conclui");
}

Console.WriteLine("\n-- 6. antivirus segurando a copia na hora de dar o nome a pasta");
foreach (var (ms, passa) in new[] { (700, true), (4000, false) })
{
    var (a, n) = Caso("6-" + ms);
    Como1114(a);
    File.WriteAllBytes(Path.Combine(a, "items_cache.json"), RandomNumberGenerator.GetBytes(40_000_000));   // tempo de prender o primeiro arquivo
    var preso = PrenderQuandoAparecer(Path.Combine(n + ".vindo", "adaptadores.log"), ms);
    var relogio = Stopwatch.StartNew();
    PastaDados.Escolher(a, n);
    var levou = relogio.ElapsedMilliseconds;
    if (passa) Checar(PastaDados.Raiz == n && Foto(n, daPessoa).Length == daPessoa.Length && levou >= 600, $"segurou por {ms} ms: insiste e conclui ({levou} ms)");
    else Checar(PastaDados.Raiz == a && !Directory.Exists(n) && levou < 4000, $"segurou por {ms} ms: desiste e usa a antiga ({levou} ms)");
    Checar(await preso, "preparo: o arquivo ficou mesmo preso");
    if (!passa) { PastaDados.Escolher(a, n); Checar(PastaDados.Raiz == n && Foto(n, daPessoa).Length == daPessoa.Length, "e a abertura seguinte conclui"); }
}

Console.WriteLine("\n-- 7. o navegador da versao anterior ainda segura o login");
{
    var (a, n) = Caso("7");
    Como1114(a);
    var solta = PrenderQuandoAparecer(Path.Combine(a, Cookies), 1500);
    Thread.Sleep(200);
    PastaDados.Escolher(a, n);
    Checar(await solta && File.Exists(Path.Combine(n, Cookies)) && !Directory.Exists(Path.Combine(a, "WebView2")), "soltou em 1,5 s: o login foi na mesma abertura");

    foreach (var entrouDeNovo in new[] { false, true })
    {
        (a, n) = Caso("7-" + entrouDeNovo);
        Como1114(a);
        var relogio = Stopwatch.StartNew();
        using (Preso(a, Cookies)) PastaDados.Escolher(a, n);
        Checar(PastaDados.Raiz == n && Foto(n, daPessoa).Length == daPessoa.Length && !Directory.Exists(Path.Combine(n, "WebView2")) && relogio.ElapsedMilliseconds < 5000,
               $"nao soltou: o app abre com os dados na nova, e a pessoa entra de novo ({relogio.ElapsedMilliseconds} ms)");
        Checar(Log(n).Contains("login") && !Log(n).Contains(TravaDados.Pasta), "o errors.log da pasta nova diz que o login ficou");
        if (entrouDeNovo) Escrever(n, new[] { Cookies }, "login de agora");
        PastaDados.Escolher(a, n);
        Checar(!Directory.Exists(Path.Combine(a, "WebView2")) && File.ReadAllText(Path.Combine(n, Cookies)).Contains(entrouDeNovo ? "login de agora" : "inventado"),
               entrouDeNovo ? "abertura seguinte, ja com login novo: o antigo e' apagado, e nao fica sessao esquecida no PC" : "abertura seguinte, sem login novo: o antigo ainda serve e vai para a nova");
    }
}

Console.WriteLine("\n-- 8. desinstalar: os dados ficam, o login nao");
{
    var (_, n) = Caso("8");
    Escrever(n, daPessoa.Append(Cookies), "inventado");
    var dados = Foto(n, daPessoa);
    var solta = PrenderQuandoAparecer(Path.Combine(n, Cookies), 1500);
    Thread.Sleep(200);
    MudancaDosDados.ApagarLogin(n, TimeSpan.FromSeconds(10));
    Checar(await solta && !Directory.Exists(Path.Combine(n, "WebView2")), "apaga o login, mesmo com o navegador ainda fechando");
    Checar(Igual(Foto(n), dados), "e so' ele");

    Escrever(n, new[] { Cookies }, "inventado");
    var relogio = Stopwatch.StartNew();
    using (Preso(n, Cookies)) MudancaDosDados.ApagarLogin(n, TimeSpan.FromSeconds(1));
    Checar(relogio.ElapsedMilliseconds < 3000 && Igual(Foto(n, daPessoa), dados), $"se nao soltar, desiste no prazo e nao derruba o desinstalador ({relogio.ElapsedMilliseconds} ms com prazo de 1 s)");
    var (_, n2) = Caso("8b");
    MudancaDosDados.ApagarLogin(n2, TimeSpan.FromSeconds(10));
    Checar(!Directory.Exists(n2), "sem a pasta nova: nao faz nada");
}

Console.WriteLine("\n-- 9. Setup.exe rodado por cima da 1.1.14: o instalador muda o nome da pasta antiga e a apaga no fim");
{
    var (a, n) = Caso("9");
    string certa = a + ".Zz9Yy8Xx7Ww6Vv5U";
    Como1114(a + ".AbCdEfGh12345678", "de uma vez passada", horas: 0);
    Como1114(certa, "de agora", horas: 100);
    Escrever(a + ".0000000000000000", doVelopack, "sem dado nenhum", horas: 900);
    foreach (var outro in new[] { a + ".copia", a + ".12345678901234567", a + ".1234567890-23456", a + "X.AbCdEfGh12345678" }) Como1114(outro, "nao e' do instalador", horas: 900);
    Escrever(a, doVelopack, "a versao nova");
    string pai = Path.GetDirectoryName(a)!;
    var antes = Foto(pai);
    MudancaDosDados.Resgatar(a, n, TimeSpan.FromSeconds(15));
    Checar(Igual(Foto(n, daPessoa), Foto(certa, daPessoa)), "traz os dados da pasta certa: nome do instalador, com dados, a mais nova");
    Checar(Foto(n).Length == daPessoa.Length, $"so' os dados: nem login nem instalador ({Foto(n).Length} arquivos)");
    Checar(Igual(Foto(pai).Where(x => !x.StartsWith("XnomercyApp-dados")).ToArray(), antes), "so' le: as outras pastas ficam como estavam");
    PastaDados.Escolher(a, n);
    Checar(PastaDados.Raiz == n && Foto(n, daPessoa).Length == daPessoa.Length, "e o app abre com eles");

    Como1114(a + ".qqqqqqqqqqqqqqqq", "outra vez por cima", horas: 999);
    antes = Foto(n);
    MudancaDosDados.Resgatar(a, n, TimeSpan.FromSeconds(15));
    Checar(Igual(Foto(n), antes), "quem ja tem a pasta nova: nao mexe nela");

    var (a2, n2) = Caso("9b");
    Escrever(a2, doVelopack, "a versao nova");
    Escrever(a2 + ".0000000000000000", doVelopack, "sem dado nenhum");
    MudancaDosDados.Resgatar(a2, n2, TimeSpan.FromSeconds(15));
    Checar(!Directory.Exists(n2) && !Directory.Exists(n2 + ".vindo"), "instalacao nova, sem nada para trazer: nao cria nada");

    // O pior caso: abrir o arquivo nem da' erro nem volta.
    var (a3, n3) = Caso("9c");
    Como1114(a3 + ".AbCdEfGh12345678");
    Stopwatch relogio;
    using (Oplock.Pedir(Path.Combine(a3 + ".AbCdEfGh12345678", "sessions.json")))
    {
        relogio = Stopwatch.StartNew();
        MudancaDosDados.Resgatar(a3, n3, TimeSpan.FromSeconds(1));
        relogio.Stop();
        Checar(relogio.ElapsedMilliseconds is >= 900 and < 5000 && !Directory.Exists(n3), $"arquivo que nao abre nunca: desiste e devolve a vez ao instalador ({relogio.ElapsedMilliseconds} ms com prazo de 1 s)");
    }
    Thread.Sleep(1000);
    Checar(!Directory.Exists(n3) && !Directory.Exists(n3 + ".vindo"), "e a copia abandonada nao aparece depois");
}

Console.WriteLine("\n-- 10. no app de verdade (sem abrir: le o que foi compilado)");
{
    // As chamadas de um metodo, na ordem.
    static List<MethodBase> Chamadas(MethodBase m)
    {
        var il = m.GetMethodBody()!.GetILAsByteArray()!;
        var r = new List<MethodBase>();
        for (int i = 0; i + 4 < il.Length; i++)
        {
            int onde = il[i] == 0xFE && il[i + 1] == 0x06 ? i + 2   // ldftn: a funcao entregue ao gancho
                     : il[i] == OpCodes.Call.Value || il[i] == OpCodes.Callvirt.Value || il[i] == OpCodes.Newobj.Value ? i + 1 : 0;
            if (onde == 0 || onde + 4 > il.Length) continue;
            try { r.Add(m.Module.ResolveMethod(BitConverter.ToInt32(il, onde))!); } catch (Exception ex) when (ex is ArgumentException or BadImageFormatException) { }
        }
        return r;
    }
    static string Nome(MethodBase m) => $"{m.DeclaringType?.Name}.{m.Name}";

    var chamadas = Chamadas(typeof(XnomercyApp.Program).GetMethod("Main")!);
    var ordem = new[] { "VelopackApp.Run", "UmaCopia.Entrar", "PastaDados.Escolher", "App..ctor", "Application.Run" };
    var achadas = chamadas.Select(Nome).Where(ordem.Contains).ToList();
    Checar(achadas.SequenceEqual(ordem), $"a pasta e' escolhida depois do instalador e da copia unica, e antes de o app nascer ({string.Join(", ", achadas)})");

    foreach (var (gancho, faz) in new[] { ("OnAfterInstallFastCallback", "MudancaDosDados.Resgatar"), ("OnBeforeUninstallFastCallback", "MudancaDosDados.ApagarLogin"), ("OnAfterUpdateFastCallback", "IconesDoWindows.Atualizar") })
    {
        int i = chamadas.FindIndex(m => m.Name == gancho);
        var entregue = i < 0 ? null : chamadas.Take(i).LastOrDefault(m => m.Name.Contains("<Main>"));
        var dentro = entregue == null ? new() : Chamadas(entregue).Select(Nome).Where(x => x.StartsWith("MudancaDosDados.") || x.StartsWith("IconesDoWindows.")).ToList();
        Checar(dentro.SequenceEqual(new[] { faz }), $"{gancho} faz so' {faz} ({string.Join(", ", dentro)})");
    }

    // Do pedido "apareca" ate a resposta "apareci", que faz a outra copia desistir (V3-20).
    int aoPedirem = chamadas.FindIndex(m => m.Name == "AoPedirem");
    var pedido = chamadas.Take(Math.Max(aoPedirem, 0)).LastOrDefault(m => m.Name.Contains("<Main>"));
    var naTela = pedido == null ? null : Chamadas(pedido).LastOrDefault(m => m.Name.Contains("<Main>"));
    var passos = naTela == null ? new() : Chamadas(naTela).Select(Nome).Where(x => x is "MainWindow.MostrarJanela" or "Action.Invoke").ToList();
    Checar(passos.SequenceEqual(new[] { "MainWindow.MostrarJanela", "Action.Invoke" }), $"chamado de novo, o app mostra a janela e SO DEPOIS responde que apareceu ({string.Join(", ", passos)})");

    var gravar = typeof(MudancaDosDados).GetMethods(BindingFlags.NonPublic | BindingFlags.Static).SelectMany(Chamadas);
    Checar(gravar.Any(m => m.DeclaringType == typeof(FileStream) && m.Name == "Flush" && m.GetParameters().Length == 1), "cada copia vai para o disco antes de a pasta ganhar o nome (Flush(true)): o PC pode desligar no meio");

    var pastaDoApp = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, @"..\..\..\..\.."));
    var fontes = Directory.GetFiles(pastaDoApp, "*.cs").Concat(Directory.GetFiles(Path.Combine(pastaDoApp, "Network"), "*.cs")).ToList();
    var quem = fontes.Where(p => File.ReadAllText(p).Contains("LocalApplicationData")).Select(Path.GetFileName).ToList();
    Checar(fontes.Count > 50 && quem.SequenceEqual(new[] { "Program.cs" }), $"as pastas de verdade so' aparecem no Program.cs ({string.Join(", ", quem)}; {fontes.Count} fontes)");
}

for (int i = 0; i < 20 && Directory.Exists(TravaDados.Pasta); i++)
    try { Directory.Delete(TravaDados.Pasta, true); } catch { Thread.Sleep(250); }

Console.WriteLine(falhas == 0 ? "\nOK: os dados da pessoa moram fora da pasta do instalador" : $"\nFALHOU: {falhas}");
return falhas == 0 ? 0 : 1;

/// <summary>
/// Segura um arquivo do jeito que faz quem abre ficar esperando, sem erro e sem prazo: o Windows
/// só deixa abrir depois que este aqui soltar. Programas de cópia na nuvem e de backup fazem isso.
/// </summary>
sealed class Oplock : IDisposable
{
    private readonly SafeFileHandle _arquivo;
    private readonly IntPtr _pedido;
    private readonly ManualResetEvent _aviso = new(false);

    private Oplock(string caminho)
    {
        _arquivo = CreateFileW(caminho, 0x80000000, 7, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);   // ler, deixar tudo, abrir existente, OVERLAPPED
        if (_arquivo.IsInvalid) throw new IOException($"preparo do teste: erro {Marshal.GetLastWin32Error()}");
        _pedido = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());
        Marshal.StructureToPtr(new NativeOverlapped { EventHandle = _aviso.SafeWaitHandle.DangerousGetHandle() }, _pedido, false);
        if (DeviceIoControl(_arquivo, 0x00090008, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, _pedido) || Marshal.GetLastWin32Error() != 997)   // FSCTL_REQUEST_BATCH_OPLOCK, ERROR_IO_PENDING
            throw new IOException($"preparo do teste: o Windows nao deu a trava ({Marshal.GetLastWin32Error()})");
    }

    public static Oplock Pedir(string caminho) => new(caminho);

    public void Dispose() { _arquivo.Dispose(); _aviso.WaitOne(2000); Marshal.FreeHGlobal(_pedido); _aviso.Dispose(); }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string nome, uint acesso, uint deixa, IntPtr seguranca, uint criar, uint opcoes, IntPtr modelo);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle arquivo, uint codigo, IntPtr entra, int tEntra, IntPtr sai, int tSai, out int n, IntPtr pedido);
}
