using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Windows.Controls;
using XnomercyApp;

// Nunca nos dados de verdade: pasta temporaria se o rodar.ps1 nao definiu (Network/PastaDados.cs).
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("XNOMERCY_DADOS")))
    Environment.SetEnvironmentVariable("XNOMERCY_DADOS", System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xnomercy_teste_" + Guid.NewGuid().ToString("N")));

int falhas = 0;
void Checar(bool cond, string rotulo) { if (!cond) falhas++; Console.WriteLine($"  {(cond ? "ok   " : "FALHA")}  {rotulo}"); }

Console.WriteLine("-- 1. abrir o app nao pede administrador");
{
    // Segue as chamadas a partir do Main (so dentro da classe Program): nenhuma pode
    // chegar no pedido de administrador nem em abrir outro processo.
    var vistos = new HashSet<MethodBase>();
    var achados = new List<string>();
    void Seguir(MethodBase m)
    {
        if (!vistos.Add(m) || m.GetMethodBody() is not { } corpo) return;
        var il = corpo.GetILAsByteArray()!;
        for (int i = 0; i + 4 < il.Length; i++)
        {
            if (il[i] != OpCodes.Call.Value && il[i] != OpCodes.Callvirt.Value) continue;
            MethodBase? alvo;
            try { alvo = m.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1)); } catch { continue; }
            if (alvo?.DeclaringType == typeof(ProcessStartInfo) || alvo?.DeclaringType == typeof(Process)
                || (alvo?.DeclaringType == typeof(Elevacao) && alvo.Name != "get_ArgCapturar"))
                achados.Add($"{m.Name} -> {alvo.DeclaringType!.Name}.{alvo.Name}");
            if (alvo?.DeclaringType == typeof(XnomercyApp.Program)) Seguir(alvo);
        }
    }
    Seguir(typeof(XnomercyApp.Program).GetMethod("Main")!);
    Checar(vistos.Count > 0 && achados.Count == 0, $"o Main nao pede administrador nem abre outro processo ({string.Join(", ", achados)})");
}

Console.WriteLine("\n-- 2. o pedido ao Windows e as tres respostas");
{
    ProcessStartInfo? pedido = null;
    Checar(Elevacao.Reabrir(p => pedido = p) == Elevacao.Resultado.Aberto, "a pessoa disse Sim: Aberto");
    Checar(pedido is { Verb: "runas", UseShellExecute: true } && pedido.Arguments == "--capturar" && pedido.FileName == Environment.ProcessPath,
           $"pede administrador pro proprio app, com o aviso de capturar ('{pedido?.Verb}' '{pedido?.Arguments}')");
    Checar(Elevacao.Reabrir(_ => throw new Win32Exception(1223)) == Elevacao.Resultado.Recusado, "a pessoa disse Nao (erro 1223): Recusado");
    Checar(Elevacao.Reabrir(_ => throw new Win32Exception(5)) == Elevacao.Resultado.Falhou, "outro erro do Windows: Falhou, sem derrubar o app");
}

