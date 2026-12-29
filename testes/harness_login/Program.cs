using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Reflection.Emit;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using XnomercyApp;

// Nunca nos dados de verdade: pasta temporaria se o rodar.ps1 nao definiu (Network/PastaDados.cs).
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("XNOMERCY_DADOS")))
    Environment.SetEnvironmentVariable("XNOMERCY_DADOS", Path.Combine(Path.GetTempPath(), "xnomercy_teste_" + Guid.NewGuid().ToString("N")));

// Se alguma pagina escapar das falsas, para numa porta fechada em vez de sair pra internet.
HttpClient.DefaultProxy = new WebProxy("http://127.0.0.1:9");
Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "--proxy-server=127.0.0.1:9");

int falhas = 0;
void Checar(bool cond, string rotulo) { if (!cond) falhas++; Console.WriteLine($"  {(cond ? "ok   " : "FALHA")}  {rotulo}"); }

const string Discord = "https://discord.com", Site = "https://xnomercy.com", ChaveDiscord = "CHAVE-INVENTADA-DO-DISCORD";
int navegadorPid = 0;
string pastaAntiga = Path.Combine(Path.GetTempPath(), "xnomercy_login_" + Guid.NewGuid().ToString("N")), pastaNova = pastaAntiga + "-dados";
string perfil = Path.Combine(pastaAntiga, "WebView2");

// Reflexao: num app sem o metodo, isto reprova em vez de nao compilar.
var esquecer = typeof(MainWindow).GetMethod("EsquecerDiscordAsync", BindingFlags.Public | BindingFlags.Static);

async Task Testar()
{
    var env = await CoreWebView2Environment.CreateAsync(userDataFolder: perfil);
    var controle = await env.CreateCoreWebView2ControllerAsync(new IntPtr(-3));   // HWND_MESSAGE: sem janela
    var nav = controle.CoreWebView2;
    navegadorPid = (int)nav.BrowserProcessId;
    nav.Settings.AreDevToolsEnabled = false;   // como no app

    // Nada sai pra internet: toda pagina responde daqui.
    var pedidos = new List<string>();
    nav.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
    nav.WebResourceRequested += (_, e) =>
    {
        pedidos.Add(new Uri(e.Request.Uri).Host);
        e.Response = env.CreateWebResourceResponse(new MemoryStream("<!doctype html><title>falsa</title>"u8.ToArray()), 200, "OK", "Content-Type: text/html");
    };
    async Task Abrir(string url)
    {
        var fim = new TaskCompletionSource();
        void Fim(object? s, CoreWebView2NavigationCompletedEventArgs e) => fim.TrySetResult();
        nav.NavigationCompleted += Fim;
        nav.Navigate(url);
        await fim.Task.WaitAsync(TimeSpan.FromSeconds(20));
        nav.NavigationCompleted -= Fim;
    }
    // O ExecuteScriptAsync nao espera promessa (ver MainWindow.Site.cs): o script escreve o resultado na pagina.
    async Task<string> Js(string corpo)
    {
        await nav.ExecuteScriptAsync("window.__r=null;(async()=>{" + corpo + "})().then(r=>window.__r=String(r)).catch(e=>window.__r='erro '+e)");
        for (int i = 0; i < 100; i++)
        {
            var r = await nav.ExecuteScriptAsync("window.__r");
            if (r != "null") return r.Trim('"');
            await Task.Delay(50);
        }
        return "sem resposta";
    }
    static string Guardar(string valor) => $"localStorage.setItem('token','{valor}');" +
        "await new Promise((ok,no)=>{const p=indexedDB.open('banco',1);p.onupgradeneeded=()=>p.result.createObjectStore('t');p.onsuccess=()=>{p.result.close();ok()};p.onerror=no});" +
        "await caches.open('copia'); return 'guardado'";
    const string Olhar = "return localStorage.getItem('token')+'/'+(await indexedDB.databases()).length+'/'+(await caches.keys()).length";
    void Cookie(string nome, string dominio)
    {
        var c = nav.CookieManager.CreateCookie(nome, "valor", dominio, "/");
        c.Expires = DateTime.Now.AddDays(7); c.IsSecure = true;
        nav.CookieManager.AddOrUpdateCookie(c);
    }
    async Task<int> Cookies(string url) => (await nav.CookieManager.GetCookiesAsync(url)).Count;

    // Como fica depois de entrar: dados do Discord e do site no mesmo perfil.
    Cookie("__dcfduid", "discord.com"); Cookie("cf_clearance", ".discord.com"); Cookie("session", "xnomercy.com");
    await Abrir(Discord + "/login"); await Js(Guardar(ChaveDiscord));
    string antes = await Js(Olhar);
    await Abrir(Site + "/dashboard"); await Js(Guardar("taxa \"15\" d\\'água"));   // aspas e acento: o app tira e devolve por script
    string doSite = await Js(Olhar);
    Checar(antes == ChaveDiscord + "/1/1" && await Cookies(Discord) == 2 && await Cookies(Site) == 1, $"preparo: o Discord deixou chave, banco, copia e 2 cookies ({antes})");

    if (esquecer != null) await (Task)esquecer.Invoke(null, new object?[] { nav })!;
    Checar(esquecer != null, "o app tem a limpeza do Discord");
    int restam = await Cookies(Discord);   // o DeleteCookie volta antes de o navegador terminar de apagar
    for (int i = 0; i < 40 && restam > 0; i++) { await Task.Delay(50); restam = await Cookies(Discord); }
    Checar(restam == 0, $"cookies do Discord: {restam}");
    Checar(await Cookies(Site) == 1, "o login do SITE continua (cookie da sessao)");
    Checar(doSite.StartsWith("taxa") && await Js(Olhar) == doSite, $"o que o site guarda no navegador continua igual ({await Js(Olhar)})");
    await Abrir(Discord + "/login");
    string depois = await Js(Olhar);
    Checar(depois == "null/0/0", $"chave, banco e copia do Discord: apagados ({depois})");
    Checar(pedidos.All(h => h is "discord.com" or "xnomercy.com"), $"o teste so pediu as paginas falsas ({string.Join(", ", pedidos.Distinct())})");

    // Abrir o app ja logado, sem ter passado pelo Discord: nao ha o que limpar, e o que e' do site nem e' tocado.
    await Abrir(Site + "/dashboard");
    await Js("window.__mexeu=0; addEventListener('storage',()=>window.__mexeu++); const q=document.createElement('iframe'); q.src='/quadro'; document.body.append(q); await new Promise(r=>q.onload=r); q.contentWindow.addEventListener('storage',()=>window.__mexeu++); return 1");
    if (esquecer != null) await (Task)esquecer.Invoke(null, new object?[] { nav })!;
    await Task.Delay(300);
    string mexeu = await Js("return window.__mexeu");
    Checar(mexeu == "0" && await Js(Olhar) == doSite, $"sem Discord nenhum no navegador: nao mexe em nada ({mexeu} mudancas)");

    // Navegador fechando junto com o app: a limpeza nao pode derrubar nada.
    controle.Close();
    try { if (esquecer != null) { await (Task)esquecer.Invoke(null, new object?[] { nav })!; await (Task)esquecer.Invoke(null, new object?[] { null })!; } Checar(esquecer != null, "navegador ja fechado, ou que nem abriu: sem erro"); }
    catch (Exception ex) { Checar(false, "navegador ja fechado, ou que nem abriu: sem erro (" + ex.GetType().Name + ")"); }
}

