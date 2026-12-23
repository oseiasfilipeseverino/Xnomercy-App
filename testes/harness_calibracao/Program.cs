using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using XnomercyApp.Network;

// Nunca nos dados de verdade: pasta temporaria se o rodar.ps1 nao definiu (Network/PastaDados.cs).
if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("XNOMERCY_DADOS")))
    Environment.SetEnvironmentVariable("XNOMERCY_DADOS", System.IO.Path.Combine(System.IO.Path.GetTempPath(), "xnomercy_teste_" + Guid.NewGuid().ToString("N")));

// Exercita a calibracao automatica dos numeros BAIXOS (EventOffset) e o Leave
// (PlayerRegistry/GroupGear) na DLL REAL. Simula um patch que insere um evento no
// comeco da lista: todos os numeros dali pra frente andam +1.

int falhas = 0;
void Checar(bool cond, string rotulo)
{
    if (!cond) falhas++;
    Console.WriteLine($"  {(cond ? "ok   " : "FALHA")}  {rotulo}");
}
PhotonEvent Ev(int code, Dictionary<byte, object?> p) { p[252] = (short)code; return new(1, p); }
PhotonEvent Golpes(int code) => Ev(code, new() { [0] = 900L, [2] = new float[] { -100f, -50f }, [3] = new float[] { 900f, 850f }, [6] = new short[] { 31, 31 }, [7] = new short[] { 1, 1 } });
PhotonEvent Jogador(int code, long id, string nome) => Ev(code, new() { [0] = id, [1] = nome, [8] = "XNoMercy", [40] = new short[] { 1, 0, 2, 3, 4, 0, 5, 0, 0, 0 } });
EventOffset.Reset();

Console.WriteLine("\n-- 1. pacotes reais de 12/10 confirmam os numeros de hoje");
string? real = null;
for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && real == null; d = d.Parent)
    foreach (var c in new[] { Path.Combine(d.FullName, "pacotes_reais.txt"), Path.Combine(d.FullName, "testes", "pacotes_reais.txt") })
        if (File.Exists(c)) { real = c; break; }
foreach (var l in File.ReadAllLines(real!))
    if (PhotonMessageParser.TryParseApplicationMessage(Convert.FromHexString(l.Split("  ").Last().Trim())) is PhotonEvent e) EventOffset.Observe(e);
Checar(EventOffset.DeltaDano == 0 && GameEventCodes.HealthUpdates == 7 && GameEventCodes.HealthUpdate == 6, "faixa do dano: 6 e 7, como no SAT");

Console.WriteLine("\n-- 2. patch desloca a faixa do dano em +1");
EventOffset.Observe(Golpes(8));
EventOffset.Observe(Golpes(8));
Checar(GameEventCodes.HealthUpdates == 7, "2 vistos ainda nao trocam (evento solto nao engana)");
EventOffset.Observe(Golpes(8));
Checar(EventOffset.DeltaDano == 1 && GameEventCodes.HealthUpdates == 8 && GameEventCodes.HealthUpdate == 7 && GameEventCodes.Leave == 2,
       $"3 vistos: golpes agrupados em 8, golpe em 7, saida em 2 ({GameEventCodes.HealthUpdates}/{GameEventCodes.HealthUpdate}/{GameEventCodes.Leave})");
