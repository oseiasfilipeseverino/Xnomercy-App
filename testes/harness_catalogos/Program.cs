using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using XnomercyApp.Network;

// SEMPRE uma pasta só deste teste, mesmo dentro do rodar.ps1: aqui os catálogos são
// inventados, e os outros testes usam os de verdade da pasta deles.
string pasta = TravaDados.Pasta;
Directory.CreateDirectory(pasta);
// Sem internet: todo pedido bate numa porta fechada e o app cai no arquivo do PC.
HttpClient.DefaultProxy = new WebProxy("http://127.0.0.1:9");

int falhas = 0;
void Checar(bool cond, string rotulo) { if (!cond) falhas++; Console.WriteLine($"  {(cond ? "ok   " : "FALHA")}  {rotulo}"); }

// ── Catálogos inventados, do tamanho dos de verdade ─────────────────────────────
const int Itens = 60_000, Magias = 40_000;
var sb = new StringBuilder("[");
for (int i = 1; i <= Itens; i++)
    sb.Append(i > 1 ? "," : "").Append($"{{\"Index\":\"{i}\",\"UniqueName\":\"T4_TESTE_{i}\",\"LocalizedNames\":{{\"EN-US\":\"Test item {i}\",\"PT-BR\":\"Item de teste {i}\",\"Enchimento\":\"{new string('x', 200)}\"}}}}");
File.WriteAllText(Path.Combine(pasta, "items_cache.json"), sb.Append(']').ToString());

sb.Clear().Append("<spells><colortag name=\"cor\"/>");
for (int i = 0; i < Magias; i++) sb.Append($"<passivespell uniquename=\"MAGIA_{i}\" descricao=\"{new string('x', 100)}\"/>");
File.WriteAllText(Path.Combine(pasta, "spells_cache.xml"), sb.Append("</spells>").ToString());

File.WriteAllText(Path.Combine(pasta, "world_cache.json"), "[{\"Index\":\"4000\",\"UniqueName\":\"Cidade de Teste\"}]");

sb.Clear().Append("{\"items\":{\"weapon\":[");
for (int i = 1; i <= Itens; i++) sb.Append(i > 1 ? "," : "").Append($"{{\"@uniquename\":\"T4_TESTE_{i}\",\"@itempower\":\"700\",\"@twohanded\":\"true\"}}");
File.WriteAllText(Path.Combine(pasta, "items_raw_cache.json"), sb.Append("]}}").ToString());

Console.WriteLine("-- 1. ao abrir o app, nenhum pedaço da carga roda na thread da janela");
var janela = new JanelaFalsa();
void Carregar(string nome, Func<Task> carga, Func<bool> pronto)
{
    janela.Rodar(carga);
    Checar(pronto(), $"{nome}: carregou");
    Checar(janela.Voltas == 0,
           $"{nome}: a janela não foi usada pra ler o arquivo ({janela.Voltas} volta(s), a mais longa de {janela.MaisLongaMs:0} ms)");
}
Carregar("itens", ItemCatalog.EnsureLoadedAsync,
         () => ItemCatalog.GetName(Itens) == $"Item de teste {Itens}" && ItemCatalog.GetUniqueName(1) == "T4_TESTE_1");
Carregar("magias", SpellCatalog.EnsureLoadedAsync,
         () => SpellCatalog.GetName(0) == "MAGIA_0" && SpellCatalog.GetName(Magias - 1) == $"MAGIA_{Magias - 1}");
Carregar("mapas", MapCatalog.EnsureLoadedAsync, () => MapCatalog.Nome("4000") == "Cidade de Teste");
Carregar("IP dos itens", () => ItemPowerCatalog.EnsureLoadedAsync(soCache: true), () => ItemPowerCatalog.Carregado);

Console.WriteLine("\n-- 2. nome pelo código do item, com o catálogo ainda enchendo (aba Vendas aberta na hora)");
var porIndice = (ConcurrentDictionary<int, (string NamePt, string UniqueName)>)typeof(ItemCatalog)
    .GetField("_byIndex", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
var reverso = typeof(ItemCatalog).GetField("_porCodigo", BindingFlags.NonPublic | BindingFlags.Static)!;
int semNome = 0;
const int Rodadas = 40, PorRodada = 20_000;
for (int r = 0; r < Rodadas; r++)
{
    porIndice.Clear();
    reverso.SetValue(null, null);
    var enche = Task.Run(() => { for (int i = 0; i < PorRodada; i++) porIndice[i] = ($"Nome {i}", $"COD_{i}"); });
    while (!enche.IsCompleted) ItemCatalog.GetNameByUnique($"COD_{PorRodada - 1}");
    for (int i = PorRodada - 200; i < PorRodada; i++)
        if (ItemCatalog.GetNameByUnique($"COD_{i}") != $"Nome {i}") { semNome++; break; }
}
Checar(semNome == 0, $"carga terminada: todo item tem nome ({semNome} de {Rodadas} rodadas ficaram com item sem nome pra sempre)");

try { Directory.Delete(pasta, true); } catch { }
Console.WriteLine(falhas == 0 ? "\nOK: catálogos em segundo plano" : $"\nFALHOU: {falhas}");
return falhas == 0 ? 0 : 1;

/// <summary>Faz o papel da thread da janela: roda, conta e cronometra cada pedaço da carga que volta pra ela.</summary>
sealed class JanelaFalsa : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback Fazer, object? Com)> _fila = new();
    public int Voltas { get; private set; }
    public double MaisLongaMs { get; private set; }

    public override void Post(SendOrPostCallback d, object? state) => _fila.Add((d, state));

    public void Rodar(Func<Task> carga)
    {
        Voltas = 0; MaisLongaMs = 0;
        var antes = Current;
        SetSynchronizationContext(this);
        try
        {
            var tarefa = carga();
            while (!tarefa.IsCompleted || _fila.Count > 0)
            {
                if (!_fila.TryTake(out var x, 20)) continue;
                var relogio = Stopwatch.StartNew();
                x.Fazer(x.Com);
                Voltas++;
                MaisLongaMs = Math.Max(MaisLongaMs, relogio.Elapsed.TotalMilliseconds);
            }
        }
        finally { SetSynchronizationContext(antes); }
    }
}