void NaThreadDaTela(Func<Task> testar)
{
    var t = new Thread(() =>
    {
        var d = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(d));
        d.BeginInvoke(async () =>
        {
            try { await testar(); }
            catch (Exception ex) { Checar(false, $"o teste parou no meio: {ex.GetType().Name} {ex.Message}"); }
            finally { d.BeginInvokeShutdown(DispatcherPriority.Background); }
        });
        Dispatcher.Run();
    });
    t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
}

Console.WriteLine("-- 1. depois de entrar, o login do Discord nao fica guardado no app");
NaThreadDaTela(Testar);

// O navegador so MARCA como apagado, e a chave continuava escrita no arquivo dele.
try { System.Diagnostics.Process.GetProcessById(navegadorPid).WaitForExit(10000); } catch (ArgumentException) { }
int lidos = 0;
var restos = new List<string>();
foreach (var arq in Directory.Exists(perfil) ? Directory.GetFiles(perfil, "*", SearchOption.AllDirectories) : Array.Empty<string>())
{
    byte[] b;
    try { b = File.ReadAllBytes(arq); lidos++; } catch (IOException) { continue; }
    if (b.AsSpan().IndexOf(System.Text.Encoding.ASCII.GetBytes(ChaveDiscord)) >= 0
        || b.AsSpan().IndexOf(System.Text.Encoding.Unicode.GetBytes(ChaveDiscord)) >= 0) restos.Add(Path.GetFileName(arq));
}
Checar(lidos > 20 && restos.Count == 0, $"a chave nao fica em nenhum arquivo do navegador ({lidos} arquivos lidos; {string.Join(", ", restos)})");

