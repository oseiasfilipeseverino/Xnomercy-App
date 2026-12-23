using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;
using Velopack;
using XnomercyApp.Network;

namespace XnomercyApp;

/// <summary>
/// O que ligar a captura usa de fora do app: a placa de rede, a permissão do Windows e
/// as janelas de aviso. Num lugar só pra o teste trocar tudo, sem abrir rede, sem pedir
/// administrador e sem pôr janela na tela (testes/harness_elevacao).
/// </summary>
public sealed class ForaDaCaptura
{
    public required Func<bool> ComNpcap { get; set; }
    public required Func<bool> SemNpcap { get; set; }
    public required Action Sair { get; set; }
    public Func<bool> EhAdministrador { get; set; } = Elevacao.EhAdministrador;
    public Func<Elevacao.Resultado> ReabrirComoAdministrador { get; set; } = () => Elevacao.Reabrir();
    public Func<string, string, bool> Perguntar { get; set; } = (titulo, texto) =>
        MessageBox.Show(texto, titulo, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    public Action<string, string> Avisar { get; set; } = (titulo, texto) =>
        MessageBox.Show(texto, titulo, MessageBoxButton.OK, MessageBoxImage.Warning);
}

/// <summary>
/// Captura de pacotes: ligar/desligar, pausar, o funil dos eventos do Photon
/// e os diagnosticos.
///
/// Concentra tudo que decide SE e COMO um pacote vira dado na tela — inclusive
/// o aviso de Npcap faltando (AvisarNpcapFaltando), que existe porque sem a
/// opcao "WinPcap API-compatible Mode" o app fechava sozinho na abertura, sem
/// dizer o motivo.
///
/// Parte do MainWindow, dividido por assunto. Classe PARCIAL: continua sendo
/// uma classe so, nada muda de nome e o XAML continua achando os handlers — que
/// e o que test_xaml.py confere a cada passo.
/// </summary>
public partial class MainWindow
{
    // Diagnóstico de rede — escuta sem filtro de porta e diz onde o tráfego do jogo
    // realmente está. Serve pra descobrir por que a captura não pega nada com
    // acelerador de rota (ExitLag): ver PacketCaptureService.Diagnose.
    private async void BtnNetDiag_Click(object sender, RoutedEventArgs e)
    {
        if (_capturing)
        {
            MessageBox.Show("Pare a captura antes de rodar o diagnóstico de rede.",
                            "Diagnóstico", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        BtnNetDiag.IsEnabled = false;
        BtnNetDiag.Content = "Escutando 20s...";
        TxtCaptureStatus.Text = "Diagnóstico de rede rodando — deixe o Albion ABERTO e EM PARTIDA por 20s...";
        try
        {
            // Em thread separada: Diagnose() dorme os 20s de escuta e travaria a UI.
            string report = await Task.Run(() => _capture.Diagnose(20));

            try
            {
                var dir = XnomercyApp.Network.PastaDados.Raiz;
                System.IO.Directory.CreateDirectory(dir);
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "net_diag.txt"), report);
                // Fica no PC; vai junto quando o player usar "Enviar erro p/ liderança".
            }
            catch { /* salvar/enviar é best-effort */ }

            TxtCaptureStatus.Text = "Diagnóstico concluído — salvo em net_diag.txt";
            var win = new Window
            {
                Title = "Diagnóstico de rede",
                Width = 760,
                Height = 560,
                Owner = this,
                Background = Cores.Fundo2,
                Content = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = new TextBox
                    {
                        Text = report,
                        IsReadOnly = true,
                        TextWrapping = TextWrapping.NoWrap,
                        FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                        FontSize = 12,
                        Background = System.Windows.Media.Brushes.Transparent,
                        Foreground = Cores.Texto,
                        BorderThickness = new Thickness(0),
                        Padding = new Thickness(14),
                    }
                }
            };
            win.ShowDialog();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Falha no diagnóstico: {ex.Message}", "Diagnóstico",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            BtnNetDiag.IsEnabled = true;
            BtnNetDiag.Content = "Diagnóstico de rede";
        }
    }

    // Saúde da captura: uma linha por parte do app, com quando o evento dela foi
    // reconhecido pela última vez. Janela simples, atualizada a cada segundo enquanto
    // aberta. Ver Network/CaptureHealth.cs.
    private Window? _janelaSaude;

