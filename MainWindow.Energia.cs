using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using XnomercyApp.Network;

namespace XnomercyApp;

// Registro de energia da guild. O oficial abre o registro no jogo com o app aberto e
// o app lê (GuildEnergyLog). A planilha continua valendo; o site descarta repetido.
//
// Desde 18/10/2026 (pedido do dono da guild) o envio é AUTOMÁTICO quando o app tem
// certeza de que é a aba de ENERGIA (o pedido do registro com [1]=2 foi visto): o app
// junta as páginas, manda sozinho e mostra só o resultado. O que não foi aceito ainda
// (site fora do ar, sem login) fica guardado em energia_pendente.json e é reenviado de
// 2 em 2 minutos, inclusive depois de fechar e abrir o app. Sem certeza da aba (o app
// não viu o pedido), continua o aviso pra conferir e mandar com um clique — a aba de
// prata vem no mesmo formato e não pode ir pro site como energia.
public partial class MainWindow
{
    // Sem certeza de que é energia: espera o clique em "Enviar ao site".
    private readonly Dictionary<string, GuildEnergyLog.Entrada> _energiaPendente = new();
    // Aba de energia confirmada: vai sozinho, guardado em disco até o site aceitar.
    private readonly Dictionary<string, GuildEnergyLog.Entrada> _energiaAuto = new();
    private bool _enviandoEnergia;
    // O site respondeu 403 (quem está logado não é da gestão): o site nunca vai aceitar,
    // então não insiste nesta sessão e não fica avisando.
    private bool _energiaSemPermissao;
    private bool _energiaAvisouLogin;   // "entre no site" aparece uma vez por sessão, não a cada 2 min
    private string? _energiaRecusada;   // a recusa do site que a pessoa ainda não fechou
    private System.Windows.Threading.DispatcherTimer? _energiaJuntar, _energiaRepetir, _energiaEsconderAviso;
    private const int MaxEnergiaPorEnvio = 3000;   // o mesmo teto do site (/api/app/energia)
    // Só pros testes: troca o envio de verdade ao site (ver harness_janela).
    private System.Func<IReadOnlyCollection<GuildEnergyLog.Entrada>, Task<(int Status, string Texto)>>? _postarEnergiaTeste;

    private static string ArquivoEnergia => System.IO.Path.Combine(XnomercyApp.Network.PastaDados.Raiz, "energia_pendente.json");

    private static string Chave(GuildEnergyLog.Entrada e) => $"{e.QuandoUtc:O}|{e.Jogador}|{e.Quantidade}";

    /// <summary>Chamado ao abrir: retoma o que ficou sem enviar e liga a repetição.</summary>
    private void IniciarEnvioDeEnergia()
    {
        if (ArquivoSeguro.Ler<List<GuildEnergyLog.Entrada>>(ArquivoEnergia, out var salvas) && salvas != null)
            foreach (var e in salvas) _energiaAuto[Chave(e)] = e;

        // O jogo manda o registro em páginas seguidas (101 linhas cada): espera as
        // páginas pararem de chegar e manda tudo num envio só.
        _energiaJuntar = new System.Windows.Threading.DispatcherTimer { Interval = System.TimeSpan.FromSeconds(4) };
        _energiaJuntar.Tick += (_, _) => { _energiaJuntar.Stop(); _ = EnviarEnergiaAutomaticoAsync(); };

        _energiaRepetir = new System.Windows.Threading.DispatcherTimer { Interval = System.TimeSpan.FromMinutes(2) };
        _energiaRepetir.Tick += (_, _) => _ = EnviarEnergiaAutomaticoAsync();
        _energiaRepetir.Start();

        _energiaEsconderAviso = new System.Windows.Threading.DispatcherTimer { Interval = System.TimeSpan.FromSeconds(10) };
        _energiaEsconderAviso.Tick += (_, _) =>
        {
            _energiaEsconderAviso.Stop();
            if (_energiaPendente.Count == 0) EnergiaBanner.Visibility = Visibility.Collapsed;
        };
    }

