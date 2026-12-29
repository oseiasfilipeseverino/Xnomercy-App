using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace XnomercyApp;

/// <summary>
/// "O que mudou" (18/10/2026): na primeira abertura depois de uma atualização, o app
/// mostra as novidades das versões que a pessoa ainda não viu — assim a guild não
/// depende só do anúncio no Discord. A última versão vista fica em versao_vista.txt.
///
/// AO PUBLICAR UMA VERSÃO: acrescente a entrada dela em Notas (a mais nova em cima).
/// O teste harness_novidades reprova a release se a versão do projeto não tiver nota.
/// </summary>
public static class Novidades
{
    public static readonly (string Versao, string[] Itens)[] Notas =
    {
        ("1.1.16", new[]
        {
            "Se você abria o app de novo pelo atalho e logo depois clicava em Sair, ele voltava sozinho. Agora, saiu, saiu.",
            "Ao falar com o site da guild, o app diz qual é a versão dele. Assim a liderança sabe quando ainda tem gente numa versão antiga.",
        }),
        ("1.1.15", new[]
        {
            "Os seus dados (baús, mapas, lutas e sessões) agora ficam fora da pasta de instalação. A partir desta versão, reinstalar por cima não apaga nada, e desinstalar apaga só o login.",
            "Quem ainda está na 1.1.14 ou anterior deve atualizar pelo próprio app: desinstalar ou instalar por cima pode apagar os dados.",
            "O app não pede mais administrador ao abrir. Só pede ao iniciar a captura, quando precisa (por exemplo, num PC sem o Npcap). Se você recusar, ele continua aberto e diz o que fazer.",
            "ExitLag: com o Npcap instalado, pode deixar ligado. O app mandava desligar em qualquer caso, e isso estava errado.",
            "Com o menu recolhido, um botão embaixo mostra se a captura está ligada, pausada ou parada. Um clique nele liga ou pausa.",
            "Fama, Coleta, Vendas e Mapas explicam o que fazer quando ainda não há nada para mostrar.",
            "O app abre sem travar, e a janela cabe em tela de notebook.",
            "Loot Log mais fácil de ler, e as cores do site em todas as telas. O aviso de versão nova agora é dourado.",
            "Assim que você entra, o app esquece o login do Discord. Depois de 7 dias sem abrir, ou se você clicar em Sair, ele pede esse login de novo.",
            "Quem ainda não é da guild consegue ler a página que explica como entrar.",
            "Registro de energia: o app não manda mais de novo o que o site já recebeu. Se o site recusar o envio, o motivo fica na tela até você fechar.",
            "\"Exportar sessão p/ análise\": saíram do arquivo os códigos que identificavam outros jogadores.",
        }),
        ("1.1.14", new[]
        {
            "Menu recolhido mostra os ícones das abas: dá para trocar de aba sem abrir o menu (o nome aparece ao passar o mouse).",
            "O app acompanha o \"Tamanho do texto\" do Windows (Configurações, Acessibilidade).",
            "Depois de atualizar, o app pede ao Windows para trocar o ícone antigo da barra de tarefas pelo novo.",
        }),
        ("1.1.13", new[]
        {
            "Visual novo, igual ao do site: cores, letras e fundo da identidade da guild, e a cobra no ícone e no menu.",
            "Botões não ficam mais azuis ao passar o mouse, e as barras de rolagem ficaram escuras.",
            "Medidor de Dano: os filtros foram para uma linha própria. Antes o \"Só meu grupo\" ficava fora da janela.",
        }),
        ("1.1.12", new[]
        {
            "Histórico de sessões mais seguro: se o antivírus segurar o arquivo por um instante, o histórico não some mais, e o app guarda uma cópia da versão anterior.",
            "Os arquivos de erro do app param de crescer sem limite (ficam em até 1 MB).",
        }),
        ("1.1.11", new[]
        {
            "Com ExitLag, \"Só minha guild\" deve achar a sua guild: o app jogava fora a mensagem do jogo que traz a guild enquanto procurava a porta do ExitLag.",
            "Registro de energia: se o site recusar (login vencido ou sem permissão), o app guarda o que estava na fila em vez de apagar.",
            "A aba de prata da guild não vai mais por engano pro site como se fosse energia.",
            "A janela de login só abre o site da guild e o login do Discord; links para fora não abrem dentro do app.",
        }),
        ("1.1.10", new[]
        {
            "Corrigido para quem usa ExitLag: o app contava fama, prata, loot e dano EM DOBRO (o ExitLag manda cada pacote por duas rotas e o app somava as duas cópias).",
        }),
        ("1.1.9", new[]
        {
            "Registro de energia da guild vai sozinho pro site quando alguém da gestão abre a aba de Energia no jogo, sem clicar. Site fora do ar ou sem login: o app guarda e manda depois.",
            "Pontos de facção corrigidos: o app mostrava o Favor repetido como ponto de facção.",
            "A sessão é salva também ao fechar o app (antes só no \"Parar captura\") e não aparece mais repetida no histórico.",
            "Baús, mapas, lutas e mortes protegidos: o app guarda a versão anterior e não apaga mais os dados se um arquivo não abrir.",
            "O app abre uma vez só: abrir de novo traz a janela que já estava aberta. E procura atualização de hora em hora.",
            "\"Só meu grupo\" mantém o loot de quem era do grupo na hora, e a lista se atualiza quando alguém entra.",
            "Copiar e Exportar levam o nome do seu personagem no lugar de \"Você\". O seu loot agora vai no Exportar p/ Loot Logger.",
            "Valor do loot: se a consulta de preço falhar, o app tenta de novo em 2 minutos (antes ficava horas sem valor).",
        }),
        ("1.1.8", new[]
        {
            "\"Só minha guild\" mostra qual guild o app está usando, ou avisa \"guild ainda não detectada\" (troque de mapa com a captura ligada).",
            "Com o filtro ligado, a lista se atualiza sozinha quando o app descobre a guild de alguém — antes era preciso desmarcar e marcar a caixa.",
            "\"Só meu grupo\" no Loot Log não esconde mais o seu próprio loot.",
        }),
        ("1.1.7", new[]
        {
            "Exportar CSV e Exportar p/ Loot Logger seguem os filtros da tela: com \"Só minha guild\" marcado, o arquivo sai só com a sua guild. O CSV ganhou a coluna Guild.",
            "Medidor de Dano: a sua arma aparece do lado do \"Você\" (vem direto do jogo) e a arma dos outros acompanha quando eles trocam de item.",
        }),
        ("1.1.6", new[]
        {
            "Fama corrigida para quem tem Premium: o app contava o bônus da Premium duas vezes e mostrava 50% a mais.",
            "Prata corrigida: o app somava também a prata que os outros do grupo pegavam. Agora conta só a sua.",
        }),
        ("1.1.5", new[]
        {
            "Filtro \"Só minha guild\" (Loot Log e Medidor de Dano): o app pega a sua guild direto do jogo ao entrar no mapa e não esconde mais o seu próprio loot.",
        }),
        ("1.1.4", new[]
        {
            "Usa ExitLag, VPN ou acelerador? Na janela \"Saúde\" tem o \"Diagnóstico de rede\": rode com o acelerador ligado e mande o resultado pra liderança, pra gente fazer o app funcionar junto com ele.",
        }),
        ("1.1.3", new[]
        {
            "Registro de energia da guild conferido com o jogo de verdade: só a aba de energia é enviada pro site (a de prata fica de fora).",
        }),
        ("1.1.2", new[]
        {
            "O Albion teve um patch que mudou a numeração dos eventos. O app já se ajusta sozinho e agora lembra o ajuste entre uma sessão e outra.",
            "Aviso na tela quando quase nada do jogo chega: ExitLag, VPN (TunnelBear) ou outro acelerador ligados impedem o app de ler o jogo.",
            "Fama e prata mais resistentes a patch. Mapas também pela troca de mapa.",
        }),
        ("1.1.1", new[]
        {
            "Menu mais enxuto: Pausar e Overlay lado a lado, Saúde e Exportar lado a lado (passe o mouse para ver o que cada um faz).",
        }),
        ("1.1.0", new[]
        {
            "O app não manda mais nada sozinho pro Discord. Se a liderança pedir, use \"Exportar sessão p/ análise\" no menu e mande o arquivo.",
            "Saiu o aviso de envio automático de dados.",
            "Mobs mortos: derrubar um jogador não conta mais como mob.",
            "Corrigidos com dados reais do jogo: pontos de facção, Might & Favor, grupo desfeito e abas do banco.",
        }),
        ("1.0.70", new[]
        {
            "Botão \"Exportar sessão p/ análise\" no menu: salva o formato dos eventos do jogo (sem nomes nem chat) pra liderança conferir o que o app reconhece.",
            "Esta janela: depois de cada atualização, o app mostra o que mudou.",
        }),
        ("1.0.69", new[]
        {
            "Corrigido: o app ficava preso em \"O site não respondeu\" e não entrava.",
            "Corrigido: o botão de enviar o registro de energia pro site.",
        }),
        ("1.0.68", new[]
        {
            "Medidor de Dano: \"Salvar luta\" e \"Lutas salvas\" (Reiniciar sessão também guarda a luta).",
            "Baús e Banco: o que tem em cada aba do banco que você abriu, com o valor.",
            "Loot Log: botão \"Minhas perdas\" — o que levaram do seu corpo, quem levou e quanto valia.",
            "Coleta conta pesca. Fama & Prata mostra pontos de facção e Might & Favor.",
            "Overlay e histórico de sessões com DPS e valor do loot.",
            "O app se ajusta sozinho se um patch mudar a numeração dos eventos.",
        }),
        ("1.0.67", new[]
        {
            "Valor do loot em cada item e o total no Loot Log.",
            "Mapas e Dungeons: cada mapa e cada run de dungeon com fama, prata e loot.",
            "Grupo: arma e IP de cada membro.",
            "Medidor de Dano mais preciso: DPS, dano recebido e cura efetiva.",
            "Prata real (já sem as taxas). Saúde da captura no menu.",
            "Captura sem Npcap (não funciona com ExitLag).",
        }),
    };

