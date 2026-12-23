using System.Collections;
using System.Collections.ObjectModel;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using XnomercyApp;
using XnomercyApp.Network;

// Pasta própria, sempre: aqui a janela abre com dados inventados (Network/PastaDados.cs).
string pasta = TravaDados.Pasta;
// E sem internet: a janela tenta abrir o site e ver se há versão nova. Porta fechada.
HttpClient.DefaultProxy = new WebProxy("http://127.0.0.1:9");
Environment.SetEnvironmentVariable("WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "--proxy-server=127.0.0.1:9");

// Abre a JANELA REAL do app (sem mostrar), põe dados inventados em cada aba e mede o que a
// pessoa vê (22/12/2026). Conferir o XAML por texto não pegaria: a cor de verdade depende
// do fundo que está atrás, da transparência e do estilo que ganhou.
int falhas = 0;
void Checar(bool cond, string rotulo) { if (!cond) falhas++; Console.WriteLine($"  {(cond ? "ok   " : "FALHA")}  {rotulo}"); }

var t = new Thread(() =>
{
    var app = new App();
    app.InitializeComponent();
    var w = new MainWindow();
    const BindingFlags Dentro = BindingFlags.NonPublic | BindingFlags.Instance;
    object? Chamar(string m, params object?[] a) => (typeof(MainWindow).GetMethod(m, Dentro) ?? throw new MissingMethodException(m)).Invoke(w, a);
    T Campo<T>(string n) => (T)typeof(MainWindow).GetField(n, Dentro)!.GetValue(w)!;
    FrameworkElement El(string n) => (FrameworkElement)w.FindName(n);

    var raiz = (Panel)w.Content;
    void Bombear()
    {
        var f = new System.Windows.Threading.DispatcherFrame();
        w.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => f.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(f);
    }
    // Desenha no tamanho pedido (o de dentro da janela), como se ela estivesse aberta.
    void Desenhar(double largura = 1264, double altura = 761)
    {
        for (int i = 0; i < 2; i++)
        {
            raiz.Measure(new Size(largura, altura));
            raiz.Arrange(new Rect(0, 0, largura, altura));
            raiz.UpdateLayout();
            Bombear();
        }
    }
    void Aba(string tag, string nav) { Chamar("SetActiveNav", El(nav)); Chamar("ShowPanel", tag); Desenhar(); }

    // Como depois do login.
    El("LoginLoading").Visibility = Visibility.Collapsed;
    El("Sidebar").Visibility = Visibility.Visible;
    Chamar("AplicarMenuRecolhido", false);

    // ── 1. Dá pra ler tudo ──────────────────────────────────────────────────
    // Regra WCAG AA: 4,5:1; letra grande (24 px, ou 19 px em negrito), 3:1.
    Console.WriteLine("\n-- 1. contraste de todo texto, em todas as abas (UX-4)");
    var hora = new DateTime(2026, 12, 22, 21, 0, 0);
    Campo<ObservableCollection<LootFeedRow>>("_lootFeed").Add(new LootFeedRow
    {
        Time = "21:00:00", Timestamp = hora, Looter = "[NM] Arqueiro", Item = "1x Bolsa do Mestre", From = "[NM] Druida",
        ItemUniqueName = "T4_BAG", ItemPlainName = "Bolsa do Mestre", Quantity = 1, Valor = 182_000,
    });
    Campo<ObservableCollection<DamageRowDisplay>>("_damageRows").Add(new DamageRowDisplay { Player = "Arqueiro", Damage = 900_000, DamagePct = "24,0%", DamagePctValue = 24, Healing = 9_000, Taken = 40_000, Dps = 1450 });
    Campo<ObservableCollection<MobKillRowDisplay>>("_mobKillRows").Add(new MobKillRowDisplay { Name = "Mob de teste", Kills = 12, KillsPerHour = "3,0" });
    Campo<ObservableCollection<SessionHistoryRowDisplay>>("_sessionRows").Add(new SessionHistoryRowDisplay { Period = "22/12 20:00", Duration = "1:00", Fame = "10", YellowFame = "1", Silver = "5", Damage = "9", LootItems = "2", LootValue = "8", Dps = "7" });
    var amostras = (IList)typeof(MainWindow).GetField("_sessionSamples", Dentro)!.GetValue(w)!;
    for (int i = 0; i < 3; i++) amostras.Add((hora.AddMinutes(i), i * 14_000L, i * 300L));

    var medidos = new Dictionary<string, (double Contraste, double Minimo, string Cor, double Px)>();
    void Medir(string aba)
    {
        foreach (var (texto, cor, fundo, px, negrito) in Tela.Textos(raiz))
        {
            double minimo = px >= 24 || (px >= 18.66 && negrito) ? 3.0 : 4.5;
            medidos[$"{aba}: {texto}"] = (Tela.Contraste(cor, fundo), minimo, cor.ToString(), px);
        }
    }
    foreach (var (tag, nav) in new[] { ("fame", "NavFame"), ("loot", "NavLoot"), ("gathering", "NavGathering"), ("vendas", "NavVendas"), ("mapas", "NavMapas"), ("baus", "NavBaus"), ("grupo", "NavGrupo"), ("sessions", "NavSessions") })
    {
        Aba(tag, nav);
        Medir(tag);
    }
    // O Medidor refaz a lista ao abrir (o tracker está vazio): mostra a linha à mão.
    Aba("damage", "NavDamage");
    Campo<ObservableCollection<DamageRowDisplay>>("_damageRows").Add(new DamageRowDisplay { Player = "Arqueiro", Damage = 900_000, DamagePct = "24,0%", DamagePctValue = 24, Healing = 9_000, Taken = 40_000, Dps = 1450 });
    Desenhar();
    Medir("damage");

    foreach (var (onde, m) in medidos.Where(m => m.Value.Contraste < m.Value.Minimo).OrderBy(m => m.Value.Contraste))
        Console.WriteLine($"  info   {m.Contraste:0.00}:1 (mínimo {m.Minimo:0.0}) {m.Cor} {m.Px:0} px  {onde}");
    int ruins = medidos.Count(m => m.Value.Contraste < m.Value.Minimo);
    Checar(medidos.Count > 80, $"mediu os textos das nove abas ({medidos.Count})");
    Checar(ruins == 0, $"nenhum texto abaixo do mínimo ({ruins} abaixo)");

    Aba("loot", "NavLoot");
    var linha = Tela.Todos<TextBlock>(El("ListCleanLoot")).First(x => new TextRange(x.ContentStart, x.ContentEnd).Text.Contains("pegou"));
    Checar(linha.FontSize >= 13, $"a frase do Loot Log tem 13 px ou mais ({linha.FontSize:0})");
    var partes = linha.Inlines.OfType<Run>().Where(r => r.Text.Trim().Length > 0).ToList();
    string CorDe(string texto) => ((SolidColorBrush)partes.First(r => r.Text.Contains(texto)).Foreground).Color.ToString();
    Checar(CorDe("Druida") != CorDe("pegou"), $"quem perdeu o item se destaca das palavras de ligação ({CorDe("Druida")} e {CorDe("pegou")})");

    // ── 2. Menu recolhido ainda diz se a captura está ligada ────────────────
    Console.WriteLine("\n-- 2. captura com o menu recolhido (UX-5)");
    // A placa de rede de mentira: o clique liga a captura sem abrir rede nem pedir nada.
    int ligou = 0;
    var fora = Campo<ForaDaCaptura>("_fora");
    fora.ComNpcap = () => { ligou++; return true; };
    Button? Bolinha() => Tela.Todos<Button>(El("Sidebar")).FirstOrDefault(b => $"{AutomationProperties.GetName(b)} {b.ToolTip}".Contains("aptur") && b.ActualWidth < 56);
    void Clicar(Button b) { b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Desenhar(); }

    Aba("fame", "NavFame");
    Checar(Bolinha() == null, "menu aberto: sem bolinha a mais (o estado já está escrito embaixo)");
    Chamar("AplicarMenuRecolhido", true);
    Desenhar();
    var bola = Bolinha();
    Checar(bola != null, "menu recolhido: dá pra ver o estado da captura");
    if (bola != null)
    {
        var lugar = bola.TransformToAncestor(raiz).TransformBounds(new Rect(bola.RenderSize));
        Checar(lugar is { Width: >= 40, Height: >= 40, Left: >= 0, Right: <= 56, Bottom: <= 761 }, $"tamanho de dedo e dentro do menu ({lugar.Width:0}x{lugar.Height:0})");
        var vistos = new List<(string Dica, string Forma, string Cor)>();
        void Ver(string espera)
        {
            var desenho = Tela.Todos<System.Windows.Shapes.Path>(bola).Single();
            var cor = ((SolidColorBrush)desenho.Fill).Color;
            vistos.Add(($"{bola.ToolTip}", desenho.Data.ToString(), cor.ToString()));
            Checar($"{bola.ToolTip}".StartsWith(espera) && AutomationProperties.GetName(bola) == $"{bola.ToolTip}",
                   $"\"{bola.ToolTip}\", igual pro leitor de tela");
            double c = Tela.Contraste(cor, Color.FromRgb(0x19, 0x15, 0x13));
            Checar(c >= 3, $"   e aparece no fundo do menu ({c:0.0}:1, mínimo 3)");
        }
        Ver("Captura parada");
        Clicar(bola); Ver("Captura ligada");
        Checar(ligou == 1 && Campo<bool>("_capturing"), "parada: o clique liga a captura");
        Clicar(bola); Ver("Captura pausada");
        Checar(Campo<bool>("_paused") && Campo<bool>("_capturing"), "ligada: o clique pausa, sem desligar");
        Clicar(bola);
        Checar(!Campo<bool>("_paused") && ligou == 1, "pausada: o clique continua");
        Checar(vistos.Select(v => v.Forma).Distinct().Count() == 3 && vistos.Select(v => v.Cor).Distinct().Count() == 3,
               "cada estado tem forma E cor próprias (quem não distingue as cores vê a forma)");
    }
    // Recolhido não tem o nome da aba: sobra o ícone, o fundo e a faixa pra dizer qual está aberta.
    foreach (var recolhido in new[] { true, false })
    {
        Chamar("AplicarMenuRecolhido", recolhido);
        Aba("fame", "NavFame");
        bool Pintado(string botao, string nome) => ((Border)((Button)El(botao)).Template.FindName(nome, El(botao))).Background is SolidColorBrush { Color.A: > 0 };
        string Icone(string botao) => $"{Tela.Todos<System.Windows.Shapes.Path>(El(botao)).First().Stroke}";
        string ouro = $"{((Button)El("NavFame")).Foreground}";
        Checar(Pintado("NavFame", "Accent") && Pintado("NavFame", "BgFill") && Icone("NavFame") == ouro
               && !Pintado("NavLoot", "Accent") && !Pintado("NavLoot", "BgFill") && Icone("NavLoot") != ouro,
               $"menu {(recolhido ? "recolhido" : "aberto")}: só a aba aberta tem faixa, fundo e ícone em destaque ({ouro})");
    }
    Chamar("AplicarMenuRecolhido", false);
    Desenhar();
    Checar(Bolinha() == null, "abrir o menu de novo tira a bolinha");

    // ── 3. Cabe na tela do notebook ─────────────────────────────────────────
    // Full HD com zoom de 150% e a barra de tarefas: sobram 1280x688, ou 1264x649 por dentro
    // da janela. O que passar disso tem que dar pra alcançar rolando.
    Console.WriteLine("\n-- 3. a janela cabe na tela (UX-7)");
    Rect R(double x, double y, double l, double a) => new(x, y, l, a);
    foreach (var (nome, janela, area, espera) in new[]
    {
        ("Full HD sem zoom: fica como está", R(104, 104, 1280, 800), R(0, 0, 1920, 1032), R(104, 104, 1280, 800)),
        ("Full HD com 150%: encolhe e encosta", R(104, 104, 1280, 800), R(0, 0, 1280, 688), R(0, 0, 1280, 688)),
        ("Full HD com 125%: só sobe", R(104, 104, 1280, 800), R(0, 0, 1536, 824), R(104, 24, 1280, 800)),
        ("segundo monitor menor, à esquerda", R(-1300, 90, 1280, 800), R(-1366, 0, 1366, 728), R(-1300, 0, 1280, 728)),
        ("barra de tarefas em cima", R(0, 0, 1280, 800), R(0, 48, 1280, 672), R(0, 48, 1280, 672)),
    })
    {
        var deu = JanelaNaTela.Encaixar(janela, area);
        Checar(deu == espera, $"{nome} ({deu})");
    }
    // A janela de verdade, criada sem aparecer, num monitor simulado do tamanho do notebook.
    double zoom = VisualTreeHelper.GetDpi(w).DpiScaleX;
    var telinha = R(0, 0, 1280 * zoom, 688 * zoom);
    JanelaNaTela.AreaUtil = _ => telinha;
    var ficou = Win.Onde(new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle());
    Checar(telinha.Contains(ficou), $"a janela do app nasce inteira na tela do notebook ({ficou.Width / zoom:0}x{ficou.Height / zoom:0} em {ficou.X:0},{ficou.Y:0})");
    Checar(w.MinWidth > 0 && w.MinHeight > 0 && w.MinWidth <= 1280 && w.MinHeight <= 688, $"e tem tamanho mínimo, que cabe nela ({w.MinWidth:0}x{w.MinHeight:0})");

    // Parado, sem mapa e sem cronômetro, as dez abas cabem sem barra de rolagem no menu.
    Aba("fame", "NavFame");
    Desenhar(1264, 649);
    var abas = Tela.Todos<ScrollViewer>(El("Sidebar")).First();
    Checar(abas.ScrollableHeight == 0, $"no notebook, o menu parado mostra as dez abas sem rolar (passa {abas.ScrollableHeight:0} px)");

    // Dados de sobra em cada aba, o cronômetro da dungeon e a faixa de atualização: o pior caso.
    for (int i = 0; i < 40; i++) Campo<ObservableCollection<MobKillRowDisplay>>("_mobKillRows").Add(new MobKillRowDisplay { Name = $"Mob {i}", Kills = i, KillsPerHour = "1" });
    El("PanelDungeonTimer").Visibility = Visibility.Visible;
    ((TextBlock)El("TxtMapaAtual")).Text = "Mapa: Zona de Teste";
    var coletas = Enumerable.Range(1, 12).Select(i => new { Icone = (object?)null, Nome = $"Recurso {i}", Detalhe = "7 coletas", Total = "81" }).ToList();
    foreach (var (caso, faixa, largura, altura) in new[] { ("", false, 1264.0, 649.0), (" + faixa de atualização", true, 1264.0, 649.0), (" na janela mínima", false, w.MinWidth - 16, w.MinHeight - 39) })
    {
        El("UpdateBanner").Visibility = faixa ? Visibility.Visible : Visibility.Collapsed;
        ((TextBlock)El("UpdateBannerText")).Text = faixa ? "Versão nova pronta" : "";
        foreach (var (tag, nav) in new[] { ("fame", "NavFame"), ("loot", "NavLoot"), ("damage", "NavDamage"), ("gathering", "NavGathering"), ("vendas", "NavVendas"), ("mapas", "NavMapas"), ("baus", "NavBaus"), ("grupo", "NavGrupo"), ("sessions", "NavSessions") })
        {
            Aba(tag, nav);
            if (tag == "gathering") ((ItemsControl)El("ListColeta")).ItemsSource = coletas;   // abrir a aba refaz a lista (vazia)
            Desenhar(largura, altura);
            var perdidos = Tela.Cortados(raiz).Distinct().ToList();
            Checar(perdidos.Count == 0, $"{tag}{caso}: tudo ao alcance{(perdidos.Count == 0 ? "" : $" — {perdidos.Count} fora: {string.Join("; ", perdidos.Take(6))}")}");
        }
    }
    El("UpdateBanner").Visibility = El("PanelDungeonTimer").Visibility = Visibility.Collapsed;

    // ── 4. Aba vazia ensina o próximo passo ─────────────────────────────────
    Console.WriteLine("\n-- 4. listas vazias, tela de bloqueio e aviso de captura (UX-12)");
    Campo<ObservableCollection<MobKillRowDisplay>>("_mobKillRows").Clear();
    // Vale também o pai escondido (a janela não está aberta, então o IsVisible não serve).
    bool AVista(string n)
    {
        for (DependencyObject? o = El(n); o != null && o != raiz; o = VisualTreeHelper.GetParent(o))
            if (o is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }
    void Captura(bool ligada) { if (Campo<bool>("_capturing") != ligada) Chamar("BtnCaptureToggle_Click", w, new RoutedEventArgs()); }
    string Frases(DependencyObject o) => string.Join(" / ", Tela.Textos(o).Select(x => x.Texto));
    PhotonEvent Ev(int codigo, Dictionary<byte, object?> p) { p[252] = (short)codigo; return new(1, p); }
    // O bloco da aba vazia, achado pelo título que a pessoa lê.
    UserControl? Vazio(string painel, string titulo)
    {
        DependencyObject? o = Tela.Todos<TextBlock>(El(painel)).FirstOrDefault(x => x.Text == titulo);
        while (o is not (null or UserControl)) o = VisualTreeHelper.GetParent(o);
        return (UserControl?)o;
    }
    // Os dados chegam por onde o jogo entra: pacote, anúncio do mercado, troca de mapa.
    var mercado = Campo<MarketMailTracker>("_vendas");
    foreach (var (tag, nav, painel, titulo, refazer, sobra, chegar) in new (string, string, string, string, string, string, Action)[]
    {
        ("fame", "NavFame", "PanelFame", "Nenhuma fama ainda", "RefreshFamePanel", "ListMobKills", () =>
        {
            PlayerRegistry.HandleOpResponse(new PhotonOperationResponse(1, 0, null, new() { [0] = 64284L, [2] = "Dono", [253] = (short)2 }));
            Chamar("OnCaptureEvent", Ev(166, new() { [0] = 5802L, [1] = 1L, [2] = 5750L, [3] = "@MOB_UNDEAD_SOLDIER_CHAMPION", [4] = 5802L, [5] = "Dono" }));
        }),
        ("gathering", "NavGathering", "PanelGathering", "Nada coletado ainda", "RefreshColeta", "BtnColetaReset", () =>
            Campo<GatheringTracker>("_gatherTracker").HandleEvent(Ev(61, new() { [0] = 4242L, [1] = 9L, [2] = 0L, [3] = 777L, [4] = 1001, [5] = 3, [6] = 1, [7] = 1 }), 4242)),
        ("vendas", "NavVendas", "PanelVendas", "Nenhuma venda ainda", "RefreshVendas", "BtnVendasReset", () =>
        {
            mercado.Handle(new Dictionary<byte, object?> { [0] = new string?[] { "{\"Id\":9001,\"UnitPriceSilver\":25000000,\"TotalPriceSilver\":250000000,\"Amount\":10,\"AuctionType\":\"offer\",\"ItemTypeId\":\"T6_PLANKS\",\"QualityLevel\":1}" } });
            mercado.HandleRequest(new Dictionary<byte, object?> { [0] = 123L, [1] = 4, [2] = 9001L });
        }),
        ("mapas", "NavMapas", "PanelMapas", "Nenhuma run ainda", "RefreshMapas", "BtnMapasLimpar", () =>
            Campo<MapHistory>("_mapas").Entrou("@RANDOMDUNGEON@teste", DateTime.UtcNow)),
    })
    {
        Captura(false);
        Aba(tag, nav); Chamar(refazer); Desenhar();
        var v = Vazio(painel, titulo);
        Checar(v != null, $"{tag}: a aba vazia diz \"{titulo}\"");
        if (v == null) continue;
        Checar(!AVista(sobra), $"   e esconde o que não serve sem dados ({sobra})");

        Button? Principal() => Tela.Todos<Button>(v).FirstOrDefault(b => b.Background is SolidColorBrush { Color.A: 255 });
        void Apertar() { if (Principal() is Button b) Clicar(b); }
        Checar(Principal() is { ActualHeight: >= 44, Content: "INICIAR CAPTURA" } && Frases(v).Contains("Ligue a captura e "), $"   parada: \"{Frases(v)}\"");
        Desenhar(1264, 649);
        var fora649 = Tela.Cortados(raiz).Distinct().ToList();
        var letras = Tela.Textos(v).ToList();
        Checar(fora649.Count == 0 && letras.All(x => x.Px >= 15 && Tela.Contraste(x.Cor, x.Fundo) >= 4.5),
               $"   tudo ao alcance no notebook, letra de {letras.Min(x => x.Px):0} px ou mais, contraste mínimo {letras.Min(x => Tela.Contraste(x.Cor, x.Fundo)):0.0}:1");

        int antes = ligou;
        Apertar();
        Checar(ligou == antes + 1 && Campo<bool>("_capturing") && Principal() == null && Frases(v).Contains("Captura ligada"), $"   o botão liga a captura e some: \"{Frases(v)}\"");
        Chamar("BtnPauseToggle_Click", w, new RoutedEventArgs()); Desenhar();
        bool pausada = Principal() is { Content: "CONTINUAR CAPTURA" } && Frases(v).Contains("pausada");
        Apertar();
        Checar(pausada && !Campo<bool>("_paused") && Campo<bool>("_capturing"), "   pausada: o botão vira \"Continuar captura\", e continua");

        // O atalho abre a janela "Saúde". Aqui troca o destino pra não pôr janela na tela.
        var ajuda = Tela.Todos<Button>(v).FirstOrDefault(b => Frases(b).Contains("nada aparece"));
        var evento = v.GetType().GetField("AjudaClick", Dentro);
        var destino = evento?.GetValue(v) as Delegate;
        bool chamou = false;
        if (ajuda != null && evento != null)
        {
            evento.SetValue(v, new RoutedEventHandler((_, _) => chamou = true));
            Clicar(ajuda);
            evento.SetValue(v, destino);
        }
        Checar(ajuda is { ActualHeight: >= 44 } && chamou && destino?.Method.Name == "BtnSaudeCaptura_Click", "   \"A captura está ligada e nada aparece?\" abre a Saúde da captura");

        chegar(); Chamar(refazer); Desenhar();
        Checar(Vazio(painel, titulo) == null && AVista(sobra), "   chegou o primeiro dado: o bloco some e o resto aparece");
    }
    Captura(false);

    // Voltar a zero mostra o bloco de novo; carta fechada e mapa sem run não são "vazio".
    Aba("gathering", "NavGathering");
    Clicar((Button)El("BtnColetaReset"));
    Checar(Vazio("PanelGathering", "Nada coletado ainda") != null, "reiniciar a coleta volta ao bloco");
    Aba("vendas", "NavVendas");
    Clicar((Button)El("BtnVendasReset"));
    mercado.Handle(new Dictionary<byte, object?> { [3] = new long[] { 7, 8 }, [10] = new string?[] { "MARKETPLACE_BUYORDER_FINISHED_SUMMARY", "MARKETPLACE_SELLORDER_FINISHED_SUMMARY" }, [11] = new long[] { hora.Ticks, hora.Ticks }, [12] = new bool[] { false, false } });
    Chamar("RefreshVendas"); Desenhar();
    Checar(Vazio("PanelVendas", "Nenhuma venda ainda") != null && AVista("BtnVendasReset") && Frases(El("PanelVendas")).Contains("2 cartas ainda fechadas"), "duas cartas por abrir: o bloco e o aviso das cartas, juntos");
    var mapas = Campo<MapHistory>("_mapas");
    mapas.Limpar(); mapas.Entrou("4000", DateTime.UtcNow); mapas.Limpar();
    Aba("mapas", "NavMapas");
    Checar(mapas.Runs().Count == 0 && mapas.Visitas().Count == 1 && Vazio("PanelMapas", "Nenhuma run ainda") == null && AVista("TxtRunsVazio") && AVista("BtnMapasLimpar"), "mapa sem run: a lista de mapas aparece, com uma linha curta no lugar da run");

    // A tela de bloqueio convida: sem gritar, com uma saída que funciona.
    var podeRastrear = typeof(MainWindow).GetField("_canTracker", Dentro)!;
    var entrou = typeof(MainWindow).GetField("_loggedIn", Dentro)!;
    podeRastrear.SetValue(w, false);
    entrou.SetValue(w, true);
    Aba("loot", "NavLoot");
    var bloqueio = Tela.Textos(El("PanelBlocked")).ToList();
    var grande = bloqueio.OrderByDescending(x => x.Px).First();
    Checar(AVista("PanelBlocked") && grande.Texto != grande.Texto.ToUpperInvariant(), $"o título do bloqueio não grita (\"{grande.Texto}\")");
    Checar(bloqueio.All(x => x.Px >= 15 && Tela.Contraste(x.Cor, x.Fundo) >= 4.5), $"e o resto dá pra ler ({bloqueio.Min(x => x.Px):0} px ou mais)");
    var sair = Tela.Todos<Button>(El("PanelBlocked")).SingleOrDefault();
    if (sair != null) Clicar(sair);
    Checar(sair is { ActualHeight: >= 44 } && !Campo<bool>("_loggedIn") && AVista("LoginLoading") && !AVista("PanelBlocked") && !AVista("Sidebar"), "tem um botão, e ele sai da conta e volta para o login");
    podeRastrear.SetValue(w, true);
    El("LoginLoading").Visibility = Visibility.Collapsed;
    El("Sidebar").Visibility = Visibility.Visible;
    Chamar("AplicarMenuRecolhido", false);

    // Quase nada chegando: o conselho depende do modo. Com o Npcap, o ExitLag funciona (1.1.10).
    string? Aviso(double minutos, long eventos, bool semNpcap) => MainWindow.AvisoDeCapturaVazia(TimeSpan.FromMinutes(minutos), 5000, eventos, semNpcap);
    foreach (var (quando, eventos) in new[] { ("nada chegou", 0L), ("quase nada chegou", 10L) })
    {
        string com = Aviso(2, eventos, false) ?? "", sem = Aviso(2, eventos, true) ?? "";
        Checar(com.Contains("Saúde") && com.Contains("O ExitLag funciona") && !com.Contains("desligue"), $"{quando}, com o Npcap: \"{com}\"");
        Checar(sem.Contains("npcap.com") && sem.Contains("ExitLag") && !sem.Contains("funciona com"), $"{quando}, sem o Npcap: \"{sem}\"");
        Checar(!(com + sem).Any(c => c >= 0x2600), "   sem emoji");
    }
    Checar(Aviso(0.5, 0, false) == null && Aviso(1, 10, false) == null && Aviso(2, 500, true) == null, "cedo demais, ou chegando normal: nenhum aviso");

    // Aviso comprido no Loot Log não empurra os botões para fora.
    Aba("loot", "NavLoot");
    ((TextBlock)El("TxtCaptureStatus")).Text = "Capturando SEM o Npcap (modo alternativo). Funciona na conexão direta; com acelerador de rota (ExitLag) não pega nada. Instale o Npcap (npcap.com) para o modo completo.";
    foreach (double largura in new[] { 1264.0, 984.0 })
    {
        Desenhar(largura, 649);
        var fora2 = Tela.Cortados(raiz).Distinct().ToList();
        Checar(fora2.Count == 0, $"janela de {largura + 16:0}: aviso inteiro e botões ao alcance{(fora2.Count == 0 ? "" : $" — fora: {string.Join("; ", fora2.Take(4))}")}");
    }

    // ── 5. A faixa da energia não tampa a aba, e o modo avançado tem margem ──
    Console.WriteLine("\n-- 5. faixa do registro de energia e modo avançado");
    Rect Lugar(FrameworkElement e) => e.TransformToAncestor(raiz).TransformBounds(new Rect(e.RenderSize));
    var energia = El("EnergiaBanner");
    // A frase mais comprida que o site manda: a da recusa.
    ((TextBlock)El("TxtEnergiaBanner")).Text = "Registro de energia recusado (3000 entradas). O site recusou: há valor acima de 20.000 ou data impossível, então não parece o registro de energia (o de prata é parecido). Nada foi gravado. Se for energia mesmo, envie a planilha pelo site.";
    energia.Visibility = Visibility.Visible;
    foreach (var (caso, largura, altura) in new[] { ("", 1264.0, 761.0), (" no notebook", 1264.0, 649.0), (" na janela mínima", w.MinWidth - 16, w.MinHeight - 39) })
    {
        foreach (var (tag, nav) in new[] { ("fame", "NavFame"), ("loot", "NavLoot"), ("damage", "NavDamage"), ("gathering", "NavGathering"), ("vendas", "NavVendas"), ("mapas", "NavMapas"), ("baus", "NavBaus"), ("grupo", "NavGrupo"), ("sessions", "NavSessions") })
        {
            Aba(tag, nav);
            Desenhar(largura, altura);
            var f = Lugar(energia);
            f.Inflate(-0.5, -0.5);
            var tampados = Tela.Todos<FrameworkElement>(raiz).Where(e => e is TextBlock { Text.Length: > 0 } or ButtonBase { Content: string } && !energia.IsAncestorOf(e) && Lugar(e).IntersectsWith(f))
                               .Select(e => e is TextBlock tb ? tb.Text : $"[{((ButtonBase)e).Content}]").ToList();
            var perdidos = Tela.Cortados(raiz).Distinct().ToList();
            Checar(tampados.Count == 0 && perdidos.Count == 0 && f is { Width: > 300, Top: >= 0 },
                   $"{tag}{caso}: a faixa não tampa nada e tudo segue ao alcance{(tampados.Count == 0 ? "" : $" — tampa: {string.Join("; ", tampados.Take(4))}")}{(perdidos.Count == 0 ? "" : $" — fora: {string.Join("; ", perdidos.Take(4))}")}");
        }
        // Na aba do site, quem está por baixo é o navegador, e o Windows o desenha por cima de tudo.
        Chamar("EsconderPaineis");
        El("WebView").Visibility = Visibility.Visible;
        Desenhar(largura, altura);
        Checar(Lugar(El("WebView")).Top >= Lugar(energia).Bottom, $"site{caso}: a página começa abaixo da faixa ({Lugar(El("WebView")).Top:0} e {Lugar(energia).Bottom:0})");
        El("WebView").Visibility = Visibility.Collapsed;
    }
    var menu = Lugar(El("Sidebar"));
    Checar(menu.Top == 0 && menu.Bottom >= raiz.ActualHeight - 0.5, $"o menu lateral continua de cima a baixo ({menu.Top:0} a {menu.Bottom:0})");
    energia.Visibility = Visibility.Collapsed;

    Aba("loot", "NavLoot");
    double alto = Lugar(El("PanelLoot")).Top;
    Checar(alto == 0, $"sem a faixa, a aba volta para o topo ({alto:0})");
    var avancado = (ToggleButton)El("BtnAdvancedMode");
    avancado.IsChecked = true;
    Chamar("BtnAdvancedMode_Click", avancado, new RoutedEventArgs());
    Campo<ObservableCollection<LootEventRow>>("_lootRows").Add(new LootEventRow { Time = "21:00:00.000", Code = 32, Summary = "[0]=1" });
    Desenhar();
    double margem = Lugar(El("BtnExportCsv")).Left, fim = raiz.ActualWidth - 16;
    var semMargem = Tela.Todos<FrameworkElement>(El("PanelAdvanced")).Where(e => (e is TextBlock { Text.Length: > 0 } or ButtonBase or ListView) && Lugar(e).Left < margem - 0.5).Select(e => $"{(e is TextBlock tb ? tb.Text : e.Name)} em {Lugar(e).Left:0}").ToList();
    Checar(semMargem.Count == 0, $"modo avançado alinhado com o resto da aba, em {margem:0}{(semMargem.Count == 0 ? "" : $" — antes disso: {string.Join("; ", semMargem.Take(4))}")}");
    var lista = Lugar(El("ListLootEvents"));
    Checar(lista.Right <= fim + 0.5 && lista.Bottom <= raiz.ActualHeight - 15.5, $"e com margem à direita e embaixo ({raiz.ActualWidth - lista.Right:0} e {raiz.ActualHeight - lista.Bottom:0})");

    app.Shutdown();
});
t.SetApartmentState(ApartmentState.STA);
t.Start(); t.Join();
try { System.IO.Directory.Delete(pasta, true); } catch { /* o navegador embutido pode estar fechando */ }
Console.WriteLine(falhas == 0 ? "\nharness_visual: tudo ok" : $"\nharness_visual: {falhas} falha(s)");
Environment.Exit(falhas == 0 ? 0 : 1);

/// <summary>Onde a janela ficou, em pixels, perguntando ao Windows.</summary>
static class Win
{
    // O Windows devolve esquerda, topo, direita e pé: quatro inteiros, como o Int32Rect (que os
    // chama de X, Y, Width e Height).
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool GetWindowRect(IntPtr h, out Int32Rect r);
    public static Rect Onde(IntPtr h) => GetWindowRect(h, out var r) ? new Rect(new Point(r.X, r.Y), new Point(r.Width, r.Height)) : Rect.Empty;
}

/// <summary>Lê a tela desenhada: cada texto com a cor e o fundo que a pessoa vê.</summary>
static class Tela
{
    static readonly Color Abismo = Color.FromRgb(0x0A, 0x07, 0x07);   // o fundo granulado do app

    public static IEnumerable<T> Todos<T>(DependencyObject o) where T : DependencyObject
    {
        if (o is UIElement { Visibility: not Visibility.Visible }) yield break;
        if (o is T achou) yield return achou;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
            foreach (var x in Todos<T>(VisualTreeHelper.GetChild(o, i))) yield return x;
    }

    public static IEnumerable<(string Texto, Color Cor, Color Fundo, double Px, bool Negrito)> Textos(DependencyObject raiz)
    {
        foreach (var tb in Todos<TextBlock>(raiz))
        {
            var (fundo, opacidade) = Atras(tb);
            foreach (var r in Corridas(tb.Inlines))
                if (r.Text.Trim().Length > 0 && r.Foreground is SolidColorBrush b)
                    yield return (r.Text.Trim(), Sobre(b.Color, b.Opacity * opacidade, fundo), fundo, r.FontSize, r.FontWeight.ToOpenTypeWeight() >= 700);
        }
    }

    /// <summary>Textos e botões que a pessoa não alcança: passam da janela, ou de um pai que não rola.</summary>
    public static IEnumerable<string> Cortados(FrameworkElement raiz)
    {
        foreach (var e in Todos<FrameworkElement>(raiz).Where(e => e is TextBlock { Text.Length: > 0 } or ButtonBase { Content: string }))
        {
            var r = new Rect(e.RenderSize);
            for (var p = e; p != null; p = VisualTreeHelper.GetParent(p) as FrameworkElement)
            {
                // Dentro de uma área que rola, o que passa do visível se alcança rolando.
                if (p is ScrollContentPresenter { TemplatedParent: ScrollViewer rola })
                {
                    if (rola.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled) { r.Y = 0; r.Height = p.ActualHeight; }
                    if (rola.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled) { r.X = 0; r.Width = p.ActualWidth; }
                }
                var visivel = LayoutInformation.GetLayoutClip(p)?.Bounds ?? (p == raiz || p.ClipToBounds ? new Rect(p.RenderSize) : Rect.Empty);
                if (!visivel.IsEmpty) visivel.Inflate(1.5, 1.5);
                if (!visivel.IsEmpty && !visivel.Contains(r))
                {
                    yield return e is TextBlock tb ? tb.Text : $"[{((ButtonBase)e).Content}]";
                    break;
                }
                if (p == raiz || VisualTreeHelper.GetParent(p) is not Visual pai) break;
                r = p.TransformToAncestor(pai).TransformBounds(r);
            }
        }
    }

    static IEnumerable<Run> Corridas(InlineCollection linhas)
    {
        foreach (var i in linhas)
        {
            if (i is Run r) yield return r;
            if (i is Span s) foreach (var x in Corridas(s.Inlines)) yield return x;
        }
    }

    /// <summary>O fundo de verdade: empilha, de fora pra dentro, o que cada pai pinta.</summary>
    static (Color Fundo, double Opacidade) Atras(DependencyObject o)
    {
        var pilha = new Stack<Brush>();
        double opacidade = 1;
        for (var p = o; p != null; p = VisualTreeHelper.GetParent(p))
        {
            if (p is UIElement u) opacidade *= u.Opacity;
            // O botão pinta o fundo num irmão do texto, não num pai. A caixa de marcar não pinta.
            var b = p switch { CheckBox => null, Border x => x.Background, Panel x => x.Background, ButtonBase x => x.Background, TextBlock x => x.Background, _ => null };
            if (b != null) pilha.Push(b);
        }
        var fundo = Abismo;
        foreach (var b in pilha)
            fundo = b is SolidColorBrush s ? Sobre(s.Color, s.Opacity, fundo) : b is ImageBrush ? Abismo : fundo;
        return (fundo, opacidade);
    }

    static Color Sobre(Color cima, double opacidade, Color baixo)
    {
        double a = cima.A / 255.0 * opacidade;
        byte M(byte f, byte b) => (byte)Math.Round(f * a + b * (1 - a));
        return Color.FromRgb(M(cima.R, baixo.R), M(cima.G, baixo.G), M(cima.B, baixo.B));
    }

    /// <summary>Contraste do WCAG 2 (1 a 21).</summary>
    public static double Contraste(Color a, Color b)
    {
        double Canal(byte v) { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
        double Luz(Color c) => 0.2126 * Canal(c.R) + 0.7152 * Canal(c.G) + 0.0722 * Canal(c.B);
        double x = Luz(a), y = Luz(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}
