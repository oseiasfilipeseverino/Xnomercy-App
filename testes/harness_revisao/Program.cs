using System.IO;
using System.Reflection;
using XnomercyApp;
using XnomercyApp.Network;

// Nunca nos dados de verdade: pasta temporaria se o rodar.ps1 nao definiu (Network/PastaDados.cs).
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("XNOMERCY_DADOS")))
    Environment.SetEnvironmentVariable("XNOMERCY_DADOS", System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xnomercy_teste_" + Guid.NewGuid().ToString("N")));

// Exercita as correcoes da revisao de 18/10/2026 na DLL REAL do app:
// prata liquida, fama, remontagem de fragmentos por conexao, compra na hora
// confirmada pela resposta, saude da captura, privacidade do diagnostico,
// dominio do site e reconhecimento de mob pelo formato.

int falhas = 0;
void Checar(bool cond, string rotulo)
{
    if (!cond) falhas++;
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")}  {rotulo}");
}
PhotonEvent Ev(int code, Dictionary<byte, object?> p) { p[252] = (short)code; return new(1, p); }

// ── 1. Prata liquida e fama ──────────────────────────────────────────────────
Console.WriteLine("\n-- 1. Fama & Prata");
var f = new FameSilverTracker();
// TakeSilver: 100 de prata bruta, 5 de taxa da zona, 10 de taxa da guild (x10.000)
f.HandleEvent(Ev(62, new() { [0] = 1L, [3] = 1_000_000L, [4] = 50_000L, [5] = 100_000L }));
Checar(f.TotalSilver == 85, $"prata entra LIQUIDA: 100 - 5 - 10 = 85 ({f.TotalSilver}; a 1.0.66 mostrava 100)");
// UpdateFame real (18/10/2026, Premium): o total [1] sobe exatamente o [2] -> o [2] ja tem a Premium
f.HandleEvent(Ev(82, new() { [0] = 64284L, [1] = 24908052832717L, [2] = 9_930_480L, [3] = 5_551_200L, [4] = 2_837_280L, [5] = true }));
Checar(f.TotalFame == 993, $"fama Premium: conta o [2] (993), sem x1,5 de novo ({f.TotalFame}; a 1.1.4 mostrava 1489)");

// ── 2. Fragmentos de conexoes diferentes nao se misturam ─────────────────────
Console.WriteLine("\n-- 2. pacote picado: cada conexao remonta o seu");
byte[] Frag(short peer, int challenge, int startSeq, int numero, byte[] mensagem, int tamanhoPedaco)
{
    int offset = numero * tamanhoPedaco;
    var pedaco = mensagem.Skip(offset).Take(tamanhoPedaco).ToArray();
    int total = (mensagem.Length + tamanhoPedaco - 1) / tamanhoPedaco;
    var b = new List<byte>();
    void I16(short v) { b.Add((byte)(v >> 8)); b.Add((byte)v); }
    void I32(int v) { b.Add((byte)(v >> 24)); b.Add((byte)(v >> 16)); b.Add((byte)(v >> 8)); b.Add((byte)v); }
    I16(peer); b.Add(0); b.Add(1); I32(0); I32(challenge);            // cabecalho do pacote
    b.Add(8); b.Add(0); b.Add(0); b.Add(0); I32(12 + 20 + pedaco.Length); I32(numero + 1);   // comando SendFragment
    I32(startSeq); I32(total); I32(numero); I32(mensagem.Length); I32(offset);
    b.AddRange(pedaco);
    return b.ToArray();
}
EnetPacketParser.Reset();
var msgA = Enumerable.Repeat((byte)0xAA, 20).ToArray();
var msgB = Enumerable.Repeat((byte)0xBB, 20).ToArray();
var saidas = new List<byte[]>();
foreach (var pacote in new[] {
    Frag(1, 111, 5, 0, msgA, 10),      // conexao A, pedaco 1
    Frag(2, 222, 5, 1, msgB, 10),      // conexao B, pedaco 2 (mesma sequencia!)
    Frag(2, 222, 5, 0, msgB, 10),      // conexao B, pedaco 1
    Frag(1, 111, 5, 1, msgA, 10) })    // conexao A, pedaco 2
    saidas.AddRange(EnetPacketParser.ExtractApplicationPayloads(pacote));