    private static string Arquivo => System.IO.Path.Combine(XnomercyApp.Network.PastaDados.Raiz, "versao_vista.txt");

    public static string VersaoAtual =>
        System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";

    /// <summary>Notas das versões mais novas que "vista" e no máximo a atual, da mais nova pra mais velha.</summary>
    public static List<(string Versao, string[] Itens)> Pendentes(string? vista, string atual)
    {
        Version? v = Version.TryParse(vista, out var x) ? x : null;
        var a = Version.TryParse(atual, out var y) ? y : new Version(0, 0, 0);
        return Notas.Where(n => Version.TryParse(n.Versao, out var nv) && nv <= a && (v == null || nv > v))
                    .Take(v == null ? 1 : int.MaxValue)   // sem registro (instalação nova): só a atual
                    .ToList();
    }

    /// <summary>Mostra a janela se houver novidade não vista. Grava a versão atual como vista.</summary>
    public static void MostrarSeHouver(Window dono)
    {
        string? vista = null;
        try { if (File.Exists(Arquivo)) vista = File.ReadAllText(Arquivo).Trim(); } catch { }
        string atual = VersaoAtual;
        if (vista == atual) return;
        // Versão nova aberta pela 1ª vez: reforça o aviso de ícone do gancho do Velopack.
        IconesDoWindows.Atualizar();
        var pend = Pendentes(vista, atual);
        try { Directory.CreateDirectory(Path.GetDirectoryName(Arquivo)!); File.WriteAllText(Arquivo, atual); } catch { }
        if (pend.Count == 0) return;

        var lista = new StackPanel { Margin = new Thickness(24, 20, 24, 12) };
        lista.Children.Add(new TextBlock
        {
            Text = "O que mudou", FontSize = 26, FontWeight = FontWeights.SemiBold,
            Foreground = Cores.Ouro, Margin = new Thickness(0, 0, 0, 12),
        });
        foreach (var (versao, itens) in pend)
        {
            lista.Children.Add(new TextBlock
            {
                Text = $"Versão {versao}", FontSize = 14, FontWeight = FontWeights.Bold,
                Foreground = Cores.Texto, Margin = new Thickness(0, 8, 0, 4),
            });
            foreach (var i in itens)
                lista.Children.Add(new TextBlock
                {
                    Text = "•  " + i, TextWrapping = TextWrapping.Wrap, FontSize = 13, Margin = new Thickness(6, 2, 0, 2),
                    Foreground = Cores.Texto,
                });
        }
        var ok = new Button
        {
            Content = "Entendi", Padding = new Thickness(22, 7, 22, 7), Margin = new Thickness(0, 16, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center, BorderThickness = new Thickness(0),
            Background = Cores.Ouro, Foreground = Cores.Abismo,
            FontWeight = FontWeights.Bold,
        };
        lista.Children.Add(ok);
        var janela = new Window
        {
            Title = "O que mudou no app", Width = 620, SizeToContent = SizeToContent.Height,
            MaxHeight = Math.Min(700, SystemParameters.WorkArea.Height),   // notebook com zoom: sobram uns 688
            Owner = dono, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            Background = Cores.Fundo2,
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = lista },
        };
        ok.Click += (_, _) => janela.Close();
        janela.ShowDialog();
    }
}