    private void BtnSaudeCaptura_Click(object sender, RoutedEventArgs e)
    {
        if (_janelaSaude is { IsVisible: true }) { _janelaSaude.Activate(); return; }

        var lista = new StackPanel { Margin = new Thickness(18) };
        var janela = new Window
        {
            Title = "Saúde da captura",
            Width = 760,
            Height = 560,
            Owner = this,
            Background = Cores.Fundo2,
            Content = MontarConteudoSaude(lista),
        };

        void Desenhar()
        {
            lista.Children.Clear();
            lista.Children.Add(new TextBlock
            {
                Text = _capturing
                    ? (_paused ? "Captura PAUSADA — nada é contado até despausar." : "Captura ligada. Cada linha diz quando o app reconheceu aquela parte pela última vez.")
                    : "Captura parada — ligue a captura para ver os eventos chegando.",
                Foreground = Cores.Texto, FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6),
            });
            lista.Children.Add(new TextBlock
            {
                Text = $"Numeração de eventos: SAT {EventOffset.Delta:+0;-0;0} " +
                       (EventOffset.ConfirmadoEm is DateTime c ? $"(conferida no jogo às {c:HH:mm})" : "(ainda não conferida nesta sessão)"),
                Foreground = Cores.Texto2, FontSize = 12, Margin = new Thickness(0, 0, 0, 14),
            });
            foreach (var l in CaptureHealth.Linhas())
            {
                var linha = new Grid { Margin = new Thickness(0, 0, 0, 8) };
                linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
                linha.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var nome = new TextBlock { Text = l.Recurso, Foreground = Cores.Ouro, FontWeight = FontWeights.SemiBold, FontSize = 14 };
                var sit = new TextBlock
                {
                    Text = l.Situacao, TextWrapping = TextWrapping.Wrap, FontSize = 13,
                    Foreground = l.Alerta ? Cores.VermelhoTexto : l.UltimoUtc != null || l.Vistos > 0 ? Cores.SucessoTexto : Cores.Texto2,
                };
                Grid.SetColumn(sit, 1);
                linha.Children.Add(nome);
                linha.Children.Add(sit);
                lista.Children.Add(linha);
            }
        }

        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) => Desenhar();
        janela.Closed += (_, _) => timer.Stop();
        Desenhar();
        timer.Start();
        _janelaSaude = janela;
        janela.Show();
    }

    // O "Diagnóstico de rede" saiu do menu (pedido do Oseias, 18/10/2026) e mora aqui,
    // no rodapé da Saúde da captura: é a ferramenta pra quando o jogo passa por ExitLag,
    // VPN ou acelerador e quase nada chega — escuta 20s e diz por onde o tráfego anda.
    private UIElement MontarConteudoSaude(StackPanel lista)
    {
        var rodape = new StackPanel { Margin = new Thickness(18, 4, 18, 16) };
        rodape.Children.Add(new TextBlock
        {
            Text = "Usa ExitLag, VPN ou acelerador e quase nada aparece? Pare a captura, deixe o Albion aberto e em jogo " +
                   "(com o acelerador LIGADO) e rode o diagnóstico. Ele salva o net_diag.txt pra liderança analisar.",
            Foreground = Cores.Texto2, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8),
        });
        var botao = new Button
        {
            Content = "Diagnóstico de rede (ExitLag / VPN)", Padding = new Thickness(14, 6, 14, 6),
            HorizontalAlignment = HorizontalAlignment.Left, Background = Cores.Fundo4, Foreground = Cores.Ouro,
            BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand,
        };
        botao.Click += (s, e) => BtnNetDiag_Click(s, e);
        rodape.Children.Add(botao);
        var painel = new DockPanel();
        DockPanel.SetDock(rodape, Dock.Bottom);
        painel.Children.Add(rodape);
        painel.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = lista });
        return painel;
    }

    // Exporta o formato dos eventos desta captura, sem nada pessoal (ver
    // Network/SessaoGravada.cs). É o arquivo que a liderança usa pra conferir no
    // jogo o que o app reconhece — e que vira teste em testes/sessoes/.
    private void BtnExportarSessao_Click(object sender, RoutedEventArgs e)
    {
        if (SessaoGravada.Amostras == 0)
        {
            MessageBox.Show("Ainda não há nada gravado. Ligue a captura, jogue um pouco e tente de novo.",
                            "Exportar sessão", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            FileName = $"sessao_xnomercy_{DateTime.Now:yyyyMMdd_HHmm}.json",
            Filter = "Sessão (*.json)|*.json",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var versao = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";
            int n = SessaoGravada.Exportar(dlg.FileName, versao);
            MessageBox.Show($"Sessão salva ({n} amostras) em:\n{dlg.FileName}\n\n" +
                            "O arquivo tem só o FORMATO dos eventos do jogo: nomes viram apelidos (Nome1, Nome2...), " +
                            "frases e chat não entram. Pode mandar pra liderança.",
                            "Exportar sessão", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Falha ao salvar: " + ex.Message, "Exportar sessão", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ── Loot Log (Fase 2) ────────────────────────────────────────────────────
    private void BtnAdvancedMode_Click(object sender, RoutedEventArgs e)
    {
        bool advanced = BtnAdvancedMode.IsChecked == true;
        PanelAdvanced.Visibility = advanced ? Visibility.Visible : Visibility.Collapsed;
        ListCleanLoot.Visibility = advanced ? Visibility.Collapsed : Visibility.Visible;
        _advancedVisible = advanced && PanelLoot.Visibility == Visibility.Visible;
    }

    // Recebe todo evento decodificado do pacote e repassa pros trackers — exceto
    // enquanto pausado, onde o pacote continua sendo capturado (Npcap não é desligado)
    // mas nada é contado: loot/dano/fama ficam exatamente como estavam até despausar.
    private void OnCaptureEvent(PhotonEvent evt)
    {
        if (_paused) return;
        SessaoGravada.Evento(evt);         // formato do evento, anonimizado (Exportar sessão para análise)
        OnPhotonEvent(evt);
        EventOffset.Observe(evt);          // calibração automática da numeração (antes de quem usa os códigos)
        CaptureHealth.Observar(evt);       // saúde da captura: número fixo chegou no formato esperado?
        ItemValues.Observar(evt);          // valor estimado de item que o jogo manda (valor do loot)
        GroupGear.HandleEvent(evt);        // equipamento de quem está por perto (painel do grupo)
        _faccao.HandleEvent(evt);          // pontos de facção e Might & Favor
        _baus.HandleEvent(evt);            // conteúdo de baú e banco
        PartyTracker.Handle(evt);          // grupo exato (eventos de grupo do jogo)
        if (_gatherTracker.HandleEvent(evt)) _coletaDirty = true;   // aba Coleta
        PlayerRegistry.HandleEvent(evt);
        _fameTracker.HandleEvent(evt);
        _damageTracker.HandleEvent(evt);
        _killTracker.HandleEvent(evt);
    }

    /// <summary>
    /// Explica que falta o Npcap, em vez de deixar o app fechar.
    ///
    /// O texto diz O QUE instalar, ONDE, e a opção que precisa estar marcada —
    /// "WinPcap API-compatible Mode". Sem ela o Npcap instala mas o wpcap.dll
    /// não aparece, e o sintoma volta idêntico.
    /// </summary>
    private void AvisarNpcapFaltando()
    {
        TxtCaptureStatus.Text = "Npcap não encontrado — a captura precisa dele.";
        BtnCaptureToggle.Content = "Iniciar captura";
        _capturing = false;

        bool baixar = _fora.Perguntar("Npcap não encontrado",
            "A captura precisa do Npcap, que não está instalado nesta máquina.\n\n" +
            "Baixe em npcap.com e, durante a instalação, MARQUE a opção\n" +
            "\"Install Npcap in WinPcap API-compatible Mode\".\n\n" +
            "Sem essa opção ele instala mas o app continua não achando.\n\n" +
            "Abrir a página de download agora?");

        if (!baixar)
            return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://npcap.com/#download")
                          { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            // Sem navegador padrão configurado, por exemplo. O texto acima já
            // trouxe o endereço, então não vale insistir.
            System.Diagnostics.Debug.WriteLine($"[npcap] abrir download: {ex.Message}");
        }
    }

    /// <summary>
    /// A captura precisa de administrador e o app não está como administrador: explica,
    /// pergunta e reabre. O pedido do Windows é o último passo — e se a pessoa clicar em
    /// "Não" nele, o app continua aberto e diz o que fazer (UX-6: antes fechava calado).
    /// </summary>
    private void PedirAdministrador(bool semNpcap)
    {
        string motivo = semNpcap
            ? "O Npcap não está instalado neste PC. Sem ele, o app só consegue ler o jogo como administrador, " +
              "e só na conexão direta (com ExitLag não funciona)."
            : "O Windows não deixou o app abrir a placa de rede. Como administrador costuma funcionar.";
        bool reabrir = _fora.Perguntar("Permissão de administrador",
            motivo + "\n\nAbrir o app como administrador agora? Ele fecha, abre de novo e já começa a capturar.\n" +
            "Quando o Windows perguntar, clique em Sim.");
        if (!reabrir)
        {
            TxtCaptureStatus.Text = "Captura parada: precisa de administrador" + (semNpcap ? " ou do Npcap." : ".");
            if (semNpcap) AvisarNpcapFaltando();
            return;
        }

        switch (_fora.ReabrirComoAdministrador())
        {
            case Elevacao.Resultado.Aberto:
                _fora.Sair();
                break;
            case Elevacao.Resultado.Recusado:
                TxtCaptureStatus.Text = "Captura parada: a permissão de administrador foi recusada.";
                _fora.Avisar("A captura não começou",
                    "A permissão de administrador foi recusada, e a captura precisa dela.\n\n" +
                    "Para tentar de novo, clique em \"Iniciar captura\" e escolha Sim quando o Windows perguntar.\n" +
                    "O resto do app continua funcionando.");
                break;
            default:
                TxtCaptureStatus.Text = "Captura parada: o Windows não reabriu o app como administrador.";
                _fora.Avisar("A captura não começou",
                    "O Windows não conseguiu reabrir o app como administrador.\n\n" +
                    "Feche o app (clique com o botão direito no ícone perto do relógio e escolha Sair). Depois clique com o " +
                    "botão direito no atalho do XnoMercy e escolha \"Executar como administrador\".");
                break;
        }
    }

    private void BtnCaptureToggle_Click(object sender, RoutedEventArgs e)
    {
        if (!_capturing)
        {
            // Sem o Npcap instalado, o SharpPcap estoura DllNotFoundException ao
            // procurar wpcap.dll — e o app FECHAVA. O único rastro era um arquivo
            // de crash que o tester tinha que nos mandar; aconteceu 14 vezes com a
            // mesma pessoa antes de alguém entender o que era.
            //
            // Faltar o Npcap é situação normal (instalação nova, ou ele foi
            // removido por outro programa), não erro do app. Merece instrução, não
            // tela fechando.
            // Sem o Npcap, tenta o modo alternativo (raw socket do Windows) antes de
            // desistir: a captura funciona na conexão direta, e o aviso continua
            // dizendo que o Npcap é o completo (com ExitLag, só ele pega).
            bool semNpcap = false;
            try
            {
                _capturing = _fora.ComNpcap();
            }
            catch (DllNotFoundException)
            {
                semNpcap = true;
            }
            catch (TypeInitializationException ex) when (ex.InnerException is DllNotFoundException)
            {
                // O SharpPcap às vezes embrulha a falha na inicialização do tipo.
                semNpcap = true;
            }
            // Sem administrador o Windows recusa o modo alternativo. Pede agora, só pra quem
            // precisa — o app abre sem administrador (Elevacao.cs).
            if (!_capturing && !_fora.EhAdministrador())
            {
                PedirAdministrador(semNpcap);
                return;
            }
            if (semNpcap)
            {
                _capturing = _fora.SemNpcap();
                if (!_capturing)
                {
                    AvisarNpcapFaltando();
                    return;
                }
                _avisoCaptura = "Capturando SEM o Npcap (modo alternativo). Funciona na conexão direta; com acelerador " +
                                "de rota (ExitLag) não pega nada. Instale o Npcap (npcap.com) para o modo completo.";
            }
            if (_capturing)
            {
                // Marca no arquivo onde esta sessão começa e devolve o orçamento
                // inteiro dos diagnósticos pra ela. Sem isso os arquivos acumulavam
                // sessão em cima de sessão sem divisória, e a segunda captura do dia
                // já nascia sem cota por causa da primeira.
                PartyCalibrationLog.IniciarSessao();
                ReiniciarDiagNomeados();
                CaptureHealth.Reset();   // a saúde vale pra esta captura
                SessaoGravada.Iniciar(); // e a gravação pra análise também
                if (!_capture.ModoSemNpcap) _avisoCaptura = null;
            }
            BtnCaptureToggle.Content = _capturing ? "Parar captura" : "Iniciar captura";
        }
        else
        {
            _capture.Stop();
            _capturing = false;
            _paused = false;
            BtnCaptureToggle.Content = "Iniciar captura";
            BtnPauseToggle.Content = "Pausar";
            TxtCaptureStatus.Text = "Parado";
            SaveSessionToHistory();
        }
        UpdateCaptureIndicator();
    }

    // Pausa só a contagem (loot/dano/fama) — a captura de pacote continua rodando,
    // então despausar não perde nada que tenha chegado nesse meio tempo, só ignora.
    private void BtnPauseToggle_Click(object sender, RoutedEventArgs e)
    {
        _paused = !_paused;
        BtnPauseToggle.Content = _paused ? "Despausar" : "Pausar";
        UpdateCaptureIndicator();
    }

    // Menu recolhido: a bolinha faz o que a dica dela promete.
    private void BtnCapturaRecolhida_Click(object sender, RoutedEventArgs e)
    {
        if (_capturing || _paused) BtnPauseToggle_Click(sender, e);
        else BtnCaptureToggle_Click(sender, e);
    }

    // Indicador global de captura na sidebar (visível de qualquer aba): o texto com o menu
    // aberto, a bolinha com ele recolhido.
    private void UpdateCaptureIndicator()
    {
        var (estado, cor, corTexto, forma, dica) =
            _paused    ? ("Pausado",        Cores.OuroClaro, Cores.OuroClaro,    "FormaPausada", "Captura pausada · clique para continuar")
          : _capturing ? ("Capturando",     Cores.Sucesso,   Cores.SucessoTexto, "FormaLigada",  "Captura ligada · clique para pausar")
          :              ("Captura parada", Cores.Texto2,    Cores.Texto2,       "FormaParada",  "Captura parada · clique para ligar");
        CaptureDot.Fill = BtnCapturaRecolhida.Foreground = cor;
        CaptureStateLabel.Text = estado;
        CaptureStateLabel.Foreground = corTexto;
        FormaCaptura.Data = (System.Windows.Media.Geometry)FindResource(forma);
        BtnCapturaRecolhida.ToolTip = dica;
        System.Windows.Automation.AutomationProperties.SetName(BtnCapturaRecolhida, dica);
        foreach (var vazio in new[] { VazioFama, VazioColeta, VazioVendas, VazioMapas }) vazio.Mostrar(_capturing, _paused);
        // Único jeito de saber o estado com a janela escondida (fechar pelo "X" só
        // esconde, não para a captura) era abrir a janela de novo — agora aparece
        // passando o mouse no ícone da bandeja, sem precisar reabrir nada.
        TrayIcon.ToolTipText = $"XnoMercy — {estado}";
    }

    /// <summary>
    /// Ligada, mas quase nada do jogo chega: o que dizer à pessoa, ou null se está tudo bem
    /// (ou se ainda é cedo). O conselho depende do modo: com o Npcap o ExitLag funciona desde a
    /// 1.1.10, e mandar desligar era errado; sem o Npcap o app só lê a conexão direta.
    /// </summary>
    public static string? AvisoDeCapturaVazia(TimeSpan ligada, long pacotes, long eventos, bool semNpcap)
    {
        // O sinal de "não está funcionando" é EVENTO DECODIFICADO em zero, não
        // pacote bruto: o filtro agora é "udp" (a porta do jogo é descoberta pelo
        // conteúdo, porque acelerador de rota sorteia porta), então sempre chega
        // algum UDP da máquina e o contador bruto nunca fica em 0. O que importa
        // é se algo virou evento do Albion de verdade.
        // Pouco evento com muito pacote: o jogo está passando por fora (acelerador de
        // rota, VPN). Caso real de 18/10: 5 eventos em 34s com o jogo aberto, e o
        // diagnóstico de rede sem nada nas portas do Albion. Antes só avisava com ZERO.
        double porMinuto = eventos / Math.Max(ligada.TotalMinutes, 0.01);
        string? oQue =
            eventos == 0 && ligada.TotalSeconds > 45
                ? $"Nada do Albion chegou ainda ({pacotes} pacotes vistos). Confira se o jogo está aberto e com o personagem no mapa."
          : eventos > 0 && ligada.TotalMinutes > 1.5 && porMinuto < 60 && pacotes > 3000
                ? $"Quase nada do Albion está chegando ({porMinuto:0} eventos por minuto)."
          : null;
        if (oQue == null) return null;
        return oQue + (semNpcap
            ? " Sem o Npcap o app só lê a conexão direta: instale o Npcap (npcap.com), ou desligue o ExitLag, a VPN ou o acelerador enquanto usa o app."
            : " O ExitLag funciona com o app; uma VPN pode esconder o jogo. Se continuar assim, abra \"Saúde\" no menu e rode o Diagnóstico de rede.");
    }

    // Marcação manual de momento: usuário clica bem na hora que pega um item.
    // Marca em verde qualquer linha (já na lista ou que ainda vai chegar) dentro
    // de ±1.5s do clique — assim dá pra achar o evento certo sem precisar de
    // filtro por código (que exigia adivinhar quais códigos são "ruído").
    private static readonly TimeSpan MarkWindow = TimeSpan.FromSeconds(4);
    // Lock: a UI adiciona/limpa (BtnMarkMoment/BtnClearMarked) enquanto a thread de
    // captura enumera em OnPhotonEvent — sem proteção, um "Collection was modified"
    // estourava na captura e o catch do OnPacketArrival descartava o pacote INTEIRO
    // em silêncio (perdendo fama/loot daquele pacote).
    private readonly object _markersLock = new();
    private readonly List<DateTime> _markers = new();

    // Confirmado pela própria estrutura repetitiva (mesmo formato em todo pacote,
    // disparando a cada poucos ms) que os códigos 1 e 3 são sincronização de
    // movimento/posição — irrelevantes pra achar o evento de loot. Excluídos só da
    // caixa de marcados (a lista principal continua mostrando tudo, sem filtro).
    private static readonly HashSet<int> MovementNoiseCodes = new() { 1, 3 };

    private void BtnMarkMoment_Click(object sender, RoutedEventArgs e)
    {
        var now = DateTime.Now;
        lock (_markersLock) _markers.Add(now);
        foreach (var row in _lootRows)
        {
            if (Math.Abs((row.Timestamp - now).TotalSeconds) <= MarkWindow.TotalSeconds && !row.IsNearMark)
            {
                row.IsNearMark = true;
                if (!MovementNoiseCodes.Contains(row.Code))
                    _markedRows.Insert(0, row);
            }
        }
    }

    private void BtnClearMarked_Click(object sender, RoutedEventArgs e)
    {
        _markedRows.Clear();
        lock (_markersLock) _markers.Clear();
    }

    private void OnPhotonEvent(PhotonEvent evt)
    {
        DiagLogBigEvent(evt);   // calibração: loga eventos com números grandes (fama/prata)
        DiagLogNamedEvent(evt); // calibração: loga eventos com texto (achar o código real de NewMob)
        PartyCalibrationLog.LogEvent(evt);   // calibração: achar quem carrega o roster do grupo

        var now = DateTime.Now;
        bool isGrabbedLoot = evt.EventCode == GameEventCodes.GrabbedLoot;
        bool isLootCandidate = evt.EventCode == GameEventCodes.LootPickup || evt.EventCode == GameEventCodes.LootPickupEquipment;

        // Alimenta o cache de itens recém-vistos (NewSimpleItem/32) SEMPRE, não só com
        // o modo avançado visível — é o que permite ao SelfLootDetector resolver nome/
        // quantidade quando o "pegar tudo" (InventoryMoveGivenItems) chega com os
        // ObjectIds dos itens.
        if (evt.EventCode == GameEventCodes.LootPickup
            && evt.Parameters.TryGetValue(0, out var objIdObj) && evt.Parameters.TryGetValue(1, out var idxObj))
        {
            long objId = ToLong(objIdObj);
            int idx = (int)ToLong(idxObj);
            long qty = evt.Parameters.TryGetValue(2, out var qObj) ? ToLong(qObj) : 1;
            if (objId > 0) SelfLootDetector.RegisterDiscoveredItem(objId, idx, qty);
        }

        // Feed normal = SÓ loot com origem (de quem). O evento 279 (saque de corpo/mob)
        // sempre traz a origem; os pickups do seu inventário (login, troca de zona, baú
        // via code 32) NÃO têm origem, então não poluem o normal — ficam só no avançado.
        // Regra do usuário: "se não preencher 'de quem', não aparece" — EXCETO quando
        // sabemos, pela própria operação que SEU cliente mandou (SelfLootDetector), que
        // foi você quem pegou: nesse caso mostramos mesmo sem "de quem", porque é
        // exatamente o cenário da regressão (servidor não confirma "de quem" de volta
        // pro próprio looter, e o item pego de verdade desaparecia do Loot Log).
        LootFeedRow? feedRow = null;
        bool withinSelfLootWindow;
        lock (_selfLootLock) withinSelfLootWindow = now <= _selfLootWindowUntil;
        if (isGrabbedLoot && TryParseGrabbedLoot(evt, now, out var fr, out var grabbedItemIdx, out var grabbedQty)
            && !fr.IsSilver && (fr.From.Length > 0 || withinSelfLootWindow))
        {
            // Já mostramos esse mesmo pickup direto via SelfLootDetector (ver
            // OnSelfLootDetected) — não duplica quando o servidor confirma depois.
            if (!WasRecentSelfLootDirect(grabbedItemIdx, grabbedQty))
                feedRow = fr;
        }

        // PERFORMANCE: quando o modo avançado não está à vista, não montamos a lista crua
        // (são milhares de eventos/seg — movimento, sync). Só o feed limpo importa. E usamos
        // BeginInvoke (assíncrono) pra NUNCA bloquear a thread de captura — bloquear fazia o
        // buffer do Npcap encher e DESCARTAR pacotes (perdendo fama/loot).
        if (feedRow == null && !_advancedVisible) return;

        string? summary = null;
        bool nearMark = false;
        if (_advancedVisible)
        {
            lock (_markersLock)
                nearMark = _markers.Any(m => Math.Abs((now - m).TotalSeconds) <= MarkWindow.TotalSeconds);
            if (isLootCandidate && TryDescribeLoot(evt, out var lootSummary)) summary = lootSummary;
            else
            {
                summary = string.Join("  ", evt.Parameters.Select(kv => $"[{kv.Key}]={Describe(kv.Value, isLootCandidate)}"));
                if (isLootCandidate) summary = "🎯 POSSÍVEL LOOT — " + summary;
            }
        }

        Dispatcher.BeginInvoke(() =>
        {
            if (feedRow != null)
            {
                // Saque do SEU corpo: perda na morte (ver DeathLog).
                _mortes.Registrar(feedRow.From, feedRow.Looter, feedRow.LooterGuild, feedRow.ItemIndex,
                                  feedRow.Quantity, feedRow.Valor, _mapas.MapaAtual, DateTime.UtcNow);
                // Loot SEU entra no histórico de mapas (o dos outros não).
                if (PlayerRegistry.SelfName is string eu && string.Equals(feedRow.Looter, eu, StringComparison.OrdinalIgnoreCase))
                    _mapas.Somar(loot: feedRow.Valor ?? 0, itens: 1);
                _lootFeed.Insert(0, feedRow);
                while (_lootFeed.Count > MaxLootRows) _lootFeed.RemoveAt(_lootFeed.Count - 1);
            }
            if (summary != null)   // só no modo avançado
            {
                var row = new LootEventRow
                {
                    Time = now.ToString("HH:mm:ss.fff"),
                    Timestamp = now,
                    Code = evt.EventCode,
                    Summary = summary,
                    IsNearMark = nearMark,
                };
                _lootRows.Insert(0, row);
                if (isLootCandidate || isGrabbedLoot || (nearMark && !MovementNoiseCodes.Contains(evt.EventCode)))
                    _markedRows.Insert(0, row);
                while (_lootRows.Count > MaxLootRows) _lootRows.RemoveAt(_lootRows.Count - 1);
                while (_markedRows.Count > MaxLootRows) _markedRows.RemoveAt(_markedRows.Count - 1);
            }
        });
    }

    // Diagnóstico de calibração: grava num arquivo os eventos que carregam números
    // grandes (candidatos a fama/prata — a fama total tem 13 dígitos). Assim eu acho
    // o código real de UpdateFame/UpdateMoney lendo dados reais, sem depender de print
    // no momento exato. Arquivo: events_diag.txt, na pasta de dados
    private static int _diagCount;
    private static readonly object _diagLock = new();
    // [Conditional("DEBUG")]: no build Release (produção, o que a guild vai usar), as
    // chamadas a este método são removidas pelo compilador — zero custo. Só roda no
    // build Debug, pra calibração de novos códigos de evento.
    // DEBUG (dev) OU BETA (build de teste mandado pra guild): roda em ambos. Em Release
    // final (produção), some — é removido pelo compilador, custo zero.
    [System.Diagnostics.Conditional("DEBUG")]
    [System.Diagnostics.Conditional("BETA")]
    private static void DiagLogBigEvent(PhotonEvent evt)
    {
        if (evt.EventCode < 0 || _diagCount >= 800 || DiagPrivacidade.EhChat(evt.EventCode)) return;
        bool hasBig = evt.Parameters.Values.Any(v =>
            (v is long l && Math.Abs(l) > 100000) || (v is int i && Math.Abs(i) > 100000));
        if (!hasBig) return;
        lock (_diagLock)
        {
            if (_diagCount >= 800) return;
            _diagCount++;
            try
            {
                var dir = XnomercyApp.Network.PastaDados.Raiz;
                System.IO.Directory.CreateDirectory(dir);
                var parms = string.Join(" ", evt.Parameters.OrderBy(k => k.Key)
                    .Select(kv => $"[{kv.Key}]={DiagVal(kv.Value)}"));
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "events_diag.txt"),
                    $"code={evt.EventCode} {parms}\n");
            }
            catch { }
        }
    }

    private static string DiagVal(object? v) => v switch
    {
        null => "null",
        byte[] b => $"byte[{b.Length}]",
        System.Array a => $"arr[{a.Length}]",
        string s => DiagPrivacidade.Texto(s),   // ver DiagPrivacidade: nada de chat no diagnóstico
        _ => v.ToString() ?? ""
    };

    // Diagnóstico de calibração: grava eventos que carregam TEXTO de verdade num
    // parâmetro (não número, não byte[]) — é a assinatura de "alguém/algo apareceu
    // com nome" (NewCharacter, e o que suspeito ser o NewMob real, já que o código
    // 123 que mapeamos parece ser na verdade um sync de posição/vida repetitivo, sem
    // nome nenhum — não bate com o padrão de "mob spawnou"). Pula o 29 (NewCharacter,
    // já calibrado) pra focar no que falta achar. Arquivo: named_events_diag.txt, na pasta de dados
    private static int _diagNamedCount;
    private static readonly object _diagNamedLock = new();

    /// <summary>Devolve a cota do named_events pra sessão que está começando.</summary>
    /// <remarks>
    /// O teto de 500 era por EXECUÇÃO do app, não por captura. Quem parava e recomeçava
    /// a captura (o que o app pede pra rodar o diagnóstico de rede) gravava as 500
    /// linhas na primeira e nada na segunda, sem nenhum aviso de que tinha parado.
    /// </remarks>
    private static void ReiniciarDiagNomeados()
    {
        lock (_diagNamedLock) _diagNamedCount = 0;
    }
    [System.Diagnostics.Conditional("DEBUG")]
    [System.Diagnostics.Conditional("BETA")]
    private static void DiagLogNamedEvent(PhotonEvent evt)
    {
        // Pula 29 (NewCharacter) e 30 (Move) — já calibrados e de alto volume; entupiam
        // o log e escondiam códigos raros (ex: o evento de party que ainda procuramos).
        if (evt.EventCode < 0 || evt.EventCode == GameEventCodes.NewCharacter
            || evt.EventCode == GameEventCodes.Move || _diagNamedCount >= 500
            || DiagPrivacidade.EhChat(evt.EventCode)) return;
        bool hasText = evt.Parameters.Values.Any(v => v is string s && s.Length > 1 && !s.All(c => char.IsDigit(c) || c == ',' || c == '.' || c == '-'));
        if (!hasText) return;
        lock (_diagNamedLock)
        {
            if (_diagNamedCount >= 500) return;
            _diagNamedCount++;
            try
            {
                var dir = XnomercyApp.Network.PastaDados.Raiz;
                System.IO.Directory.CreateDirectory(dir);
                var parms = string.Join(" ", evt.Parameters.OrderBy(k => k.Key)
                    .Select(kv => $"[{kv.Key}]={DiagVal(kv.Value)}"));
                // O horário entrou em 07/08. Sem ele, e como o arquivo acumula entre
                // execuções, não dava pra saber se duas linhas eram da mesma sessão
                // ou de semanas diferentes — o que tornava a contagem de nomes
                // distintos inútil pra decidir qualquer coisa sobre grupo.
                System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "named_events_diag.txt"),
                    $"[{DateTime.Now:HH:mm:ss}] code={evt.EventCode} {parms}\n");
            }
            catch { }
        }
    }
}
