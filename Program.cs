using System.IO;
using Velopack;
using XnomercyApp.Network;

namespace XnomercyApp;

public static class Program
{
    /// <summary>
    /// Esta cópia foi reaberta como administrador pra capturar (Elevacao.Reabrir): a
    /// captura começa sozinha depois do login, uma vez só (MainWindow.OnLoggedIn).
    /// </summary>
    public static bool CapturarAoEntrar { get; set; }

    [System.STAThread]
    public static void Main(string[] args)
    {
        // Tem que ser a PRIMEIRA coisa que o app faz — antes de qualquer UI. É o Velopack
        // que intercepta os argumentos especiais que o instalador/updater usa (pós-instalação,
        // pós-atualização, etc) e ENCERRA o processo sozinho nesses casos.
        // Depois de atualizar, pede pro Windows reler o ícone (IconesDoWindows: na 1.1.13
        // a barra de tarefas continuou com o ícone antigo).
        //
        // As pastas de verdade só aparecem aqui, que nenhum teste chama: a "antiga" é a do
        // Velopack, que reinstalar e desinstalar apagam, e guardou os dados até a 1.1.14
        // (MudancaDosDados.cs). O Setup.exe dá 30 s a cada gancho.
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string antiga = Path.Combine(local, "XnomercyApp"), nova = Path.Combine(local, "XnomercyApp-dados");
        VelopackApp.Build()
            .OnAfterInstallFastCallback(_ => MudancaDosDados.Resgatar(antiga, nova, TimeSpan.FromSeconds(15)))
            .OnAfterUpdateFastCallback(_ => IconesDoWindows.Atualizar())
            .OnBeforeUninstallFastCallback(_ => MudancaDosDados.ApagarLogin(nova, TimeSpan.FromSeconds(10)))
            .Run();

        // O app abre SEM administrador (21/12/2026). Até a 1.1.14 ele se relançava como
        // administrador aqui, sempre. Agora só pede ao ligar a captura sem o Npcap, que é
        // quando precisa — ver Elevacao.cs.
        CapturarAoEntrar = args.Contains(Elevacao.ArgCapturar);

        // Uma cópia só, com até 15 s pra anterior terminar de sair (troca de versão, reabrir
        // como administrador). Se ela está aberta e aparece, esta fecha na hora — ver UmaCopia.cs.
        using var copia = UmaCopia.Entrar(@"Local\XnomercyApp", chamarAOutra: !CapturarAoEntrar, TimeSpan.FromSeconds(15));
        if (copia == null) return;   // a outra cópia está aberta e já apareceu

        // Com a cópia anterior já fechada, e antes de qualquer parte do app ler um arquivo.
        PastaDados.Escolher(antiga, nova);

        var app = new App();
        app.InitializeComponent();
        copia.AoPedirem(apareceu => app.Dispatcher.BeginInvoke(() =>
        {
            if (app.MainWindow is not MainWindow janela) return;   // saindo: a nova espera a vez dela
            janela.MostrarJanela();
            apareceu();
        }));
        app.Run();
        MainWindow.EsperarNavegadorSair(TimeSpan.FromSeconds(5));   // antes de dar lugar à próxima cópia
    }

    /// <summary>
    /// Monta a linha de comando pro app relançado receber os MESMOS argumentos.
    /// Era string.Join(' ', args): um argumento com espaço (caminho em
    /// "C:\Users\Fulano Silva\...") chegava partido em dois (revisão de 29/10, A-09).
    /// Regras do Windows: aspas em volta, \ antes de aspas e no fim dobrada.
    /// </summary>
    public static string JuntarArgumentos(IEnumerable<string> args) => string.Join(' ', args.Select(Citar));

    private static string Citar(string a)
    {
        if (a.Length > 0 && a.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0) return a;
        var sb = new System.Text.StringBuilder("\"");
        int barras = 0;
        foreach (char ch in a)
        {
            if (ch == '\\') { barras++; continue; }
            if (ch == '"') sb.Append('\\', barras * 2 + 1);
            else sb.Append('\\', barras);
            sb.Append(ch);
            barras = 0;
        }
        sb.Append('\\', barras * 2).Append('"');
        return sb.ToString();
    }
}
