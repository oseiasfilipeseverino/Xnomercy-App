namespace XnomercyApp;

/// <summary>
/// Endereço do site num lugar só. Estava repetido em MainWindow.xaml.cs e em
/// Network/DiagReporter.cs — numa troca de domínio um dos dois escapa fácil, e
/// o que escapa só aparece quando alguém usa aquela tela.
///
/// O endereço antigo (nome-xnomercy-site-production.up.railway.app) continua no
/// ar de propósito: as versões já instaladas apontam pra ele. A troca vale da
/// próxima release em diante, então o antigo não deve ser removido do Railway.
/// </summary>
public static class SiteConfig
{
    public const string BaseUrl = "https://xnomercy.com";

    /// <summary>
    /// O endereço é DO SITE? Compara o domínio exato, com https.
    ///
    /// Antes era `url.StartsWith(BaseUrl)`, e "https://xnomercy.com.qualquercoisa.net"
    /// também começa com "https://xnomercy.com". O login só vale numa página do site
    /// (é com essa sessão que o app chama /api/me e envia a energia).
    /// </summary>
    public static bool EhDoSite(string? url) =>
        System.Uri.TryCreate(url, System.UriKind.Absolute, out var u)
        && u.Scheme == System.Uri.UriSchemeHttps
        && (u.Host.Equals("xnomercy.com", System.StringComparison.OrdinalIgnoreCase)
            || u.Host.Equals("www.xnomercy.com", System.StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A janela do app pode ABRIR este endereço? Só o site e o login do Discord.
    ///
    /// Até 29/10/2026 ela navegava pra qualquer lugar: um link ou redirect abria página
    /// de terceiro dentro do app, às vezes como administrador (captura sem o Npcap), com
    /// DevTools ligado. Até 21/12/2026 valia o Discord inteiro (chat, convite, arquivo de
    /// anexo); agora, só as páginas do login (SEG-22). Medido no login de verdade: o site
    /// manda pra /api/oauth2/authorize, que redireciona pra /oauth2/authorize; quem não
    /// está logado no Discord passa por /login. Captcha abre num quadro dentro da página
    /// e a verificação em duas etapas é na própria /login: nenhum dos dois passa por aqui.
    /// </summary>
    public static bool PodeAbrirNoApp(string? url)
    {
        if (EhDoSite(url)) return true;
        if (url == "about:blank") return true;
        return EhDoDiscord(url, out var u) && u.IsDefaultPort
            && LoginDoDiscord.Any(p => u.AbsolutePath == p || u.AbsolutePath.StartsWith(p + "/", System.StringComparison.Ordinal));
    }

    private static readonly string[] LoginDoDiscord = { "/login", "/oauth2", "/api/oauth2" };

    /// <summary>Uma página do discord.com, com https (o endereço vem pronto em <paramref name="u"/>).</summary>
    public static bool EhDoDiscord(string? url, out System.Uri u) =>
        System.Uri.TryCreate(url, System.UriKind.Absolute, out u!)
        && u.Scheme == System.Uri.UriSchemeHttps && u.Host == "discord.com";

    /// <summary>
    /// O convite do Discord da guild, que o site mostra na tela de login e na página "Ainda
    /// não é membro". Abre no navegador da pessoa: dentro do app ele é bloqueado, e até
    /// 22/12/2026 o clique não fazia nada.
    /// </summary>
    public static bool EhConviteDoDiscord(string? url) =>
        System.Uri.TryCreate(url, System.UriKind.Absolute, out var u)
        && u.Scheme == System.Uri.UriSchemeHttps && u.IsDefaultPort
        && (u.Host == "discord.gg" || u.Host == "discord.com" && u.AbsolutePath.StartsWith("/invite/", System.StringComparison.Ordinal));
}