Checar(saidas.Count == 2, $"duas mensagens inteiras ({saidas.Count})");
Checar(saidas.Count == 2 && saidas.Any(x => x.SequenceEqual(msgA)) && saidas.Any(x => x.SequenceEqual(msgB)),
       "cada uma so com os proprios bytes (antes A1+B2 fechavam uma mensagem misturada)");

// ── 2b. Comando repetido (ExitLag manda cada pacote por duas rotas) ─────────
Console.WriteLine("\n-- 2b. o mesmo comando chegando duas vezes conta UMA (ExitLag, 20/10/2026)");
byte[] Confiavel(short peer, int challenge, int timestamp, int seq, byte[] mensagem)
{
    var b = new List<byte>();
    void I16(short v) { b.Add((byte)(v >> 8)); b.Add((byte)v); }
    void I32(int v) { b.Add((byte)(v >> 24)); b.Add((byte)(v >> 16)); b.Add((byte)(v >> 8)); b.Add((byte)v); }
    I16(peer); b.Add(0); b.Add(1); I32(timestamp); I32(challenge);   // cabecalho do pacote (o timestamp muda por rota)
    b.Add(6); b.Add(0); b.Add(1); b.Add(0); I32(12 + mensagem.Length); I32(seq);   // SendReliable
    b.AddRange(mensagem);
    return b.ToArray();
}
EnetPacketParser.Reset();
var fama = Enumerable.Repeat((byte)0x82, 24).ToArray();
int Saidas(byte[] p) => EnetPacketParser.ExtractApplicationPayloads(p).Count();
int contadas = Saidas(Confiavel(7, 999, 1000, 41, fama)) + Saidas(Confiavel(7, 999, 1003, 41, fama));   // mesma seq, pacote diferente por fora
Checar(contadas == 1, $"mesma mensagem por duas rotas: conta 1 ({contadas}; antes 2 — fama e prata em dobro)");
contadas = Saidas(Confiavel(7, 999, 1010, 42, fama));
Checar(contadas == 1, "o MESMO conteudo com sequencia nova (fama igual de novo, legitima): conta");
contadas = Saidas(Confiavel(8, 555, 1000, 41, fama));
Checar(contadas == 1, "outra conexao com a mesma sequencia: conta");
Checar(EnetPacketParser.ComandosRepetidos == 1, $"repetidos ignorados: {EnetPacketParser.ComandosRepetidos}");
EnetPacketParser.Reset();

// ── 3. Compra na hora confirmada pela resposta do jogo ───────────────────────
Console.WriteLine("\n-- 3. compra na hora: vale so se o jogo aceitar");
var m = new MarketMailTracker();
string Anuncio(long id, long unit, int qtd) =>
    $"{{\"Id\":{id},\"UnitPriceSilver\":{unit},\"Amount\":{qtd},\"AuctionType\":\"offer\",\"ItemTypeId\":\"T6_PLANKS\"}}";
m.Handle(new Dictionary<byte, object?> { [0] = new string?[] { Anuncio(1, 10_000_000, 50), Anuncio(2, 20_000_000, 50) } });
m.HandleRequest(new Dictionary<byte, object?> { [1] = 5, [2] = 1L, [253] = (short)80 });
Checar(m.Negocios().Count == 1, "o pedido ja aparece na hora");
Checar(m.ConfirmarResposta(80, 7) == "recusada" && m.Negocios().Count == 0, "resposta com erro (ja vendido, sem prata): sai da lista");
m.HandleRequest(new Dictionary<byte, object?> { [1] = 2, [2] = 2L, [253] = (short)80 });
Checar(m.ConfirmarResposta(80, 0) == "confirmada" && m.Total(MarketMailTracker.Tipo.Compra) == 4000, "resposta ok: fica (2 x 2.000)");
Checar(m.ConfirmarResposta(80, 0) == null, "resposta sem pedido esperando nao mexe em nada");
m.HandleRequest(new Dictionary<byte, object?> { [1] = 1, [2] = 2L });   // pedido sem codigo de operacao
Checar(m.Negocios().Count == 2, "pedido sem codigo de operacao conta como antes");