    private void OnEnergiaLida(List<GuildEnergyLog.Entrada> lista, bool abaDeEnergia)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (abaDeEnergia)
            {
                foreach (var e in lista) _energiaAuto[Chave(e)] = e;
                GuardarEnergiaPendente();
                _energiaJuntar?.Stop();
                _energiaJuntar?.Start();
            }
            else
            {
                // O jogo manda o registro em páginas: junta o que já estava pendente.
                foreach (var e in lista) _energiaPendente[Chave(e)] = e;
                MostrarEnergiaPendente();
            }
        });
    }

    private void GuardarEnergiaPendente()
    {
        if (_energiaAuto.Count == 0)
        {
            // O .bak junto, como em SessionHistoryStore.Clear: sem o principal, o
            // ArquivoSeguro.Ler volta por ele. Até 22/12/2026 só o principal saía, e o app
            // mandava de novo, a cada vez que abria, a energia que o site já tinha aceitado.
            foreach (var f in new[] { ArquivoEnergia, ArquivoEnergia + ".bak" })
                try { File.Delete(f); } catch { }
            return;
        }
        ArquivoSeguro.GravarJson(ArquivoEnergia, _energiaAuto.Values.OrderBy(e => e.QuandoUtc).ToList());
    }

    /// <summary>Manda sozinho o que veio da aba de energia. Falhou por rede/login: tenta de novo depois.</summary>
    private async Task EnviarEnergiaAutomaticoAsync()
    {
        if (_enviandoEnergia || _energiaSemPermissao || _energiaAuto.Count == 0) return;
        _enviandoEnergia = true;
        try
        {
            var lote = _energiaAuto.Values.OrderBy(e => e.QuandoUtc).Take(MaxEnergiaPorEnvio).ToList();
            var (status, texto) = await (_postarEnergiaTeste ?? PostarEnergiaAsync)(lote);
            string resumo = ResumoEnvioEnergia(texto, out bool ok);
            if (ok || RecusaDefinitiva(status, texto))
            {
                // Aceito — ou recusado por dado inválido, que nunca vai passar: tira da fila.
                foreach (var e in lote) _energiaAuto.Remove(Chave(e));
                GuardarEnergiaPendente();
                if (ok) AvisoEnergia("Registro de energia enviado ao site sozinho. " + resumo);
                else
                {
                    // Até 22/12/2026 sumia em 10 s e não ia pro log: quem estava no jogo perdia
                    // o registro sem saber. Fica até a pessoa fechar.
                    LogEnergia($"{Quantas(lote)}: {resumo}");
                    _energiaRecusada = $"Registro de energia não enviado: {Quantas(lote)}. {resumo}";
                    MostrarRecusaOuEsconder();
                }
                if (_energiaAuto.Count > 0) _energiaJuntar?.Start();   // sobrou mais que um envio
            }
            else if (status == 403)
            {
                // Não é da gestão: para de tentar NESTA sessão, mas guarda. Antes apagava
                // a fila e o energia_pendente.json — o registro que um oficial leu com o
                // site fora sumia quando o app abria logado como outra pessoa (29/10/2026).
                _energiaSemPermissao = true;
                AvisoEnergia($"Registro de energia guardado ({_energiaAuto.Count} entrada(s)): " +
                             "só a gestão pode enviar. Ele vai na próxima vez que um gestor abrir o app.");
            }
            // 401 (sem login no site) ou sem resposta: fica na fila, o timer tenta de novo.
            else if (status == 401 && !_energiaAvisouLogin)
            {
                _energiaAvisouLogin = true;
                AvisoEnergia($"Registro de energia guardado ({_energiaAuto.Count} entrada(s)): entre no site pelo app que ele vai sozinho.");
            }
        }
        catch (System.Exception ex)
        {
            LogEnergia("envio automatico falhou: " + ex.Message);   // fica na fila
        }
        finally { _enviandoEnergia = false; }
    }

    /// <summary>
    /// 400 só é "dado inválido, nunca vai passar" quando o PRÓPRIO /api/app/energia responde
    /// com {"error": ...}. O 400 do CSRF (sessão sem token, Referer) vem como página HTML e
    /// apagava da fila e do disco até 3000 entradas com "o site recusou" (29/10/2026). Esse
    /// fica na fila e tenta de novo.
    /// </summary>
    private static bool RecusaDefinitiva(int status, string texto) => status == 400 && TryParseObj(texto)?["error"] != null;

    private static string Quantas(IReadOnlyCollection<GuildEnergyLog.Entrada> lote) =>
        $"{lote.Count} entrada{(lote.Count > 1 ? "s" : "")} ({lote.Min(e => e.QuandoUtc).ToLocalTime():dd/MM HH:mm} a {lote.Max(e => e.QuandoUtc).ToLocalTime():dd/MM HH:mm})";

    /// <summary>Aviso curto: some sozinho em 10 s.</summary>
    private void AvisoEnergia(string texto)
    {
        if (_energiaPendente.Count > 0 || _energiaRecusada != null) return;   // o que espera um clique tem prioridade
        TxtEnergiaBanner.Text = texto;
        BtnEnergiaEnviar.Visibility = Visibility.Collapsed;
        BtnEnergiaIgnorar.Visibility = Visibility.Collapsed;
        EnergiaBanner.Visibility = Visibility.Visible;
        _energiaEsconderAviso?.Stop();
        _energiaEsconderAviso?.Start();
    }

    /// <summary>Com uma pergunta na faixa, a recusa espera a vez. Sem nenhuma das duas, a faixa some.</summary>
    private void MostrarRecusaOuEsconder()
    {
        if (_energiaPendente.Count > 0) return;
        if (_energiaRecusada != null) MostrarComFechar(_energiaRecusada);
        else EnergiaBanner.Visibility = Visibility.Collapsed;
    }

    /// <summary>Fica na tela até a pessoa fechar.</summary>
    private void MostrarComFechar(string texto)
    {
        _energiaEsconderAviso?.Stop();
        TxtEnergiaBanner.Text = texto;
        BtnEnergiaEnviar.Visibility = Visibility.Collapsed;
        BtnEnergiaIgnorar.Visibility = Visibility.Visible;
        BtnEnergiaIgnorar.Content = "Fechar";
        EnergiaBanner.Visibility = Visibility.Visible;
    }

    /// <summary>A pergunta. Depois de um envio aceito, traz antes o resultado dele e conta só o que falta.</summary>
    private void MostrarEnergiaPendente(string? enviado = null)
    {
        if (_energiaPendente.Count == 0) { MostrarRecusaOuEsconder(); return; }
        TxtEnergiaBanner.Text = (enviado == null ? "Registro de energia da guild lido: " : enviado + " Falta enviar ") +
                                $"{Quantas(_energiaPendente.Values)}. Confira se é o registro de ENERGIA e envie ao site.";
        BtnEnergiaEnviar.Visibility = Visibility.Visible;
        BtnEnergiaIgnorar.Visibility = Visibility.Visible;
        BtnEnergiaIgnorar.Content = "Ignorar";
        BtnEnergiaEnviar.IsEnabled = true;
        BtnEnergiaEnviar.Content = "Enviar ao site";
        _energiaEsconderAviso?.Stop();
        EnergiaBanner.Visibility = Visibility.Visible;
    }

    // "Ignorar" na pergunta, "Fechar" na recusa e no resultado do envio.
    private void BtnEnergiaIgnorar_Click(object sender, RoutedEventArgs e)
    {
        if (TxtEnergiaBanner.Text == _energiaRecusada) _energiaRecusada = null;
        _energiaPendente.Clear();
        MostrarRecusaOuEsconder();
    }

    private async void BtnEnergiaEnviar_Click(object sender, RoutedEventArgs e)
    {
        if (_enviandoEnergia || _energiaPendente.Count == 0) return;
        _enviandoEnergia = true;
        BtnEnergiaEnviar.IsEnabled = false;
        BtnEnergiaEnviar.Content = "Enviando...";
        string resumo;
        bool ok = false;
        try
        {
            var lote = _energiaPendente.Values.OrderBy(x => x.QuandoUtc).Take(MaxEnergiaPorEnvio).ToList();
            var (status, texto) = await (_postarEnergiaTeste ?? PostarEnergiaAsync)(lote);
            resumo = ResumoEnvioEnergia(texto, out ok);
            if (ok)
            {
                // Só o que foi. Até 22/12/2026 esvaziava tudo: as entradas acima de 3.000 e a
                // página que chegava durante o envio sumiam sem aviso.
                foreach (var x in lote) _energiaPendente.Remove(Chave(x));
            }
            else if (RecusaDefinitiva(status, texto)) LogEnergia($"{Quantas(lote)}: {resumo}");
        }
        catch (System.Exception ex)
        {
            resumo = "Não consegui enviar: " + ex.Message;
        }
        _enviandoEnergia = false;

        if (ok && _energiaPendente.Count == 0) MostrarComFechar(resumo);
        else if (ok) MostrarEnergiaPendente(resumo);
        else if (_energiaPendente.Count > 0)   // vazia: a pessoa clicou em "Ignorar" durante o envio
        {
            TxtEnergiaBanner.Text = resumo;
            BtnEnergiaEnviar.IsEnabled = true;
            BtnEnergiaEnviar.Content = "Tentar de novo";
        }
    }

    /// <summary>
    /// Posta no site com o login do WebView (ver MainWindow.Site.cs). Devolve o código
    /// HTTP (0 = sem resposta) e o JSON da resposta com "status" — o que ResumoEnvioEnergia lê.
    /// </summary>
    private async Task<(int Status, string Texto)> PostarEnergiaAsync(IReadOnlyCollection<GuildEnergyLog.Entrada> lote)
    {
        if (WebView.CoreWebView2 == null) return (0, "");   // o site ainda não abriu: sem login pra usar
        var (stCsrf, csrfJson) = await ChamarSiteAsync(System.Net.Http.HttpMethod.Get, "/api/app/csrf");
        if (stCsrf == 0) return (0, "");
        if (stCsrf != 200) return (401, "{\"erro\":\"login\"}");
        string? token = null;
        try { using var d = System.Text.Json.JsonDocument.Parse(csrfJson); token = d.RootElement.GetProperty("token").GetString(); }
        catch { return (401, "{\"erro\":\"login\"}"); }   // sem token não há envio: tratar como sem login, não como enviado
        var (st, resp) = await ChamarSiteAsync(System.Net.Http.HttpMethod.Post, "/api/app/energia", GuildEnergyLog.ParaJson(lote), token);
        if (st == 0) return (0, "");
        var obj = TryParseObj(resp) ?? new System.Text.Json.Nodes.JsonObject();
        obj["status"] = st;
        return (st, obj.ToJsonString());
    }

    private static void LogEnergia(string msg)
    {
        LogArquivo.Erro("Energia", msg);
    }

    private static System.Text.Json.Nodes.JsonObject? TryParseObj(string s)
    {
        try { return System.Text.Json.Nodes.JsonNode.Parse(s) as System.Text.Json.Nodes.JsonObject; } catch { return null; }
    }

    public static string ResumoEnvioEnergia(string json, out bool ok)
    {
        ok = false;
        if (string.IsNullOrWhiteSpace(json)) return "O site não respondeu a tempo. Tente de novo.";
        System.Text.Json.JsonDocument doc;
        // Página de erro do servidor (HTML) não é "enviado": antes estourava aqui.
        try { doc = System.Text.Json.JsonDocument.Parse(json); }
        catch { return "O site respondeu algo inesperado. Tente de novo."; }
        using (doc)
        {
            var r = doc.RootElement;
            int Num(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.Number ? v.GetInt32() : 0;
            if (r.TryGetProperty("erro", out _) || Num("status") == 401) return "Faça login no site pelo app e tente de novo.";
            if (Num("status") == 403) return "Só a gestão pode enviar o registro de energia.";
            if (Num("status") != 200)
                return r.TryGetProperty("error", out var er) ? "O site recusou: " + er.GetString() : "O site recusou o envio.";
            ok = true;
            return $"Enviado: {Num("novos")} novo(s), {Num("repetidos")} já estavam no site" +
                   (Num("antes_do_zeramento") > 0 ? $", {Num("antes_do_zeramento")} de antes do zeramento (não contam mais)" : "") +
                   (Num("fora_da_guild") > 0 ? $", {Num("fora_da_guild")} fora da guild" : "") +
                   (Num("invalidos") > 0 ? $", {Num("invalidos")} com nome fora do padrão (não entraram)" : "") + ".";
        }
    }
}
