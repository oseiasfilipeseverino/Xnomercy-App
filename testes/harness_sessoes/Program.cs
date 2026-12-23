using System.IO;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using XnomercyApp.Network;

// Nunca nos dados de verdade: pasta temporaria se o rodar.ps1 nao definiu (Network/PastaDados.cs).
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("XNOMERCY_DADOS")))
    Environment.SetEnvironmentVariable("XNOMERCY_DADOS", System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xnomercy_teste_" + Guid.NewGuid().ToString("N")));

// Teste de regressao com DADO REAL: repassa cada sessao gravada em testes/sessoes/
// (botao "Exportar sessao p/ analise" do app, anonimizada) pela DLL REAL.
// Regras:
//   1. nenhum rastreador pode dar erro com dado real;
//   2. o que foi reconhecido quando a sessao foi gravada continua reconhecido;
//   3. nenhum alerta de "formato estranho" (seria o app lendo errado o proprio dado);
//   4. o arquivo volta do JSON com os mesmos tipos (o parser do Photon distingue
//      short de int, e o app depende disso);
//   5. nada nele identifica alguem: o repositorio e' publico (21/12/2026).
// Sessao nova do jogo = arquivo novo na pasta = teste novo, sem escrever codigo.

int falhas = 0;
void Checar(bool cond, string rotulo)
{
    if (!cond) falhas++;
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")}  {rotulo}");
}

// Todo texto de uma amostra. Os bytes de 16 em 16 sao ids: conferem do mesmo jeito.
static IEnumerable<string> Textos(JsonNode? n)
{
    if (n is JsonArray a) return a.SelectMany(Textos);
    if (n is JsonObject o)
    {
        if ((string?)o["t"] != "bytes") return o.Where(kv => kv.Key != "t").SelectMany(kv => Textos(kv.Value));
        var b = Convert.FromHexString((string)o["v"]!);
        return b.Length % 16 != 0 ? [] : b.Chunk(16).Select(x => new Guid(x).ToString());
    }
    return n is JsonValue v && v.TryGetValue<string>(out var s) ? new[] { s } : [];
}

// Independente do filtro do app: acusa tambem arquivo gravado por versao antiga.
static bool Identifica(string s)
{
    if (s.Contains('{'))
        return Regex.Matches(s, "\"(\\w+)\"\\s*:\\s*\"([^\"]*)\"").Any(m => m.Groups[1].Value is not ("AuctionType" or "Expires" or "reason") && Identifica(m.Groups[2].Value));
    if (Regex.IsMatch(s, "[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}", RegexOptions.IgnoreCase))
        return !Regex.IsMatch(s, "[0-9a-f]{8}-0000-0000-0000-0000000000aa");
    if (s.Length == 0 || Regex.IsMatch(s, @"^(Nome\d+|Voce|<texto \d+>)$")) return false;
    if (Regex.IsMatch(s, @"\d{10}")) return true;   // conta de console
    return !(Regex.IsMatch(s, @"^[\d.-]+$") || s.Contains('@') || s.Contains('|') || (s.Contains('_') && !Regex.IsMatch(s, "[a-z]{2}")));
}

// O anuncio do mercado levava o id do personagem do vendedor; um duelo, os dois nomes; quem joga
// no console, o numero da conta; e nome de guild com "_" passava por identificador do jogo.
Console.WriteLine("-- o que o \"Exportar sessao\" grava nao identifica ninguem");
const string Id = "11111111-2222-3333-4444-555555555555";
var filtro = new SessaoGravada.Anonimizador();
string idFalso = new Guid(filtro.Bytes(new Guid(Id).ToByteArray())).ToString();
string anuncio = "{\"Id\":1,\"AuctionType\":\"offer\",\"SellerCharacterId\":\"" + Id + "\",\"SellerName\":\"Fulano\",\"BuyerName\":null,\"ItemTypeId\":\"T4_BAG@1\",\"Expires\":\"2026-11-17T09:59:53.2\"}";
Checar(filtro.Texto(anuncio) == anuncio.Replace(Id, idFalso).Replace("Fulano", "Nome1"), $"anuncio do mercado: so o vendedor muda ({filtro.Texto(anuncio)})");
Checar(filtro.Texto("{\"reason\":\"Derrubado\",\"challenger\":\"Fulano\",\"challengee\":\"Beltrano\"}") == "{\"reason\":\"Derrubado\",\"challenger\":\"Nome1\",\"challengee\":\"Nome2\"}",
       "duelo: os dois nomes viram apelido, o mesmo do anuncio");
