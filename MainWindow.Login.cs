using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Velopack;
using XnomercyApp.Network;

namespace XnomercyApp;

/// <summary>
/// Login pelo site: WebView2, consentimento e sair da conta.
///
/// O WebView usa perfil proprio, separado do Chrome do usuario, pra
/// guardar a sessao do site entre execucoes sem mexer no navegador
/// pessoal. A do Discord nao fica (EsquecerDiscordAsync).
///
/// Parte do MainWindow, dividido por assunto. Classe PARCIAL: continua
/// sendo uma classe so, nada muda de nome e o XAML continua achando os
/// handlers — que e o que test_xaml.py confere a cada passo.
/// </summary>
public partial class MainWindow
{
    private async Task InitWebViewAsync()
    {
        // Perfil próprio do app (separado do Chrome do usuário) — guarda a sessão do site
        // entre execuções, sem misturar com o navegador pessoal.
        var userDataFolder = System.IO.Path.Combine(PastaDados.Raiz, MudancaDosDados.Login);

        try
        {
            var env = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataFolder);
            await WebView.EnsureCoreWebView2Async(env);
            _navegadorPid = (int)WebView.CoreWebView2.BrowserProcessId;
        }
        catch (Exception ex)
        {
            // Sem isso, a falta do WebView2 Runtime (não vem em todo Windows 10) deixava
            // a tela de login travada em "Carregando..." pra sempre, sem explicar o motivo.
            TxtLoginLoadingStatus.Text =
                "Não foi possível carregar o login — instale o \"Microsoft Edge WebView2 Runtime\" " +
                "(Windows 10 mais antigos não vêm com ele) e reabra o app.\n\nDetalhe: " + ex.Message;
            return;
        }

