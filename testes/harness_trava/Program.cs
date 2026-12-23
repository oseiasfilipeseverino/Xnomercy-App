using System.Diagnostics;
using System.IO;
using XnomercyApp.Network;

// Nunca estrague de propósito o trecho que escolhe a pasta para "ver o teste falhar": aqui se
// lê o valor que o app devolve. A trava (TravaDados.cs) já passou quando chega nesta linha.
if (args.Length == 2)
{
    // Este mesmo programa, chamado lá embaixo: uma pasta inventada faz o papel da de verdade.
    string pasta = args[0], sessoes = Path.Combine(pasta, "sessions.json");
    TravaDados.Vigiar(new[] { pasta });
    if (args[1] == "gravar") File.AppendAllText(sessoes, " ");
    if (args[1] == "criar") Directory.CreateDirectory(pasta);
    if (args[1] == "apagar") { File.Delete(sessoes); Environment.Exit(0); }   // é assim que o harness_visual termina
    return 0;
}

int falhas = 0;
void Checar(bool cond, string rotulo) { if (!cond) falhas++; Console.WriteLine($"  {(cond ? "ok   " : "FALHA")}  {rotulo}"); }

Checar(TravaDados.Pasta == Path.GetFullPath(Environment.GetEnvironmentVariable("XNOMERCY_DADOS")!), $"os testes usam a pasta da XNOMERCY_DADOS ({TravaDados.Pasta})");
Checar(PastaDados.DosTestes(@" D:\outra ") == @"D:\outra", "a pasta pedida vale para quem usa o app por dentro de um teste");
string semPedir;
try { semPedir = PastaDados.DosTestes(null); } catch (InvalidOperationException) { semPedir = "erro"; }
Checar(semPedir == "erro", $"sem pedir, da' erro em vez de cair nos dados de verdade ({semPedir})");

// A conferência do fim, com iscas: só reprova se o teste mexeu, e reprova mesmo que ele devolva 0.
string iscas = Path.Combine(Path.GetTempPath(), "xnomercy_isca_" + Guid.NewGuid().ToString("N"));
foreach (var (mexida, existe, esperado) in new[] { ("nada", true, 0), ("gravar", true, 1), ("apagar", true, 1), ("criar", false, 1) })
{
    string isca = Path.Combine(iscas, mexida);
    if (existe) { Directory.CreateDirectory(isca); File.WriteAllText(Path.Combine(isca, "sessions.json"), "[]"); }
    using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, new[] { isca, mexida }) { RedirectStandardOutput = true })!;
    string disse = p.StandardOutput.ReadToEnd();
    p.WaitForExit();
    Checar(p.ExitCode == esperado && disse.Contains("FALHA") == (esperado == 1), $"teste que mexe ({mexida}) numa pasta vigiada termina com {esperado} ({p.ExitCode})");
}
Directory.Delete(iscas, true);

Console.WriteLine(falhas == 0 ? "\nOK: nenhum teste toca nos dados de verdade" : $"\nFALHOU: {falhas}");
return falhas == 0 ? 0 : 1;