Checar(filtro.Texto(Id + "@2329") == idFalso + "@2329", $"id escrito em texto vira o mesmo id falso dos bytes ({filtro.Texto(Id + "@2329")})");
Checar(filtro.Texto("2533999999999999").StartsWith("Nome"), "numero de conta de console vira apelido");
Checar(filtro.Texto("Guild_BR").StartsWith("Nome"), "nome de guild com \"_\" vira apelido");
string[] doJogo = { "T6_PLANKS@1", "@MOB_UNDEAD_ARCHER", "@_Guild", "HomeObject@1301", "FOREST_RED_EXIT_10x10_PORTAL", "GUILD_FINDER_BANNER_06", "3005", "4-1", "1.0.11.9999" };
Checar(doJogo.All(s => filtro.Texto(s) == s), $"o que e' do jogo continua igual ({string.Join(" ", doJogo.Where(s => filtro.Texto(s) != s))})");

string? pasta = null;
for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && pasta == null; d = d.Parent)
{
    var c = Path.Combine(d.FullName, "testes", "sessoes");
    if (Directory.Exists(c)) pasta = c;
    else if (Path.GetFileName(d.FullName) == "sessoes") pasta = d.FullName;
}
Checar(pasta != null, "achei testes/sessoes");
var arquivos = pasta == null ? Array.Empty<string>() : Directory.GetFiles(pasta, "*.json").OrderBy(x => x).ToArray();
Checar(arquivos.Length > 0, $"{arquivos.Length} sessao(oes) gravada(s)");

foreach (var arq in arquivos)
{
    Console.WriteLine($"\n-- {Path.GetFileName(arq)}");
    SessionReplay.ZerarEstado();
    var r = new SessionReplay();
    var gravado = r.Arquivo(arq);
    Checar(r.Erros == 0, $"{r.Eventos} eventos e {r.Operacoes} operacoes repassados sem erro ({r.Erros} erros)");
    var agora = CaptureHealth.Linhas().ToDictionary(l => l.Recurso);
    foreach (var (recurso, vistos) in gravado.Where(g => g.Value > 0 && g.Key != "Você"))
        Checar(agora.TryGetValue(recurso, out var l) && l.Vistos > 0,
               $"{recurso}: reconhecido ao gravar ({vistos}) e continua reconhecido ({(agora.TryGetValue(recurso, out var x) ? x.Vistos : 0)})");
    var alertas = agora.Values.Where(l => l.Alerta).Select(l => l.Recurso).ToList();
    Checar(alertas.Count == 0, "nenhum alerta de formato estranho" + (alertas.Count > 0 ? ": " + string.Join(", ", alertas) : ""));

    // ida e volta do formato: o tipo de cada parametro sobrevive
    var raiz = JsonNode.Parse(File.ReadAllText(arq))!.AsObject();
    int tipos = 0, iguais = 0;
    var anon = new SessaoGravada.Anonimizador();
    foreach (var a in raiz["amostras"]!.AsArray())
        foreach (var kv in a!["p"]!.AsObject())
        {
            tipos++;
            var obj = SessaoGravada.Ler(kv.Value);
            var de_novo = SessaoGravada.Valor(obj, anon);
            if ((string?)de_novo?["t"] == (string?)kv.Value?["t"]) iguais++;
        }
    Checar(tipos == iguais, $"{iguais}/{tipos} parametros voltam do JSON com o mesmo tipo");

    // Diz so onde esta, nunca o valor: quem roda isto pode copiar a saida.
    var onde = raiz["amostras"]!.AsArray().SelectMany(a => a!["p"]!.AsObject().Where(kv => Textos(kv.Value).Any(Identifica)).Select(kv => $"{a["k"]} {a["c"]} [{kv.Key}]")).ToList();
    Checar(onde.Count == 0, $"nenhum nome nem id de pessoa ({onde.Count}: {string.Join(", ", onde.Distinct())})");
}

SessionReplay.ZerarEstado();
Console.WriteLine(falhas == 0 ? "\nOK: sessoes gravadas" : $"\nFALHOU: {falhas}");
return falhas == 0 ? 0 : 1;