Console.WriteLine("\n-- 3. uma copia so, com e sem administrador");
{
    string Nome() => @"Local\XnomercyApp.Teste." + Guid.NewGuid().ToString("N");
    // Cada "copia" entra numa thread propria: a trava do Windows e' da thread, como e' do processo no app.
    (Thread T, ManualResetEventSlim Sair, UmaCopia? Copia) Abrir(string nome, bool chamar, double espera, Action<Action>? mostrar = null)
    {
        UmaCopia? c = null;
        var pronta = new ManualResetEventSlim(); var sair = new ManualResetEventSlim();
        var t = new Thread(() =>
        {
            c = UmaCopia.Entrar(nome, chamar, TimeSpan.FromSeconds(espera));
            if (c != null && mostrar != null) c.AoPedirem(mostrar);
            pronta.Set();
            sair.Wait();
            c?.Dispose();
        }) { IsBackground = true };
        t.Start(); pronta.Wait();
        return (t, sair, c);
    }

    string n1 = Nome();
    var apareceu = new AutoResetEvent(false);
    var a = Abrir(n1, chamar: true, 0.3, _ => apareceu.Set());
    Checar(a.Copia != null, "a primeira copia entra");
    var b = Abrir(n1, chamar: true, 0.3);
    Checar(b.Copia == null, "a segunda desiste");
    Checar(apareceu.WaitOne(2000), "e a primeira aparece na tela");
    b.Sair.Set();
    var c1 = Abrir(n1, chamar: false, 0.3);
    Checar(c1.Copia == null && !apareceu.WaitOne(300), "a copia reaberta como administrador espera SEM chamar a que esta saindo");
    c1.Sair.Set();
    var solta = new Thread(() => { Thread.Sleep(400); a.Sair.Set(); }); solta.Start();
    var d = Abrir(n1, chamar: false, 5);
    Checar(d.Copia != null, "quando a antiga sai, a que esperava entra");
    d.Sair.Set(); d.T.Join();

    string n2 = Nome();
    new Thread(() => UmaCopia.Entrar(n2, true, TimeSpan.Zero)) { IsBackground = true }.Start();   // morre sem soltar
    Thread.Sleep(300);
    var e = Abrir(n2, chamar: true, 2);
    Checar(e.Copia != null, "copia que caiu sem fechar nao trava a proxima");
    e.Sair.Set(); e.T.Join();

    // O que a copia comum enxerga quando a aberta e' administrador: so vale a regra "nesta sessao".
    string n3 = Nome();
    var f = Abrir(n3, chamar: true, 0.3);
    var nesta = new SecurityIdentifier(WellKnownSidType.InteractiveSid, null);
    var adms = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
    using (var t3 = Mutex.OpenExisting(n3 + ".UmaCopia"))
    using (var s3 = EventWaitHandle.OpenExisting(n3 + ".Mostrar"))
    using (var r3 = AbrirOuNada(n3 + ".Mostrei"))
    {
        var rt = t3.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<MutexAccessRule>().ToList();
        List<EventWaitHandleAccessRule> Regras(EventWaitHandle? s) => s == null ? new() : s.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<EventWaitHandleAccessRule>().ToList();
        var sinais = new[] { Regras(s3), Regras(r3) };
        Checar(rt.Any(r => r.IdentityReference.Equals(nesta) && r.MutexRights.HasFlag(MutexRights.Synchronize | MutexRights.Modify))
               && sinais.All(rs => rs.Any(r => r.IdentityReference.Equals(nesta) && r.EventWaitHandleRights.HasFlag(EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify))),
               "a copia comum alcanca a trava e os dois sinais de uma copia aberta como administrador");
        Checar(rt.Any(r => r.IdentityReference.Equals(adms) && r.MutexRights == MutexRights.FullControl)
               && sinais.All(rs => rs.Any(r => r.IdentityReference.Equals(adms) && r.EventWaitHandleRights == EventWaitHandleRights.FullControl)),
               "e a de administrador alcanca as da copia comum, mesmo em outra conta");
    }
    f.Sair.Set(); f.T.Join();

    // Versao antiga aberta como administrador: a trava dela so aceita administrador.
    string n4 = Nome();
    var soAdm = new MutexSecurity();
    soAdm.AddAccessRule(new MutexAccessRule(adms, MutexRights.FullControl, AccessControlType.Allow));
    bool souAdm = Elevacao.EhAdministrador();
    using (var antiga = MutexAcl.Create(false, n4 + ".UmaCopia", out _, soAdm))
    {
        antiga.WaitOne();
        var g = Abrir(n4, chamar: true, 0.6);
        Checar(g.Copia == null, $"trava de uma versao antiga aberta como administrador: desiste, sem erro (este teste como administrador: {souAdm})");
        g.Sair.Set();
        antiga.ReleaseMutex();
    }

    // Ate a 1.1.15 a segunda copia esperava 15 s mesmo com a janela da primeira ja na tela. Quem
    // clicasse em Sair nesse tempo via o app voltar sozinho: a segunda assumia (V3-20, 28/12/2026).
    string n5 = Nome();
    var h = Abrir(n5, chamar: true, 0.3, apareci => apareci());
    var relogio = Stopwatch.StartNew();
    var i5 = Abrir(n5, chamar: true, 3);
    Checar(i5.Copia == null && relogio.ElapsedMilliseconds < 1500, $"o atalho clicado de novo: a primeira aparece e a segunda desiste na hora ({relogio.ElapsedMilliseconds} ms)");
    i5.Sair.Set();
    h.Sair.Set(); h.T.Join();
    // Varios cliques com a janela demorando a aparecer: os pedidos se juntam, e uma resposta vale pra todos.
    string n5b = Nome();
    var h2 = Abrir(n5b, chamar: true, 0.3, apareci => { Thread.Sleep(200); apareci(); });
    relogio.Restart();
    var tres = Enumerable.Range(0, 3).Select(_ => Task.Factory.StartNew(() => UmaCopia.Entrar(n5b, true, TimeSpan.FromSeconds(3)) == null, TaskCreationOptions.LongRunning)).ToArray();
    Checar(Task.WaitAll(tres, 1500) && tres.All(t => t.Result), $"tres cliques seguidos no atalho: as tres copias novas desistem ({relogio.ElapsedMilliseconds} ms)");
    Task.WaitAll(tres);
    h2.Sair.Set(); h2.T.Join();

    // Quem esta saindo nao mostra mais a janela, entao nao responde: a nova espera e entra. A
    // resposta que ela deu a um clique anterior nao pode valer para este.
    string n6 = Nome();
    bool saindo = false;
    var j = Abrir(n6, chamar: true, 0.3, apareci => { if (!saindo) apareci(); });
    var k = Abrir(n6, chamar: true, 0.5);
    Checar(k.Copia == null, "preparo: um clique anterior foi respondido");
    k.Sair.Set();
    saindo = true;
    new Thread(() => { Thread.Sleep(400); j.Sair.Set(); }).Start();
    var l = Abrir(n6, chamar: true, 5);
    Checar(l.Copia != null, "o app reaberto enquanto o outro ainda esta saindo: espera e abre");
    l.Sair.Set(); l.T.Join();

    // Na troca de versao a que esta saindo pode ser a 1.1.15, que nao tem a resposta.
    string n7 = Nome();
    var naTrava = new ManualResetEventSlim();
    new Thread(() => { using var m = new Mutex(true, n7 + ".UmaCopia"); naTrava.Set(); Thread.Sleep(400); m.ReleaseMutex(); }).Start();
    naTrava.Wait();
    var p = Abrir(n7, chamar: true, 5);
    Checar(p.Copia != null, "versao anterior terminando de sair: a nova espera por ela");
    p.Sair.Set(); p.T.Join();
}
static EventWaitHandle? AbrirOuNada(string nome) => EventWaitHandle.TryOpenExisting(nome, out var s) ? s : null;

