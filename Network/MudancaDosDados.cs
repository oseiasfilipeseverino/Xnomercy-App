using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace XnomercyApp.Network;

/// <summary>
/// Leva os dados da pessoa para uma pasta só deles, XnomercyApp-dados (22/12/2026).
///
/// Até a 1.1.14 eles ficavam na pasta em que o Velopack instala o app, e reinstalar ou
/// desinstalar apaga essa pasta inteira: baús, mapas, lutas e sessões iam junto.
///
/// Uma regra só: a pasta nova existe = a mudança já foi feita. Por isso ela nunca aparece
/// pela metade: a cópia é montada numa pasta de passagem (".vindo") e só no fim ganha o nome.
/// Se um arquivo estiver preso ou o PC desligar no meio, o app segue na antiga e a próxima
/// abertura recomeça. Os arquivos antigos ficam onde estavam, como cópia de segurança; só o
/// login sai de lá.
///
/// As pastas chegam por parâmetro: as de verdade só aparecem no Program.Main.
/// </summary>
public static class MudancaDosDados
{
    /// <summary>A pasta do login (perfil do navegador embutido), dentro da de dados.</summary>
    public const string Login = "WebView2";

    // Vai tudo, menos o que o Velopack põe na pasta (isto e os .exe) e o login (LevarLogin).
    // Ao contrário, com a lista do que vai, um arquivo novo do app ficaria para trás.
    private static readonly string[] NaoVai = { "current", "packages", ".portable", Login };

    /// <summary>Copia tudo para a pasta nova, se ela ainda não existe. Devolve null, ou o que deu errado.</summary>
    public static string? Levar(string antiga, string nova, CancellationToken parar = default)
    {
        if (Directory.Exists(nova)) return null;
        string vindo = nova + ".vindo", onde = "pasta de passagem";
        try
        {
            if (Directory.Exists(vindo)) Directory.Delete(vindo, true);   // sobra de uma cópia interrompida
            Directory.CreateDirectory(vindo);
            if (Directory.Exists(antiga))
                foreach (var item in new DirectoryInfo(antiga).EnumerateFileSystemInfos().Where(VaiJunto))
                {
                    onde = item.Name;
                    Copiar(item, vindo, parar);
                }
            onde = "nome da pasta nova";
            Insistir(TimeSpan.FromSeconds(2), () => { parar.ThrowIfCancellationRequested(); Directory.Move(vindo, nova); });
            return null;
        }
        catch (Exception ex)
        {
            try { Directory.Delete(vindo, true); } catch { /* presa também: a próxima cópia apaga antes de começar */ }
            return $"{ex.GetType().Name} em {onde}";   // sem a mensagem do Windows, que traz o caminho da pessoa
        }
    }

    /// <summary>
    /// Tira o login da pasta antiga. É movido, não copiado: o da 1.1.14 ainda tem a chave da
    /// conta do Discord. Quem segura é o navegador da versão anterior, que leva um instante
    /// para sair. Se não soltar, a pessoa entra de novo, e a próxima abertura tira o antigo de
    /// lá: leva, se ainda não há outro, ou apaga.
    /// </summary>
    public static string? LevarLogin(string antiga, string nova)
    {
        string de = Path.Combine(antiga, Login), para = Path.Combine(nova, Login);
        if (!Directory.Exists(de)) return null;
        try
        {
            Insistir(TimeSpan.FromSeconds(3), () => { if (Directory.Exists(para)) Directory.Delete(de, true); else Directory.Move(de, para); });
            return null;
        }
        catch (Exception ex) { return ex.GetType().Name; }
    }

    /// <summary>
    /// Setup.exe rodado por cima da 1.1.14 ou anterior: o instalador muda o nome da pasta antiga
    /// para XnomercyApp.(16 letras e números), instala a nova, chama o app aqui e só depois apaga
    /// a que mudou de nome. É a última chance de trazer os dados. O login não vem.
    /// O instalador espera 30 s e avisa a pessoa se der erro: aqui há prazo próprio, e nada sai
    /// como erro.
    /// </summary>
    public static void Resgatar(string antiga, string nova, TimeSpan prazo)
    {
        if (Directory.Exists(nova)) return;
        var parar = new CancellationTokenSource();
        // Em outra thread porque abrir um arquivo pode não dar erro nem voltar (backup, nuvem).
        var copia = new Thread(() =>
        {
            try { if (DeixadaPeloInstalador(antiga) is { } deixada) Levar(deixada, nova, parar.Token); }
            catch { /* sem como avisar: o app abre sem os dados, como antes */ }
        }) { IsBackground = true, Name = "resgate" };
        copia.Start();
        if (copia.Join(prazo)) return;
        parar.Cancel();
        copia.Join(TimeSpan.FromSeconds(2));   // tempo de apagar a pasta de passagem
    }

    /// <summary>Desinstalar: os dados ficam para uma próxima vez, a conta não.</summary>
    public static void ApagarLogin(string nova, TimeSpan prazo)
    {
        string login = Path.Combine(nova, Login);
        try { Insistir(prazo, () => { if (Directory.Exists(login)) Directory.Delete(login, true); }); }
        catch { /* ainda preso: não segura a desinstalação */ }
    }

    // A pasta que o instalador acabou de renomear. Pode haver outras, de vezes passadas: vale a
    // que tem os dados mais novos.
    private static string? DeixadaPeloInstalador(string antiga)
    {
        var nome = new Regex("^" + Regex.Escape(Path.GetFileName(antiga)) + @"\.[A-Za-z0-9]{16}\z");
        return new DirectoryInfo(Path.GetDirectoryName(antiga)!).EnumerateDirectories()
            .Where(d => nome.IsMatch(d.Name))
            .Select(d => (d.FullName, Dados: d.EnumerateFiles().Where(VaiJunto).Select(f => f.LastWriteTimeUtc).DefaultIfEmpty().Max()))
            .Where(x => x.Dados != default)
            .OrderByDescending(x => x.Dados)
            .Select(x => x.FullName).FirstOrDefault();
    }

    private static bool VaiJunto(FileSystemInfo item) =>
        !NaoVai.Contains(item.Name, StringComparer.OrdinalIgnoreCase) && !item.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

    private static void Copiar(FileSystemInfo item, string pasta, CancellationToken parar)
    {
        string destino = Path.Combine(pasta, item.Name);
        if (item is DirectoryInfo dir)
        {
            if (dir.LinkTarget != null) return;   // atalho para outra pasta: o conteúdo não está aqui
            Directory.CreateDirectory(destino);
            foreach (var dentro in dir.EnumerateFileSystemInfos()) Copiar(dentro, destino, parar);
            return;
        }
        // FileShare.Read: com outro programa gravando no arquivo, a cópia sairia misturada.
        using var de = new FileStream(item.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0);
        using var para = new FileStream(destino, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0);
        var bloco = new byte[1 << 20];
        for (int n; (n = de.Read(bloco)) > 0; para.Write(bloco, 0, n)) parar.ThrowIfCancellationRequested();
        File.SetLastWriteTimeUtc(para.SafeFileHandle, File.GetLastWriteTimeUtc(de.SafeFileHandle));
        para.Flush(flushToDisk: true);   // no disco de verdade antes de a pasta ganhar o nome: o PC pode desligar
    }

    /// <summary>Tenta até dar certo ou o tempo acabar, e aí levanta o último erro.</summary>
    private static void Insistir(TimeSpan limite, Action acao)
    {
        for (var relogio = Stopwatch.StartNew(); ; Thread.Sleep(100))
            try { acao(); return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && relogio.Elapsed < limite) { }
    }
}
