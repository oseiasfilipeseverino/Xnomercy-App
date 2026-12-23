namespace XnomercyApp.Network;

/// <summary>
/// Onde ficam os dados do app: baús, mapas, lutas, sessões, caches, logs e o login. Um lugar
/// só desde 18/10/2026; fora da pasta do instalador desde 22/12/2026 (MudancaDosDados.cs).
///
/// No app aberto pela pessoa, quem diz qual é a pasta é o Program.Main, o único lugar com os
/// caminhos de verdade. Os testes usam o app por dentro de outro programa e não passam por
/// ele: a pasta vem da XNOMERCY_DADOS (testes\rodar.ps1) e, sem ela, dá erro. Um teste nunca
/// cai, por descuido, nos dados de quem desenvolve.
/// </summary>
public static class PastaDados
{
    private static string? _raiz;

    public static string Raiz => _raiz ??= DosTestes(Environment.GetEnvironmentVariable("XNOMERCY_DADOS"));

    public static string DosTestes(string? pedida) =>
        !string.IsNullOrWhiteSpace(pedida) ? pedida.Trim()
            : throw new InvalidOperationException("a pasta dos dados ainda não foi escolhida (Program.Main) nem pedida pelo teste (XNOMERCY_DADOS)");

    /// <summary>
    /// A pasta nova, ou a antiga se a mudança falhar nesta abertura (a próxima tenta de novo).
    /// Só o Program.Main chama, antes de qualquer outra parte do app: daqui em diante todos
    /// usam a mesma, nunca metade em cada uma.
    /// </summary>
    public static void Escolher(string antiga, string nova)
    {
        _raiz = antiga;   // falhou: é no errors.log dela que fica escrito
        if (MudancaDosDados.Levar(antiga, nova) is { } falha)
        {
            LogArquivo.Erro("Dados", $"os dados continuam na pasta antiga até a próxima abertura: {falha}");
            return;
        }
        _raiz = nova;
        if (MudancaDosDados.LevarLogin(antiga, nova) is { } preso)
            LogArquivo.Erro("Dados", $"o login ficou na pasta antiga, e o app pede para entrar de novo: {preso}");
    }
}