// ── 4. Saude da captura ──────────────────────────────────────────────────────
Console.WriteLine("\n-- 4. saude da captura avisa quando o formato muda");
CaptureHealth.Reset();
string? alertou = null;
CaptureHealth.Alertou += r => alertou = r;
for (int i = 0; i < 5; i++) CaptureHealth.Observar(Ev(6, new() { [0] = 1L, [2] = -10f, [6] = 2L }));
var dano = CaptureHealth.Linhas().First(l => l.Recurso == "Dano e cura");
Checar(!dano.Alerta && dano.Situacao.StartsWith("ok"), $"dano no formato certo: {dano.Situacao}");
Checar(CaptureHealth.Linhas().First(l => l.Recurso == "Loot").Situacao.StartsWith("ainda nao") ||
       CaptureHealth.Linhas().First(l => l.Recurso == "Loot").Situacao.StartsWith("ainda não"), "loot que ainda nao veio nao e' alerta");
for (int i = 0; i < 30; i++) CaptureHealth.Observar(Ev(6, new() { [0] = 1L, [1] = "outra coisa" }));   // patch: o 6 virou outro evento
dano = CaptureHealth.Linhas().First(l => l.Recurso == "Dano e cura");
Checar(dano.Alerta && alertou == "Dano e cura", $"30 eventos 6 fora do formato: alerta ({dano.Situacao})");
CaptureHealth.Marcar("Grupo");
Checar(CaptureHealth.Linhas().First(l => l.Recurso == "Grupo").Vistos == 1, "quem reconhece pelo formato marca direto");

// ── 5. Diagnostico sem chat ──────────────────────────────────────────────────
Console.WriteLine("\n-- 5. diagnostico nao leva chat");
Checar(DiagPrivacidade.EhChat(73) && DiagPrivacidade.EhChat(74) && DiagPrivacidade.EhChat(75) && !DiagPrivacidade.EhChat(29),
       "73/74/75 sao chat; 29 (NewCharacter) nao");
Checar(DiagPrivacidade.Texto("hola alguien q quiera pertenecer a un gremio").StartsWith("<texto omitido"), "frase vira <texto omitido>");
Checar(DiagPrivacidade.Texto("ArqueiroNovato") == "ArqueiroNovato" && DiagPrivacidade.Texto("@MOB_UNDEAD_ARCHER") == "@MOB_UNDEAD_ARCHER",
       "nome de jogador e tag de mob continuam (e' o que a calibracao usa)");

// ── 6. Dominio do site ───────────────────────────────────────────────────────
Console.WriteLine("\n-- 6. o app so roda script no site de verdade");
Checar(SiteConfig.EhDoSite("https://xnomercy.com/gestao") && SiteConfig.EhDoSite("https://www.xnomercy.com/"), "xnomercy.com e www");
Checar(!SiteConfig.EhDoSite("https://xnomercy.com.golpe.net/x"), "xnomercy.com.golpe.net NAO (passava no StartsWith antigo)");
Checar(!SiteConfig.EhDoSite("http://xnomercy.com/") && !SiteConfig.EhDoSite("https://discord.com/") && !SiteConfig.EhDoSite(null),
       "sem https, outro dominio ou vazio: nao");

// 29/10/2026: o WebView (processo elevado) navegava pra qualquer lugar.
// Reflexao: num app antigo, sem o metodo, isto reprova em vez de nao compilar.
var podeAbrir = typeof(SiteConfig).GetMethod("PodeAbrirNoApp");
bool Abre(string? u) => podeAbrir != null && (bool)podeAbrir.Invoke(null, new object?[] { u })!;
Checar(podeAbrir != null, "existe a lista do que a janela do app pode abrir");
Checar(!Abre("https://golpe.net/") && !Abre("http://discord.com/") && !Abre("https://discord.com.golpe.net/")
       && !Abre("file:///C:/Windows/") && !Abre(null), "nao abre: outro site, sem https, imitacao, arquivo local, vazio");