Console.WriteLine("\n-- 4. ligar a captura na janela real");
var janela = new Thread(() =>
{
    var app = new App();
    app.InitializeComponent();
    var w = new MainWindow();
    const BindingFlags P = BindingFlags.NonPublic | BindingFlags.Instance;
    var fora = (ForaDaCaptura)typeof(MainWindow).GetField("_fora", P)!.GetValue(w)!;
    Checar(fora.EhAdministrador() == Elevacao.EhAdministrador(), "a janela usa a permissao de verdade do Windows");
    var status = (TextBlock)w.FindName("TxtCaptureStatus");
    var botao = (Button)w.FindName("BtnCaptureToggle");
    bool Capturando() => (bool)typeof(MainWindow).GetField("_capturing", P)!.GetValue(w)!;
    void Clicar() => typeof(MainWindow).GetMethod("BtnCaptureToggle_Click", P)!.Invoke(w, new object?[] { null, null });

    // O mundo de fora, trocado: conta o que foi pedido e responde o que cada caso manda.
    var feito = new List<string>(); var perguntas = new List<string>(); var avisos = new List<string>();
    bool npcap = false, npcapAbre = true, adm = false, socket = true;
    var respostas = new Queue<bool>(); var windows = Elevacao.Resultado.Aberto;
    fora.ComNpcap = () => { feito.Add("npcap"); if (!npcap) throw new DllNotFoundException("wpcap"); return npcapAbre; };
    fora.SemNpcap = () => { feito.Add("socket"); return socket; };
    fora.EhAdministrador = () => adm;
    fora.ReabrirComoAdministrador = () => { feito.Add("uac"); return windows; };
    fora.Perguntar = (_, texto) => { perguntas.Add(texto); return respostas.Count > 0 && respostas.Dequeue(); };
    fora.Avisar = (_, texto) => avisos.Add(texto);
    fora.Sair = () => feito.Add("sair");
    void Caso(params bool[] r)
    {
        if (Capturando()) Clicar();
        feito.Clear(); perguntas.Clear(); avisos.Clear(); respostas = new(r); status.Text = "Parado";
    }

    // Com o Npcap: captura sem pedir nada (SEG-09).
    npcap = true; Caso(); Clicar();
    Checar(Capturando() && feito.SequenceEqual(new[] { "npcap" }) && perguntas.Count == 0, $"com o Npcap: captura sem administrador e sem pergunta ({string.Join(" ", feito)})");

    // Sem o Npcap e sem administrador: explica, pergunta e so entao pede ao Windows.
    npcap = false; windows = Elevacao.Resultado.Aberto; Caso(true); Clicar();
    Checar(feito.SequenceEqual(new[] { "npcap", "uac", "sair" }) && !Capturando(), $"sem o Npcap: a pessoa aceita, reabre como administrador e esta copia sai ({string.Join(" ", feito)})");
    Checar(perguntas.Count == 1 && perguntas[0].Contains("administrador") && perguntas[0].Contains("Npcap"), "a pergunta diz por que precisa de administrador, antes do pedido do Windows");

    // A pessoa clica em "Nao" no pedido do Windows (UX-6): o app fica aberto e diz o que fazer.
    windows = Elevacao.Resultado.Recusado; Caso(true); Clicar();
    Checar(!feito.Contains("sair") && !Capturando(), "recusou no Windows: o app continua aberto");
    Checar(avisos.Count == 1 && avisos[0].Contains("Iniciar captura") && avisos[0].Contains("Sim"), $"e diz o que fazer ({avisos.FirstOrDefault()?.Split('\n')[0]})");
    Checar(status.Text.Contains("administrador") && (string)botao.Content == "Iniciar captura", $"o estado no Loot Log acompanha ('{status.Text}')");

    // Windows nao conseguiu abrir a outra copia: tambem nao fecha calado.
    windows = Elevacao.Resultado.Falhou; Caso(true); Clicar();
    Checar(!feito.Contains("sair") && avisos.Count == 1 && avisos[0].Contains("Executar como administrador"), "o Windows falhou: continua aberto e ensina o outro caminho");

    // "Agora nao" na nossa pergunta: nao pede nada ao Windows e oferece o Npcap.
    Caso(false, false); Clicar();
    Checar(!feito.Contains("uac") && !feito.Contains("sair") && perguntas.Count == 2 && perguntas[1].Contains("npcap.com"),
           "disse que nao quer agora: nao pede ao Windows e oferece baixar o Npcap");

    // Ja como administrador, sem Npcap: igual sempre foi.
    adm = true; Caso(); Clicar();
    Checar(Capturando() && feito.SequenceEqual(new[] { "npcap", "socket" }) && perguntas.Count == 0, $"ja como administrador: captura sem o Npcap direto ({string.Join(" ", feito)})");
    socket = false; Caso(false); Clicar();
    Checar(!Capturando() && !feito.Contains("uac") && perguntas.Count == 1 && perguntas[0].Contains("npcap.com"), "administrador e nem assim deu: explica o Npcap, sem pedir administrador de novo");
    socket = true;

    // Npcap instalado que nao abre placa nenhuma: sem administrador vale tentar com ele; com administrador, nao.
    npcap = true; npcapAbre = false; adm = false; windows = Elevacao.Resultado.Aberto; Caso(true); Clicar();
    Checar(feito.SequenceEqual(new[] { "npcap", "uac", "sair" }) && perguntas.Count == 1, $"o Npcap nao abriu a placa: oferece administrador ({string.Join(" ", feito)})");
    adm = true; Caso(); Clicar();
    Checar(!Capturando() && feito.SequenceEqual(new[] { "npcap" }) && perguntas.Count == 0, "o mesmo, ja como administrador: nao pergunta a toa");

    // A copia reaberta: liga a captura sozinha depois do login, uma vez so.
    npcapAbre = true; adm = true; npcap = false; Caso();
    var entrar = typeof(MainWindow).GetMethod("OnLoggedIn", P)!;
    entrar.Invoke(w, new object[] { true, true });
    Checar(!Capturando() && feito.Count == 0, "login normal: a captura nao liga sozinha");
    XnomercyApp.Program.CapturarAoEntrar = true;
    entrar.Invoke(w, new object[] { true, true });
    Checar(Capturando() && feito.SequenceEqual(new[] { "npcap", "socket" }), $"reaberta como administrador: liga a captura sozinha depois do login ({string.Join(" ", feito)})");
    Caso(); entrar.Invoke(w, new object[] { true, true });
    Checar(!Capturando() && feito.Count == 0, "e so na primeira vez: sair da conta e entrar de novo nao religa");

    typeof(MainWindow).GetField("_exitRequested", P)!.SetValue(w, true);
    w.Close();
    app.Shutdown();
});
janela.SetApartmentState(ApartmentState.STA);
janela.Start(); janela.Join();

Console.WriteLine(falhas == 0 ? "\nOK: administrador so quando precisa, recusa explicada e uma copia so" : $"\nFALHOU: {falhas}");
return falhas == 0 ? 0 : 1;
