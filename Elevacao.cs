using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using XnomercyApp.Network;

namespace XnomercyApp;

/// <summary>
/// Administrador só na hora em que precisa (SEG-09 e UX-6, 21/12/2026).
///
/// Até a 1.1.14 o app inteiro abria como administrador, toda vez. O exe fica em
/// %LocalAppData%, onde qualquer programa da pessoa escreve: um programa SEM
/// administrador podia trocar o exe e ganhar administrador no próximo "Sim". E quem
/// clicava em "Não" via o app não abrir, sem explicação.
///
/// Só o modo sem Npcap precisa disso (o Windows só libera o raw socket pra
/// administrador — ver PacketCaptureService.StartSemNpcap). Com o Npcap, qualquer
/// usuário captura; e quando ele foi instalado só pra administradores, é o próprio
/// Npcap que pede a permissão. Agora o app abre comum e só pede ao ligar a captura.
/// </summary>
public static class Elevacao
{
    /// <summary>Aberto: a cópia nova está subindo. Recusado: a pessoa clicou em "Não".</summary>
    public enum Resultado { Aberto, Recusado, Falhou }

    /// <summary>Vai pra cópia reaberta como administrador: ela liga a captura sozinha depois do login.</summary>
    public const string ArgCapturar = "--capturar";

    private const int CanceladoPelaPessoa = 1223;   // ERROR_CANCELLED: "Não" no pedido do Windows

    public static bool EhAdministrador()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>Abre outra cópia do app como administrador, já com o pedido de capturar.
    /// <paramref name="abrir"/> existe pro teste não mostrar o pedido do Windows.</summary>
    public static Resultado Reabrir(Action<ProcessStartInfo>? abrir = null)
    {
        try
        {
            string exe = Environment.ProcessPath ?? throw new InvalidOperationException("caminho do app desconhecido");
            var pedido = new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = Program.JuntarArgumentos(new[] { ArgCapturar }),
            };
            if (abrir != null) abrir(pedido);
            else Process.Start(pedido)?.Dispose();
            return Resultado.Aberto;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == CanceladoPelaPessoa)
        {
            return Resultado.Recusado;
        }
        catch (Exception ex)
        {
            // Só o tipo e o número: a mensagem do Windows traz a pasta da pessoa, e o
            // errors.log vai pra liderança quando ela aperta "Enviar erro".
            string qual = ex is Win32Exception w ? $"erro {w.NativeErrorCode} do Windows" : ex.GetType().Name;
            LogArquivo.Erro("Elevacao", $"não reabriu como administrador: {qual}");
            return Resultado.Falhou;
        }
    }
}