// 21/12/2026 (SEG-22): do Discord, so as paginas do login. Enderecos medidos no login de
// verdade: o site manda pro 1o, que redireciona pro 2o; quem nao esta logado passa pelo 3o.
string[] doLogin = { "https://xnomercy.com/mercado", "https://discord.com/api/oauth2/authorize?client_id=1&state=x",
                     "https://discord.com/oauth2/authorize?client_id=1&state=x", "https://discord.com/login",
                     "https://discord.com/login?redirect_to=%2Foauth2%2Fauthorize%3Fclient_id%3D1" };
Checar(doLogin.All(Abre), $"abre: o site e as paginas do login do Discord ({string.Join(" ", doLogin.Where(u => !Abre(u)))})");
string[] foraDoLogin = { "https://discord.com/", "https://discord.com/app", "https://discord.com/channels/@me", "https://discord.com/invite/abc",
                         "https://discord.com/loginfalso", "https://discord.com/login/../channels/@me", "https://discord.com:8443/login",
                         "https://canary.discord.com/login", "https://cdn.discordapp.com/attachments/1/2/arquivo.exe", "https://discordapp.com/oauth2/authorize" };
Checar(!foraDoLogin.Any(Abre), $"nao abre: o resto do Discord, nem arquivo de anexo ({string.Join(" ", foraDoLogin.Where(Abre))})");
// Se o Discord mudar o endereco do login, e' o errors.log que diz qual pagina ficou de fora.
foreach (var u in new[] { "https://discord.com/channels/123/456?x=789", "https://golpe.net/caminho" })
    typeof(MainWindow).GetMethod("LogNavegacaoBloqueada", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, new object?[] { u });
var barradas = File.ReadAllLines(Path.Combine(PastaDados.Raiz, "errors.log")).Where(l => l.Contains("bloqueada")).TakeLast(2).ToList();
Checar(barradas.Count == 2 && barradas[0].EndsWith(": discord.com/channels") && barradas[1].EndsWith(": golpe.net"),
       $"o registro diz a pagina do Discord barrada, sem numero nenhum ({string.Join(" | ", barradas.Select(l => l[(l.LastIndexOf(": ") + 2)..]))})");

// ── 7. Mob pelo formato (pacote real) ────────────────────────────────────────
Console.WriteLine("\n-- 7. NewMob (123) do pacote real marca mob; jogador nao");
string? real = null;
for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && real == null; d = d.Parent)
    foreach (var c in new[] { Path.Combine(d.FullName, "pacotes_reais.txt"), Path.Combine(d.FullName, "testes", "pacotes_reais.txt") })
        if (File.Exists(c)) { real = c; break; }
Checar(real != null, "achei testes/pacotes_reais.txt");
if (real != null)
{
    var linha = File.ReadAllLines(real).First(l => l.StartsWith("code=123"));
    var ev = (PhotonEvent)PhotonMessageParser.TryParseApplicationMessage(Convert.FromHexString(linha.Split("  ").Last().Trim()))!;
    long id = PhotonParam.ToLong(ev.Parameters[0])!.Value;
    Checar(!PlayerRegistry.IsMob(id), "antes do evento, nao e' mob");
    PlayerRegistry.HandleEvent(ev);
    Checar(PlayerRegistry.IsMob(id), $"depois do 123 real, #{id} e' mob");
}
var falso = Ev(123, new() { [0] = 777L, [1] = "Fulano", [7] = new float[] { 1, 2 }, [14] = 100f });
PlayerRegistry.HandleEvent(falso);
Checar(!PlayerRegistry.IsMob(777), "123 com NOME no [1] (formato de jogador) nao marca mob");