        // Quando o app roda como administrador (captura sem o Npcap, ver Elevacao.cs), o
        // WebView vai junto: ele só abre o site e o login do Discord
        // (SiteConfig.PodeAbrirNoApp). Link pra fora, pop-up e DevTools ficam desligados
        // (29/10/2026).
        var cfg = WebView.CoreWebView2.Settings;
#if !DEBUG
        cfg.AreDevToolsEnabled = false;
#endif
        cfg.AreHostObjectsAllowed = false;
        cfg.IsWebMessageEnabled = false;
        WebView.CoreWebView2.NavigationStarting += (_, e) =>
        {
            if (SiteConfig.PodeAbrirNoApp(e.Uri)) return;
            e.Cancel = true;
            LogNavegacaoBloqueada(e.Uri);
        };
        WebView.CoreWebView2.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;   // nunca abre outra janela WebView (também elevada)
            if (SiteConfig.PodeAbrirNoApp(e.Uri)) WebView.CoreWebView2.Navigate(e.Uri);
            else if (SiteConfig.EhConviteDoDiscord(e.Uri)) AbrirNoNavegador(e.Uri);
            else LogNavegacaoBloqueada(e.Uri);
        };

        // Esconde a navbar do site dentro do app — assim o Craft mostra só o conteúdo
        // do mercado (sem Início/Dashboard/Gestão/etc), e o login fica limpo. Roda antes
        // de cada página renderizar, sem piscar.
        await WebView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
            "(function(){var s=document.createElement('style');" +
            "s.textContent='.navbar{display:none !important;}';" +
            "(document.head||document.documentElement).appendChild(s);})();");

        // O WebView começa na página de mercado (que exige login). Se não estiver logado,
        // o site redireciona pro /login (Discord). Quando o login completa, a navegação
        // termina numa página do site que NÃO é /login — aí revelamos o menu lateral.
        WebView.CoreWebView2.NavigationCompleted += async (_, _) =>
        {
            LoginLoading.Visibility = Visibility.Collapsed;   // some assim que a 1ª página carrega

            // Reforça o esconder da navbar a cada página (backup do script de injeção
            // antecipada — caso ele não tenha pego a tempo em alguma navegação).
            try
            {
                await WebView.CoreWebView2.ExecuteScriptAsync(
                    "(function(){document.querySelectorAll('.navbar').forEach(function(n){n.style.display='none';});})();");
            }
            catch { }

            if (_loggedIn) return;
            var url = WebView.Source?.ToString() ?? "";
            if (!SiteConfig.EhDoSite(url)) return; // discord etc
            if (url.Contains("/login", StringComparison.OrdinalIgnoreCase)) return;   // ainda na tela de login

            // Entrou com um Discord que não é da guild: a página explica o que fazer. Até
            // 22/12/2026 o app voltava pro login na hora, sem dar tempo de ler. O login do
            // Discord sai do app aqui também, senão "Tentar de novo" oferece a mesma conta.
            if (url.Contains("/nao-membro", StringComparison.OrdinalIgnoreCase))
            {
                await EsquecerDiscordAsync(WebView.CoreWebView2);
                return;
            }

            // Pergunta ao site se está logado e o que pode acessar (/api/me). Confiamos no
            // campo logged_in — importante pro botão "Sair" funcionar (depois de deslogar,
            // a home não é /login, mas logged_in vem false e não deve reabrir a sidebar).
            //
            // SEM RESPOSTA não libera nada (desde 18/10/2026). Antes, erro ou demora
            // virava "logado, com tudo liberado" — herança de quando o site ainda não
            // tinha o /api/me. Bastava o site estar reiniciando (deploy) pra qualquer um
            // que chegasse numa página fora do /login ganhar acesso. Agora o app avisa e
            // tenta de novo sozinho.
            bool? loggedIn = null;
            bool canCraft = false;
            bool canTracker = false;
            try
            {
                // Pelo C#, com os cookies do WebView — ver MainWindow.Site.cs. (O script
                // assíncrono que rodava aqui nunca devolveu a resposta: o
                // ExecuteScriptAsync não espera promessa.)
                var (status, inner) = await ChamarSiteAsync(System.Net.Http.HttpMethod.Get, "/api/me");
                if (status == 200 && !string.IsNullOrEmpty(inner))
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(inner);
                    var root = doc.RootElement;
                    if (root.TryGetProperty("logged_in", out var li)) loggedIn = li.GetBoolean();
                    if (root.TryGetProperty("can_craft", out var cc)) canCraft = cc.GetBoolean();
                    if (root.TryGetProperty("can_tracker", out var ct)) canTracker = ct.GetBoolean();
                }
            }
            catch { /* resposta fora do formato: tratada como "sem resposta" logo abaixo */ }

            if (loggedIn is null)
            {
                await TentarLoginDeNovoAsync();
                return;
            }
            _falhasLogin = 0;

            if (loggedIn == false)
            {
                // De verdade deslogado (ex: acabou de clicar "Sair") — manda pra tela de
                // login em vez de reabrir a sidebar.
                WebView.CoreWebView2.Navigate(SiteUrl + "/login");
                return;
            }

            _loggedIn = true;
            OnLoggedIn(canTracker, canCraft);
        };
        WebView.CoreWebView2.Navigate(SiteUrl + "/login");
    }

    private static int _navegadorPid;

    /// <summary>
    /// O WebView roda em outro processo, que leva um instante pra fechar depois do app.
    /// Espera ele sair antes de dar lugar à próxima cópia: as duas usam a mesma pasta de
    /// login, e uma pode estar como administrador e a outra não — aí uma não aproveita o
    /// navegador da outra. Chamado no fim do Program.Main, com a janela já fechada.
    /// </summary>
    public static void EsperarNavegadorSair(TimeSpan limite)
    {
        if (_navegadorPid == 0) return;   // o login nem chegou a abrir
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(_navegadorPid);
            // O Windows reaproveita números de processo: só espera se ainda for o navegador.
            if (p.ProcessName.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase))
                p.WaitForExit((int)limite.TotalMilliseconds);
        }
        catch (ArgumentException) { /* já saiu */ }
        catch (Exception ex) { LogArquivo.Erro("WebView", $"esperar o navegador sair: {ex.GetType().Name}"); }
    }

    private int _falhasLogin;

    /// <summary>
    /// O site não respondeu se a pessoa está logada: avisa e recarrega a página depois
    /// de um tempo, o que roda a conferência de novo. As 3 primeiras tentativas são
    /// rápidas (site reiniciando num deploy leva segundos); depois, a cada 15s.
    /// </summary>
    private async Task TentarLoginDeNovoAsync()
    {
        _falhasLogin++;
        bool rapido = _falhasLogin <= 3;
        // O WebView é uma janela por cima de tudo (airspace): escondido, o aviso aparece.
        WebView.Visibility = Visibility.Collapsed;
        LoginLoading.Visibility = Visibility.Visible;
        TxtLoginLoadingStatus.Text = rapido
            ? $"Conferindo seu login com o site... (tentativa {_falhasLogin})"
            : "O site não respondeu. Tentando de novo a cada 15 segundos — confira sua internet.";
        await Task.Delay(rapido ? 3000 : 15000);
        if (_loggedIn) return;
        WebView.Visibility = Visibility.Visible;
        try { WebView.CoreWebView2?.Reload(); } catch { /* WebView fechando junto com o app */ }
    }

    // Login concluído: mostra o menu lateral. Os 4 botões ficam sempre visíveis —
    // quem não tem permissão pra uma aba (conta de teste limitada) ainda vê o botão,
    // mas clicar mostra um aviso grande de bloqueio em vez do conteúdo (ShowPanel).
    private void OnLoggedIn(bool canTracker, bool canCraft)
    {
        _canTracker = canTracker;
        _canCraft = canCraft;
        AplicarMenuRecolhido(_sidebarCollapsed);   // mantém como a pessoa deixou
        Sidebar.Visibility = Visibility.Visible;

        SetActiveNav(NavFame);
        ShowPanel("fame");
        // Depois do painel aberto (o WebView já escondido): novidades da atualização.
        Dispatcher.BeginInvoke(() => Novidades.MostrarSeHouver(this), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        _ = EsquecerDiscordAsync(WebView.CoreWebView2);   // a cada entrada: limpa também o que versões antigas deixaram

        // Reaberto como administrador pra capturar: continua de onde a pessoa clicou.
        if (Program.CapturarAoEntrar)
        {
            Program.CapturarAoEntrar = false;
            if (!_capturing) BtnCaptureToggle_Click(this, new RoutedEventArgs());
        }
    }

    /// <summary>
    /// Apaga do navegador do app o que o login do Discord deixou: os cookies e os dados
    /// da página, onde fica a chave da conta. O app só usa a sessão do SITE, que dura 7
    /// dias e se renova a cada uso; a do Discord ficava guardada no PC à toa (SEG-22,
    /// 21/12/2026). O login do site mora no mesmo perfil e não pode ir junto: por isso é
    /// só o discord.com, e não o "limpar tudo" do WebView2.
    /// </summary>
    public static async Task EsquecerDiscordAsync(CoreWebView2? navegador)
    {
        if (navegador == null) return;
        try
        {
            // Sem cookie do Discord, ninguém passou por lá desde a última limpeza.
            var cookies = await navegador.CookieManager.GetCookiesAsync("https://discord.com");
            if (cookies.Count == 0) return;

            // Apagar só o do Discord não basta pra chave: o navegador a MARCA como apagada
            // e ela continua escrita no arquivo. Esvaziar o armazenamento inteiro faz ele
            // regravar o arquivo; o que é do site (a taxa que a pessoa digitou no Craft)
            // sai antes e volta em seguida.
            if (SiteConfig.EhDoSite(navegador.Source))
            {
                string doSite = await navegador.ExecuteScriptAsync("JSON.stringify(localStorage)");
                if (doSite == "null") return;   // a página estava mudando: fica pra próxima entrada
                await navegador.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.LocalStorage);
                await navegador.ExecuteScriptAsync($"for (const [k, v] of Object.entries(JSON.parse({doSite}))) localStorage.setItem(k, v);");
            }
            await navegador.CallDevToolsProtocolMethodAsync("Storage.clearDataForOrigin",
                "{\"origin\":\"https://discord.com\",\"storageTypes\":\"all\"}");
            // Um por um: o comando acima deixa os cookies de domínio (".discord.com"). E por
            // último: se o app fechar no meio, a próxima entrada ainda vê que falta limpar.
            foreach (var c in cookies) navegador.CookieManager.DeleteCookie(c);
        }
        // O navegador pode estar fechando junto com o app: a próxima entrada limpa.
        catch (Exception ex) { LogArquivo.Erro("WebView", $"apagar o login do Discord: {ex.GetType().Name}"); }
    }

    // Desloga: limpa a sessão do site (cookie) e volta pra tela de login, sem
    // precisar fechar e reabrir o app.
    private void BtnLogout_Click(object sender, RoutedEventArgs e)
    {
        _loggedIn = false;
        Sidebar.Visibility = Visibility.Collapsed;
        SidebarCol.Width = new GridLength(0);
        LoginLoading.Visibility = Visibility.Visible;
        WebView.Visibility = Visibility.Visible;
        EsconderPaineis();   // todos: a tela de bloqueio também tem botão de sair
        // ?to=login pula o pulo extra de cair na home e só depois navegar pro login —
        // fica perceptivelmente mais rápido na troca de tela.
        WebView.CoreWebView2?.Navigate(SiteUrl + "/logout?to=login");
    }

    /// <summary>Abre fora do app, no navegador da pessoa. O teste troca, pra não abrir nada na tela.</summary>
    public static Action<string> AbrirNoNavegador = url =>
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { LogArquivo.Erro("WebView", $"abrir o convite do Discord: {ex.GetType().Name}"); }   // sem navegador padrão, por exemplo
    };

    private static void LogNavegacaoBloqueada(string? uri)
    {
        string onde = System.Uri.TryCreate(uri, System.UriKind.Absolute, out var u) ? u.Host : "?";
        // Do Discord, só o começo do caminho (sem id nenhum): se um dia o login mudar de
        // endereço, é por aqui que se descobre qual página ficou de fora.
        if (SiteConfig.EhDoDiscord(uri, out var d)) onde += d.AbsolutePath.Split('/', 3) is { Length: > 1 } p ? "/" + p[1] : "";
        LogArquivo.Erro("WebView", $"navegação para fora do site bloqueada: {onde}");
    }
}
