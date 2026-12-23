using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace XnomercyApp.Network;

/// <summary>
/// Índice do mapa → nome (18/10/2026), pro histórico de mapas. Mesma fonte e mesmo
/// cache com ETag do ItemCatalog: o world.json formatado do ao-bin-dumps
/// ([{"Index":"4000","UniqueName":"Fort Sterling"}, ...]). O SAT usa o mesmo arquivo
/// (WorldData).
///
/// Mapa instanciado não está na lista: chega como "@RANDOMDUNGEON@&lt;guid&gt;",
/// "@ISLAND@...", "@HIDEOUT@..." — esses ganham nome pelo TIPO (ver Tipo).
/// </summary>
public static class MapCatalog
{
    private const string Url = "https://raw.githubusercontent.com/ao-data/ao-bin-dumps/master/formatted/world.json";
    private static readonly ConcurrentDictionary<string, string> _nomes = new(StringComparer.OrdinalIgnoreCase);
    private static int _carregando;

    private static string CachePath => System.IO.Path.Combine(XnomercyApp.Network.PastaDados.Raiz, "world_cache.json");

    // Task.Run: fora da thread da janela, como os outros catálogos (ver ItemCatalog).
    public static Task EnsureLoadedAsync() => Task.Run(CarregarAsync);

    private static async Task CarregarAsync()
    {
        if (!_nomes.IsEmpty || Interlocked.CompareExchange(ref _carregando, 1, 0) != 0) return;
        try
        {
            string? json = await CacheBaixado.ObterAsync(Url, CachePath, TimeSpan.FromSeconds(30));
            if (json == null) { CacheBaixado.TentarDeNovo(EnsureLoadedAsync); return; }
            try { Carregar(json); }
            catch { CacheBaixado.Invalidar(CachePath); CacheBaixado.TentarDeNovo(EnsureLoadedAsync); }
        }
        catch { /* sem nome de mapa: o histórico mostra o índice */ }
        finally { Interlocked.Exchange(ref _carregando, 0); }
    }

    /// <summary>Lê o world.json (público pro teste).</summary>
    public static void Carregar(string json)
    {
        using var doc = JsonDocument.Parse(json);
        foreach (var m in doc.RootElement.EnumerateArray())
            if (m.TryGetProperty("Index", out var i) && i.GetString() is string idx
                && m.TryGetProperty("UniqueName", out var n) && n.GetString() is string nome)
                _nomes[idx] = nome;
    }

    /// <summary>
    /// Tipo do mapa pelo índice, na mesma ordem de checagem do WorldData.GetMapType do
    /// SAT ("" = mundo aberto/cidade).
    /// </summary>
    public static string Tipo(string indice)
    {
        var u = indice.ToUpperInvariant();
        if (u.Contains("HELLCLUSTER")) return "Hellgate";
        if (u.Contains("RANDOMDUNGEON")) return "Dungeon";
        if (u.Contains("CORRUPTEDDUNGEON")) return "Dungeon Corrompida";
        if (u.Contains("ISLAND")) return "Ilha";
        if (u.Contains("HIDEOUT")) return "Esconderijo";
        if (u.Contains("EXPEDITION")) return "Expedição";
        if (u.Contains("ARENA")) return "Arena";
        if (u.Contains("MISTSDUNGEON")) return "Dungeon das Brumas";
        if (u.Contains("MISTS")) return "Brumas";
        if (u.Contains("HELLDUNGEON")) return "Profundezas Abissais";
        if (u.Contains("DRAGONAREA")) return "Área do Dragão";
        return "";
    }

    /// <summary>Tipos que contam como "run": entra, faz, sai.</summary>
    public static bool EhDungeon(string tipo) => tipo is "Dungeon" or "Dungeon Corrompida" or "Hellgate"
        or "Expedição" or "Dungeon das Brumas" or "Profundezas Abissais";

    public static string Nome(string indice)
    {
        string tipo = Tipo(indice);
        if (tipo.Length > 0) return tipo;
        return _nomes.TryGetValue(indice, out var n) ? n : $"Mapa {indice}";
    }
}