Console.WriteLine("\n-- 8. mob morto (dados reais de 27/08 a 12/09)");
typeof(PlayerRegistry).GetProperty("SelfName")!.GetSetMethod(true)!.Invoke(null, new object?[] { "TANQUE" });
var kills = new OpenWorldKillTracker();
kills.HandleEvent(Ev(166, new() { [0] = 5802L, [1] = 11462549L, [2] = 5750L, [3] = "@MOB_UNDEAD_SOLDIER_CHAMPION", [4] = 5802L, [5] = "TANQUE" }));
kills.HandleEvent(Ev(166, new() { [0] = 1008680L, [1] = 46283685L, [2] = 1008680L, [3] = "Adversario", [4] = 1008680L, [5] = "TANQUE" }));
Checar(kills.TotalKills == 1 && kills.Snapshot().Single().Name == "Undead Soldier Champion",
       $"o mob conta; o JOGADOR derrubado (nome no [3]) nao conta ({kills.TotalKills})");

Console.WriteLine("\n-- 9. fama e prata pelo formato se um patch mexer no numero");
var f2 = new FameSilverTracker();
f2.HandleEvent(Ev(83, new() { [0] = 13080L, [1] = 12080356254972L, [2] = 101149216L, [3] = 16248000L, [4] = 68322840L }));
f2.HandleEvent(Ev(63, new() { [0] = 68979L, [1] = 44551702, [2] = 69518L, [3] = 3855000L, [4] = 192750L, [5] = 366225L, [8] = 10000 }));
Checar(f2.TotalFame == 10114 && f2.TotalSilver == 329, $"fama no 83 e prata no 63 (formato real) ainda contam ({f2.TotalFame}/{f2.TotalSilver})");
var f3 = new FameSilverTracker();
f3.HandleEvent(Ev(81, new() { [0] = 1L, [1] = 167961577008L }));                                     // prata total
f3.HandleEvent(Ev(84, new() { [0] = new long[5], [1] = 1L, [2] = 600000L }));                       // fama amarela
f3.HandleEvent(Ev(61, new() { [0] = 1L, [1] = 639234671876950609L, [2] = 639234671884009375L, [3] = 48916L, [4] = 1015, [5] = 1, [6] = 0, [7] = 1, [8] = 26 }));   // coleta
Checar(f3.TotalFame == 0 && f3.TotalSilver == 0, "vizinhos (81 prata total, 84 fama amarela, 61 coleta) nao viram fama/prata");

Console.WriteLine("\n-- 9b. prata so a SUA: o jogo manda a prata do grupo inteiro");
PlayerRegistry.HandleOpResponse(new PhotonOperationResponse(1, 0, null, new() { [0] = 64284L, [2] = "Voce", [8] = "1313", [253] = (short)2 }));
var f4 = new FameSilverTracker();
f4.HandleEvent(Ev(62, new() { [0] = 63567L, [1] = 42462126, [2] = 65823L, [3] = 2_262_000L, [4] = 113_100L, [8] = 10000 }));   // outro do grupo
f4.HandleEvent(Ev(62, new() { [0] = 64284L, [1] = 42462200, [2] = 65830L, [3] = 1_000_000L, [8] = 10000 }));                    // voce
Checar(f4.TotalSilver == 100, $"so a prata que VOCE pegou entra (100; a 1.1.4 somava a do colega tambem: {f4.TotalSilver})");

Console.WriteLine("\n-- 10. filtro 'So minha guild': a sua guild vem do Join [58]");
PlayerRegistry.HandleOpResponse(new PhotonOperationResponse(1, 0, null, new() { [0] = 15280L, [2] = "TANQUE", [8] = "1313", [58] = "XNoMercy", [253] = (short)2 }));
Checar(PlayerRegistry.OwnGuild == "XNoMercy", $"guild do proprio jogador lida do jogo, sem API ({PlayerRegistry.OwnGuild})");
PlayerRegistry.HandleEvent(Ev(29, new() { [0] = 9001L, [1] = "Aliado", [8] = "xnomercy", [40] = new short[10] }));
PlayerRegistry.HandleEvent(Ev(29, new() { [0] = 9002L, [1] = "Inimigo", [8] = "Black Order", [40] = new short[10] }));
Checar(PlayerRegistry.MesmaGuild("Aliado"), "mesma guild mesmo com maiusculas diferentes");
Checar(!PlayerRegistry.MesmaGuild("Inimigo") && !PlayerRegistry.MesmaGuild("Desconhecido"), "outra guild e guild desconhecida: fora do filtro");