Console.WriteLine("\n-- 2. e o app chama essa limpeza ao concluir o login");
{
    bool Chama(MethodBase? m)
    {
        var il = m?.GetMethodBody()?.GetILAsByteArray();
        if (il == null || esquecer == null) return false;
        for (int i = 0; i + 4 < il.Length; i++)
            if (il[i] == OpCodes.Call.Value)
                try { if (m!.Module.ResolveMethod(BitConverter.ToInt32(il, i + 1)) == esquecer) return true; } catch { }
        return false;
    }
    Checar(Chama(typeof(MainWindow).GetMethod("OnLoggedIn", BindingFlags.NonPublic | BindingFlags.Instance)), "OnLoggedIn chama a limpeza");
}

Console.WriteLine("\n-- 3. quem entra com um Discord que nao e' da guild consegue ler a pagina que explica");
NaThreadDaTela(TestarNaoMembro);

// A JANELA REAL do app, sem mostrar: so o navegador dela muda pra uma janela invisivel.
async Task TestarNaoMembro()
{
    // O site responde como responde a quem nao tem o cargo: "nao esta logado".
    var perguntas = new List<string>();
    var quemPergunta = new HashSet<string>();
    var site = typeof(MainWindow).GetField("_site", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null);
    typeof(HttpMessageInvoker).GetField("_handler", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(site, new SiteFalso(perguntas, quemPergunta));
    var abertos = new List<string>();   // o que iria pro navegador da pessoa
    MainWindow.AbrirNoNavegador = abertos.Add;

    var app = new App();
    app.InitializeComponent();
    var w = new MainWindow();
    var web = (WebView2)w.FindName("WebView");
    const string Convite = "https://discord.gg/convite-inventado";
    var pagina = System.Text.Encoding.UTF8.GetBytes("<!doctype html><title>falsa</title><a id=denovo href='/login'>Tentar de novo</a>" +
        $"<a id=convite href='{Convite}' target=_blank rel=noopener>Entrar no Discord</a><a id=outro href='https://exemplo.com/' target=_blank>outro</a>");
    CoreWebView2 nav = null!;
    var pronto = new TaskCompletionSource();
    int abriu = 0;
    web.CoreWebView2InitializationCompleted += (_, _) =>
    {
        nav = web.CoreWebView2;
        nav.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        nav.WebResourceRequested += (_, e) => e.Response = nav.Environment.CreateWebResourceResponse(new MemoryStream(pagina), 200, "OK", "Content-Type: text/html");
        nav.NavigationCompleted += (_, _) => abriu++;
        pronto.TrySetResult();
    };
    ((Panel)web.Parent).Children.Remove(web);
    using var janela = new HwndSource(new HwndSourceParameters("teste", 900, 700) { WindowStyle = 0 });   // sem WS_VISIBLE
    janela.RootVisual = web;
    await pronto.Task.WaitAsync(TimeSpan.FromSeconds(30));

    string Onde() => new Uri(nav.Source).AbsolutePath;
    async Task<bool> Ate(Func<bool> cond, int ms = 10000)
    {
        for (int i = 0; i < ms / 50 && !cond(); i++) await Task.Delay(50);
        return cond();
    }
    async Task Abrir(string caminho) { int n = abriu; nav.Navigate(Site + caminho); await Ate(() => abriu > n); }
    async Task Clicar(string id) => await nav.ExecuteScriptAsync($"document.getElementById('{id}').click()");

    Checar(await Ate(() => abriu > 0) && Onde() == "/login" && perguntas.Count == 0, "preparo: o app abre na tela de login, com a pagina falsa");
    foreach (var (nome, dominio) in new[] { ("__dcfduid", "discord.com"), ("cf_clearance", ".discord.com") })
    {
        var c = nav.CookieManager.CreateCookie(nome, "valor", dominio, "/");
        c.Expires = DateTime.Now.AddDays(7); c.IsSecure = true;
        nav.CookieManager.AddOrUpdateCookie(c);
    }
    Checar((await nav.CookieManager.GetCookiesAsync(Discord)).Count == 2, "preparo: passou pelo login do Discord (2 cookies)");

    await Abrir("/nao-membro?motivo=fora");   // e' pra ca que o site manda
    bool saiu = await Ate(() => Onde() != "/nao-membro", 2000);
    Checar(!saiu && web.Visibility == Visibility.Visible, $"a pagina fica na tela (depois de 2 s esta em {Onde()})");
    int restam = 2;
    for (int i = 0; i < 40 && restam > 0; i++) { restam = (await nav.CookieManager.GetCookiesAsync(Discord)).Count; await Task.Delay(50); }
    Checar(restam == 0, $"o login do Discord some, pra poder entrar com outra conta (cookies: {restam})");

    await Abrir("/nao-membro?motivo=sem-cargo");
    await Clicar("convite");
    await Ate(() => abertos.Count > 0, 3000);
    Checar(abertos.SequenceEqual(new[] { Convite }) && Onde() == "/nao-membro", $"\"Entrar no Discord\" abre o convite no navegador da pessoa ({string.Join(", ", abertos)})");
    await Clicar("outro");
    await Task.Delay(300);
    Checar(abertos.All(u => u == Convite) && nav.Source.StartsWith(Site), "outro endereco de fora continua bloqueado");
    var parecidos = new[] { "http://discord.gg/a", "https://discord.gg.exemplo.com/a", "https://discord.gg@exemplo.com/a", "https://exemplo.com/discord.gg/a",
        "https://discord.com/channels/1/2", "https://discord.com.exemplo.com/invite/a", "discord://invite/a", "", null }.Where(SiteConfig.EhConviteDoDiscord).ToList();
    Checar(parecidos.Count == 0 && SiteConfig.EhConviteDoDiscord("https://discord.com/invite/a"), $"so convite do Discord abre fora do app ({string.Join(", ", parecidos)})");
    int paginas = abriu;
    await Clicar("denovo");
    Checar(await Ate(() => abriu > paginas && Onde() == "/login"), "\"Tentar de novo\" leva pra tela de login");

    int antes = perguntas.Count;
    await Abrir("/");
    Checar(await Ate(() => perguntas.Count > antes && Onde() == "/login") && perguntas.Skip(antes).SequenceEqual(new[] { "/api/me" }), $"em outra pagina, sem estar logado, o app volta pro login como antes (perguntou {string.Join(", ", perguntas.Skip(antes))}; esta em {Onde()})");

    Checar(quemPergunta.SequenceEqual(new[] { "XnomercyApp/" + Novidades.VersaoAtual }), $"cada pedido ao site diz que e' o app e a versao ({string.Join(", ", quemPergunta)})");

    navegadorPid = (int)nav.BrowserProcessId;
    web.Dispose();
    w.Close();
    app.Shutdown();
}
try { System.Diagnostics.Process.GetProcessById(navegadorPid).WaitForExit(10000); } catch (ArgumentException) { }

Console.WriteLine("\n-- 4. o login do site continua valendo quando os dados mudam de pasta");
NaThreadDaTela(TestarPastaNova);

async Task TestarPastaNova()
{
    // Quantos cookies o site tem no navegador aberto nesta pasta. Fecha sem esperar ele sair.
    async Task<int> LoginDoSite(string pasta)
    {
        var env = await CoreWebView2Environment.CreateAsync(userDataFolder: pasta);
        var controle = await env.CreateCoreWebView2ControllerAsync(new IntPtr(-3));
        navegadorPid = (int)controle.CoreWebView2.BrowserProcessId;
        int n = (await controle.CoreWebView2.CookieManager.GetCookiesAsync(Site)).Count(c => c.Name == "session" && c.Value == "valor");
        controle.Close();
        return n;
    }
    Checar(await LoginDoSite(perfil) == 1, "preparo: a versao anterior fechou agora, com a pessoa logada");
    Directory.CreateDirectory(pastaNova);
    var relogio = System.Diagnostics.Stopwatch.StartNew();
    var preso = XnomercyApp.Network.MudancaDosDados.LevarLogin(pastaAntiga, pastaNova);
    Checar(preso == null && !Directory.Exists(perfil), $"o login muda de pasta com o navegador ainda saindo ({relogio.ElapsedMilliseconds} ms; {preso ?? "sem erro"})");
    Checar(await LoginDoSite(Path.Combine(pastaNova, "WebView2")) == 1, "e na pasta nova a pessoa continua logada");
}
try { System.Diagnostics.Process.GetProcessById(navegadorPid).WaitForExit(10000); } catch (ArgumentException) { }

foreach (var pasta in new[] { pastaAntiga, pastaNova })
    for (int i = 0; i < 20 && Directory.Exists(pasta); i++)   // o navegador leva um instante pra soltar os arquivos
        try { Directory.Delete(pasta, true); } catch { Thread.Sleep(250); }

Console.WriteLine(falhas == 0 ? "\nOK: o login do Discord nao fica guardado no app, e quem nao e' da guild le o que fazer" : $"\nFALHOU: {falhas}");
return falhas == 0 ? 0 : 1;

sealed class SiteFalso(List<string> perguntas, HashSet<string> quemPergunta) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage pedido, CancellationToken cancelar)
    {
        perguntas.Add(pedido.RequestUri!.AbsolutePath);
        quemPergunta.Add(pedido.Headers.UserAgent.ToString());
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"logged_in\":false}") });
    }
}