var reg = typeof(PlayerRegistry);
var byId = (ConcurrentDictionary<long, PlayerInfo>)reg.GetField("_byId", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
byId[31] = new PlayerInfo { Name = "Arqueiro" };
var t = new DamageMeterTracker();
t.HandleEvent(Golpes(8));
Checar(t.Snapshot().FirstOrDefault(x => x.Name == "Arqueiro")?.Damage == 150, "o medidor segue o numero novo sozinho (150 de dano)");
Checar(GameEventCodes.NewCharacter == 29, "a outra faixa nao mexe");

Console.WriteLine("\n-- 3. patch desloca a faixa de nomes/fama/prata em +1");
for (int i = 0; i < 3; i++) EventOffset.Observe(Jogador(30, 500 + i, "Fulano" + i));
Checar(EventOffset.DeltaNomes == 1 && GameEventCodes.NewCharacter == 30 && GameEventCodes.FameGain == 83
       && GameEventCodes.SilverTaken == 63 && GameEventCodes.NewMob == 124 && GameEventCodes.HarvestFinished == 62
       && GatheringTracker.HarvestFinished == 62 && GameEventCodes.LootPickup == 33,
       $"nomes 30, fama 83, prata 63, mob 124, coleta 62, item 33");
Checar(!EventOffset.Observe(Ev(30, new() { [0] = 1L, [1] = "frase com espaco", [40] = new short[10] })).HasValue, "texto com espaco nao e' nome de jogador");

Console.WriteLine("\n-- 4. volta quando o jogo volta");
for (int i = 0; i < 3; i++) EventOffset.Observe(Golpes(7));
for (int i = 0; i < 3; i++) EventOffset.Observe(Jogador(29, 600 + i, "Beltrano" + i));
Checar(GameEventCodes.HealthUpdates == 7 && GameEventCodes.NewCharacter == 29 && GameEventCodes.FameGain == 82, "numeros originais de novo");

Console.WriteLine("\n-- 5. Leave: quem sai da tela e' esquecido pelo numero");
typeof(PlayerRegistry).GetProperty("SelfObjectId")!.GetSetMethod(true)!.Invoke(null, new object?[] { 1L });
PlayerRegistry.HandleEvent(Jogador(29, 700, "Saidor"));
GroupGear.HandleEvent(Jogador(29, 700, "Saidor"));
Checar(PlayerRegistry.NameOf(700) == "Saidor", "antes: 700 e' o Saidor");
PlayerRegistry.HandleEvent(Ev(1, new() { [0] = 700L }));
Checar(PlayerRegistry.NameOf(700) == "#700", "depois do Leave, o 700 fica livre (o proximo dono nao herda o nome)");
Checar(GroupGear.LinhaDe("Saidor").Fonte.StartsWith("visto antes") && GroupGear.ArmaPorNome("Saidor") != null || GroupGear.LinhaDe("Saidor").Fonte.StartsWith("visto antes"),
       $"o equipamento continua pelo nome ({GroupGear.LinhaDe("Saidor").Fonte})");
var reg2 = typeof(PlayerRegistry).GetMethod("RegisterMob", BindingFlags.NonPublic | BindingFlags.Static)!;
reg2.Invoke(null, new object?[] { 800L });
PlayerRegistry.HandleEvent(Ev(1, new() { [0] = 800L }));
Checar(!PlayerRegistry.IsMob(800), "mob que saiu tambem e' esquecido (o numero pode virar jogador)");
byId[1] = new PlayerInfo { Name = "Eu" };
PlayerRegistry.HandleEvent(Ev(1, new() { [0] = 1L }));
Checar(PlayerRegistry.NameOf(1) == "Você", "voce nunca e' esquecido");
PlayerRegistry.HandleEvent(Jogador(29, 701, "Fica"));
PlayerRegistry.HandleEvent(Ev(1, new() { [0] = 701L, [1] = 5, [2] = 6, [3] = 7, [4] = 8 }));
Checar(PlayerRegistry.NameOf(701) == "Fica", "evento 1 com muitos campos nao e' Leave");

Console.WriteLine("\n-- 6. numeracao lembrada entre sessoes (patch de 18/10: +1 -> 0)");
EventOffset.Reset();
var arqN = Path.Combine(Path.GetTempPath(), $"numeracao_{Guid.NewGuid():N}.json");
EventOffset.Arquivo = arqN;
EventOffset.Observe(Ev(209, new() { [0] = 185L, [1] = 2, [4] = new string?[] { "@_Owner", "@_Guild", "@_Everyone" }, [5] = new string?[] { "a", "b", "c" } }));
Checar(EventOffset.Delta == 0 && GameEventCodes.GrabbedLoot == 278 && File.Exists(arqN), "lista de acesso no 209 (sessao real de 18/10): deslocamento 0, gravado em disco");
EventOffset.Reset();
Checar(EventOffset.Delta == 1, "app reabre: comeca no padrao +1...");
EventOffset.Carregar();
Checar(EventOffset.Delta == 0 && GameEventCodes.GrabbedLoot == 278 && GameEventCodes.MobKilled == 165, "...e carrega o 0 conferido na ultima sessao (loot 278, mob morto 165)");
// 29/10/2026: arquivo estragado nao pode voltar ao +1 se o .bak tem o valor conferido
File.Copy(arqN, arqN + ".bak", true);
File.WriteAllText(arqN, "{\"alto\":0,\"da");
EventOffset.Reset();
EventOffset.Carregar();
Checar(EventOffset.Delta == 0, $"numeracao.json estragado: usa o .bak, nao volta ao +1 ({EventOffset.Delta})");
EventOffset.Arquivo = null;
File.Delete(arqN);
File.Delete(arqN + ".bak");
EventOffset.Reset();

// O leitor era um metodo so', com nove assuntos; foi dividido em 22/12/2026. Cada um aqui.
Console.WriteLine("\n-- 7. cada evento do jogo no seu lugar (PlayerRegistry)");
void Chegou(int code, Dictionary<byte, object?> p) => PlayerRegistry.HandleEvent(Ev(code, p));
Chegou(74, new() { [0] = "@MOB_UNDEAD_PULLER_VETERAN", [4] = 901L });
Chegou(74, new() { [0] = "Fulano", [4] = 902L });
Chegou(74, new() { [0] = "@fulano confere isso", [4] = 903L });
Checar(PlayerRegistry.IsMob(901) && !PlayerRegistry.IsMob(902) && !PlayerRegistry.IsMob(903), "quem fala: so a tag interna diz que e' mob (jogador e '@fulano' nao)");
Chegou(166, new() { [3] = "@mob_keeper_giant", [0] = 904L });
Chegou(166, new() { [3] = "Fulano", [0] = 905L });
Checar(PlayerRegistry.IsMob(904) && !PlayerRegistry.IsMob(905), "quem morre: idem, com a tag em outro campo");

var quemSouEu = new List<long?>();
foreach (var (code, id) in new[] { (82, 4001L), (81, 4002L), (62, 4003L), (82, 0L) })
{
    Chegou(code, new() { [0] = id });
    quemSouEu.Add(PlayerRegistry.SelfObjectId);
}
Checar(quemSouEu.SequenceEqual(new long?[] { 4001, 4002, 4003, 4003 }), $"fama e prata dizem qual numero e' voce; zero nao troca ({string.Join(" ", quemSouEu)})");

int versao = PlayerRegistry.VersaoGuildas;
PlayerRegistry.HandleEvent(Jogador(29, 950, "Novato"));
Checar(PlayerRegistry.Get(950) is { Name: "Novato", Guild: "XNoMercy", MainHand: 1 } && PlayerRegistry.GuildOfName("novato") == "XNoMercy", "quem aparece: nome, guild e arma");
PlayerRegistry.HandleEvent(Jogador(29, 950, "Novato"));
Checar(PlayerRegistry.VersaoGuildas == versao + 1, $"a tela so refiltra quando a guild muda ({PlayerRegistry.VersaoGuildas - versao} vez)");
Chegou(29, new() { [0] = 952L, [8] = "XNoMercy" });
Checar(PlayerRegistry.Get(952) == null, "sem nome, nao entra");
Chegou(30, new() { [0] = 950L, [5] = "Outro" });
Chegou(30, new() { [0] = 951L, [5] = "DeAntes" });
Checar(PlayerRegistry.NameOf(950) == "Novato" && PlayerRegistry.GuildOf(950) == "XNoMercy" && PlayerRegistry.NameOf(951) == "DeAntes",
       "quem anda: da nome a quem ja estava na tela, sem mexer em quem ja tem");

PartyTracker.Limpar();
Chegou(279, new() { [0] = 1L, [2] = "Companheiro", [3] = true, [5] = 12159299 });
Chegou(279, new() { [0] = 1L, [1] = "@MOB_KEEPER_GIANT", [2] = "Estranho", [4] = 199, [5] = 1 });
Checar(PlayerRegistry.IsInParty("Companheiro") && !PlayerRegistry.IsInParty("Estranho"), "rateio de fama marca o grupo; loot de mob, no mesmo numero, nao");
PlayerRegistry.HandleEvent(new PhotonEvent(1, new() { [0] = "Transporte", [1] = "Transporte", [2] = "Companheiro" }));
Checar(!PlayerRegistry.IsInParty("Transporte") && PlayerRegistry.IsInParty("Companheiro"), "pacote interno do Photon (sem numero) nao casa com codigo ainda desconhecido");
(GameEventCodes.PartyInviteAccepted, GameEventCodes.PartyMemberStatus, GameEventCodes.PartyMemberLeft) = (9001, 9002, 9003);
Chegou(9001, new() { [0] = "Convidada", [1] = true });
Chegou(9001, new() { [0] = "Recusou", [1] = false });
Chegou(9002, new() { [1] = "Vista" });
Chegou(9003, new() { [2] = "Companheiro" });
(GameEventCodes.PartyInviteAccepted, GameEventCodes.PartyMemberStatus, GameEventCodes.PartyMemberLeft) = (GameEventCodes.Unknown, GameEventCodes.Unknown, GameEventCodes.Unknown);
Checar(PlayerRegistry.IsInParty("Convidada") && !PlayerRegistry.IsInParty("Recusou") && PlayerRegistry.IsInParty("Vista") && !PlayerRegistry.IsInParty("Companheiro"),
       "no dia em que os tres forem calibrados: aceitou entra, recusou nao, visto entra, saiu sai");
Console.WriteLine(falhas == 0 ? "\nOK: calibracao dos numeros baixos e Leave" : $"\nFALHOU: {falhas}");
return falhas == 0 ? 0 : 1;