Console.WriteLine("\n-- 11. arquivo ilegivel nao vira 'vazio gravado por cima' (baus.json de 18/10)");
string pastaT = Path.Combine(PastaDados.Raiz, "teste_arquivos");
Directory.CreateDirectory(pastaT);
string arqBaus = Path.Combine(pastaT, "baus.json");
File.WriteAllText(arqBaus, "[{\"Guid\":\"AB\",\"Nome\":\"Recursos\",\"Itens\":[{\"Indi");   // cortado no meio
var baus = new StorageTracker(arqBaus);
byte[] G16(int n) { var b = new byte[16]; b[0] = (byte)n; return b; }
baus.HandleEvent(Ev(32, new() { [0] = 5001L, [1] = 52, [2] = 10 }));
baus.HandleEvent(Ev(99, new() { [0] = 7L, [1] = G16(3), [3] = new long[] { 5001 } }));   // abriu um bau: grava
var guardado = Directory.GetFiles(pastaT, "baus.json.ilegivel-*");
Checar(guardado.Length == 1 && File.ReadAllText(guardado[0]).Contains("Recursos"),
       $"o ilegivel foi GUARDADO de lado antes de gravar ({guardado.Length} copia)");
File.WriteAllText(arqBaus, "[]"); File.Delete(arqBaus);
ArquivoSeguro.Gravar(arqBaus, "[{\"Guid\":\"V1\"}]");
ArquivoSeguro.Gravar(arqBaus, "[{\"Guid\":\"V2\"}]");
File.WriteAllText(arqBaus, "{lixo");
Checar(ArquivoSeguro.Ler<List<StorageTracker.Bau>>(arqBaus, out var doBak) && doBak?.Single().Guid == "V1",
       $"principal estragado: volta da versao anterior (.bak) ({doBak?.FirstOrDefault()?.Guid})");

Console.WriteLine("\n-- 12. historico de sessoes: a mesma sessao nao duplica");
var ini = new DateTime(2026, 10, 18, 20, 0, 0);
SessionHistoryStore.Append(new SessionHistoryEntry { StartTime = ini, EndTime = ini.AddHours(1), Fame = 100 });
SessionHistoryStore.Append(new SessionHistoryEntry { StartTime = ini, EndTime = ini.AddHours(2), Fame = 250 });
var sess = SessionHistoryStore.Load();
Checar(sess.Count(s => s.StartTime == ini) == 1 && sess.First().Fame == 250,
       $"parar e religar / fechar depois de parar: 1 linha, a mais nova ({sess.Count} linha(s))");
Checar(Path.GetFullPath(PastaDados.Raiz).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase),
       $"teste gravou na pasta TEMPORARIA, nao nos dados de verdade ({PastaDados.Raiz})");

Console.WriteLine("\n-- 13. 'Voce' vira o seu nome no que sai do app (Discord, CSV)");
PlayerRegistry.HandleOpResponse(new PhotonOperationResponse(1, 0, null, new() { [0] = 77001L, [2] = "Dono", [8] = "1313", [253] = (short)2 }));
Checar(PlayerRegistry.NomeParaFora("Você") == "Dono" && PlayerRegistry.NomeParaFora("Outro") == "Outro", "NomeParaFora");
var luta = new FightHistory.Luta { Eu = "Dono", DanoTotal = 10, Jogadores = { new FightHistory.Linha { Nome = "Você", Dano = 10 } } };
Checar(luta.Texto().Contains("1. Dono") && luta.Csv().Contains(";Dono;"), "luta salva copiada/exportada com o nome, nao 'Voce'");

Console.WriteLine("\n-- 14. preco do mercado: falha de rede nao vira 'sem preco por 6 horas'");
try { ItemCatalog.EnsureLoadedAsync().GetAwaiter().GetResult(); } catch { }
string? uniqT = ItemCatalog.GetUniqueName(9233);
if (uniqT == null) Console.WriteLine("  info   catalogo de itens indisponivel: teste 14 pulado");
else
{
    ItemValues.BuscarMercado = _ => throw new System.Net.Http.HttpRequestException("sem internet");
    ItemValues.Valor(9233);
    Thread.Sleep(1500);
    var merc = (System.Collections.IDictionary)typeof(ItemValues).GetField("_mercado", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
    var quando = merc.Contains(uniqT) ? ((ValueTuple<long, DateTime>)merc[uniqT]!).Item2 : DateTime.MaxValue;
    Checar(DateTime.UtcNow - quando > TimeSpan.FromHours(5.9),
           $"depois da falha o item volta a ser perguntado em ~2 min (marcado {DateTime.UtcNow - quando:hh\\:mm} atras de proposito)");
    ItemValues.BuscarMercado = null;
}

// -- 15. Revisao de 29/10: A-08, A-09, A-10 -----------------------------------
Console.WriteLine("\n-- 15. arquivo travado, argumentos com espaco, log com teto");
var pasta15 = PastaDados.Raiz;
Directory.CreateDirectory(pasta15);
var arqSess = Path.Combine(pasta15, "sessions.json");
SessionHistoryStore.Clear();
var ini15 = new DateTime(2026, 10, 29, 20, 0, 0);
SessionHistoryStore.Append(new SessionHistoryEntry { StartTime = ini15, EndTime = ini15.AddHours(1), Fame = 1 });
SessionHistoryStore.Append(new SessionHistoryEntry { StartTime = ini15.AddDays(1), EndTime = ini15.AddDays(1).AddHours(1), Fame = 2 });
// Antivirus segurando o arquivo: ninguem le, mas mover ainda e' permitido
// (FileShare.Delete) - era assim que o historico ia pro .corrompido.
using (new FileStream(arqSess, FileMode.Open, FileAccess.Read, FileShare.Delete))
{
    Checar(!ArquivoSeguro.Ler<List<SessionHistoryEntry>>(arqSess, out _), "arquivo travado: Ler devolve false (quem chama nao grava por cima)");
    SessionHistoryStore.Append(new SessionHistoryEntry { StartTime = ini15.AddDays(2), EndTime = ini15.AddDays(2).AddHours(1), Fame = 3 });
}
Checar(!Directory.GetFiles(pasta15, "sessions.json.*").Any(x => x.Contains("ilegivel") || x.Contains("corrompido")),
       "travado nao e' estragado: o historico nao foi tirado do lugar");
Checar(SessionHistoryStore.Load().Count == 2, $"as 2 sessoes continuam la ({SessionHistoryStore.Load().Count}; antes o historico recomecava vazio)");
Checar(File.Exists(arqSess + ".bak"), "sessions.json agora tem .bak");
File.WriteAllText(arqSess, "[{\"StartTime\":");    // estragado de verdade
Checar(SessionHistoryStore.Load().Count == 1, "estragado: volta pela versao anterior (.bak)");
SessionHistoryStore.Clear();
Checar(SessionHistoryStore.Load().Count == 0, "limpar o historico apaga o .bak junto (nao reaparece)");

string[] argsOrig = { "--processStart", @"C:\Users\Fulano Silva\app.exe", "diz \"oi\"", @"pasta com espaco\", "", "simples" };
var linhaCmd = XnomercyApp.Program.JuntarArgumentos(argsOrig);
var volta = Win.Partir("app.exe " + linhaCmd);
Checar(volta.Skip(1).SequenceEqual(argsOrig),
       $"relancar como admin: o Windows parte a linha de volta nos MESMOS argumentos ({string.Join(" | ", volta.Skip(1))})");

LogArquivo.TetoBytes = 200;
var errLog = Path.Combine(pasta15, "errors.log");
for (int i = 0; i < 20; i++) LogArquivo.Erro("teste", new string('x', 50));
Checar(new FileInfo(errLog).Length <= 400 && File.Exists(errLog + ".1"),
       $"errors.log passa do teto e vira .1 ({new FileInfo(errLog).Length} bytes; antes crescia pra sempre)");
// diag_samples.txt: so 5 amostras por abertura do app, mas somava pra sempre (22/12/2026).
var amostrar = typeof(PacketCaptureService).GetMethod("SampleHex", BindingFlags.NonPublic | BindingFlags.Instance)!;
for (int i = 0; i < 4; i++)
{
    using var abertura = new PacketCaptureService();
    for (int j = 0; j < 5; j++) amostrar.Invoke(abertura, new object[] { new byte[60] });
}
var amostras = new FileInfo(Path.Combine(pasta15, "diag_samples.txt"));
Checar(amostras.Length <= 400 && File.Exists(amostras.FullName + ".1"),
       $"diag_samples.txt tambem tem teto ({amostras.Length} bytes depois de abrir o app 4 vezes)");
LogArquivo.TetoBytes = 1024 * 1024;

// -- 16. O que nao pode ir junto pra casa dos outros (revisao de 20/12, melhorias) --
Console.WriteLine("\n-- 16. o caminho deste PC nao vai no app publicado");
// O compilador anota na DLL onde ficou o .pdb, e no .pdb o caminho de cada fonte.
var dll = typeof(PacketCaptureService).Assembly.Location;
using (var pe = new System.Reflection.PortableExecutable.PEReader(File.OpenRead(dll)))
{
    var anotado = pe.ReadCodeViewDebugDirectoryData(pe.ReadDebugDirectory().First(d => d.Type == System.Reflection.PortableExecutable.DebugDirectoryEntryType.CodeView)).Path;
    Checar(!Path.IsPathRooted(anotado), $"a DLL nao leva o caminho da pasta de quem compilou ({(Path.IsPathRooted(anotado) ? "leva" : anotado)})");
}
using (var pdb = System.Reflection.Metadata.MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(dll, ".pdb"))))
{
    var r = pdb.GetMetadataReader();
    var fontes = r.Documents.Select(d => r.GetString(r.GetDocument(d).Name)).ToList();
    Checar(fontes.Count > 50 && !fontes.Any(Path.IsPathRooted), $"nem o .pdb ({fontes.Count(Path.IsPathRooted)} de {fontes.Count} fontes com o caminho inteiro)");
}
// Com .git na pasta, o Source Link guarda o caminho outra vez, num JSON dentro do .pdb.
var pastaDoApp = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, @"..\..\..\..\.."));
var pdbCru = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.ChangeExtension(dll, ".pdb"))).Replace(@"\\", @"\");
Checar(File.Exists(Path.Combine(pastaDoApp, "XnomercyApp.csproj")) && !pdbCru.Contains(pastaDoApp, StringComparison.OrdinalIgnoreCase),
       "nem o Source Link, que so aparece quando a pasta tem .git");

Console.WriteLine(falhas == 0 ? "\nOK: correcoes da revisao" : $"\nFALHOU: {falhas}");
return falhas == 0 ? 0 : 1;

static class Win
{
    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CommandLineToArgvW(string linha, out int n);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr p);

    /// <summary>Parte a linha como o Windows parte pro programa (a mesma regra do .NET).</summary>
    public static string[] Partir(string linha)
    {
        var p = CommandLineToArgvW(linha, out int n);
        try
        {
            var r = new string[n];
            for (int i = 0; i < n; i++)
                r[i] = System.Runtime.InteropServices.Marshal.PtrToStringUni(System.Runtime.InteropServices.Marshal.ReadIntPtr(p, i * IntPtr.Size))!;
            return r;
        }
        finally { LocalFree(p); }
    }
}
