using System.Security.AccessControl;
using System.Security.Principal;

namespace XnomercyApp;

/// <summary>
/// UMA cópia só do app (18/10/2026; saiu do Program.cs em 21/12/2026). O "X" esconde o
/// app na bandeja; abrir de novo pelo atalho subia uma SEGUNDA cópia: duas capturas, e
/// as duas gravando os mesmos arquivos (baús, mapas, lutas) — a última a gravar apagava
/// o que a outra tinha. A segunda só pede pra primeira aparecer e fecha. Na troca de
/// versão, a antiga ainda pode estar saindo: espera ela soltar antes de desistir.
///
/// A trava e o sinal nascem com permissão explícita. Agora a cópia aberta pode estar
/// como administrador (Elevacao.cs) e a do atalho não: com a permissão que o Windows dá
/// sozinho, a do atalho seria barrada e fecharia com erro, sem mostrar a que está aberta.
/// </summary>
public sealed class UmaCopia : IDisposable
{
    private readonly Mutex _trava;
    private readonly EventWaitHandle _sinal;

    private UmaCopia(Mutex trava, EventWaitHandle sinal) { _trava = trava; _sinal = sinal; }

    /// <summary>
    /// Entra como a única cópia, ou devolve null se outra continuar aberta depois da
    /// <paramref name="espera"/>. <paramref name="chamarAOutra"/>: pede pra outra
    /// aparecer na tela (o atalho clicado de novo); a cópia reaberta como administrador
    /// não pede, porque a outra está saindo pra dar lugar a ela.
    /// Chamar e soltar (Dispose) na mesma thread: a trava do Windows é da thread.
    /// </summary>
    public static UmaCopia? Entrar(string nome, bool chamarAOutra, TimeSpan espera)
    {
        var limite = DateTime.UtcNow + espera;
        bool chamou = !chamarAOutra;
        while (true)
        {
            var trava = AbrirTrava(nome);
            if (trava != null)
            {
                if (Pegar(trava, TimeSpan.Zero)) return new UmaCopia(trava, AbrirSinal(nome));
                if (!chamou) { chamou = true; Chamar(nome); }
                var resto = limite - DateTime.UtcNow;
                if (resto > TimeSpan.Zero && Pegar(trava, resto)) return new UmaCopia(trava, AbrirSinal(nome));
                trava.Dispose();
                return null;   // a outra cópia está aberta (e já apareceu, se foi chamada)
            }
            // Sem acesso à trava: é de uma versão antiga aberta como administrador. Não dá
            // pra chamar nem pra esperar por ela direto; olha de novo até o limite.
            if (DateTime.UtcNow >= limite) return null;
            Thread.Sleep(250);
        }
    }

    /// <summary>Roda <paramref name="mostrar"/> toda vez que o app for aberto de novo.</summary>
    public void AoPedirem(Action mostrar) =>
        new Thread(() =>
        {
            try { while (_sinal.WaitOne()) mostrar(); }
            catch (ObjectDisposedException) { /* o app está saindo */ }
        }) { IsBackground = true, Name = "uma-copia" }.Start();

    public void Dispose()
    {
        try { _trava.ReleaseMutex(); } catch (ApplicationException) { /* solta por outra thread: já era */ }
        _trava.Dispose();
        _sinal.Dispose();
    }

    private static bool Pegar(Mutex trava, TimeSpan espera)
    {
        try { return trava.WaitOne(espera); }
        catch (AbandonedMutexException) { return true; }   // a outra morreu sem soltar
    }

    private static void Chamar(string nome)
    {
        try
        {
            if (EventWaitHandleAcl.TryOpenExisting(nome + ".Mostrar", EventWaitHandleRights.Modify, out var sinal))
                using (sinal) sinal.Set();
        }
        catch { /* sem como avisar: segue esperando */ }
    }

    // Quem abre: a própria pessoa, quem é administrador e quem está nesta sessão do
    // Windows (este só espera e sinaliza). Os nomes "Local\" já não saem da sessão.
    private static readonly SecurityIdentifier Administradores = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier NestaSessao = new(WellKnownSidType.InteractiveSid, null);

    private static Mutex? AbrirTrava(string nome)
    {
        try
        {
            if (MutexAcl.TryOpenExisting(nome + ".UmaCopia", MutexRights.Synchronize | MutexRights.Modify, out var aberta))
                return aberta;
            var acesso = new MutexSecurity();
            acesso.AddAccessRule(new MutexAccessRule(Eu(), MutexRights.FullControl, AccessControlType.Allow));
            acesso.AddAccessRule(new MutexAccessRule(Administradores, MutexRights.FullControl, AccessControlType.Allow));
            acesso.AddAccessRule(new MutexAccessRule(NestaSessao, MutexRights.Synchronize | MutexRights.Modify, AccessControlType.Allow));
            return MutexAcl.Create(false, nome + ".UmaCopia", out _, acesso);
        }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static EventWaitHandle AbrirSinal(string nome)
    {
        try
        {
            if (EventWaitHandleAcl.TryOpenExisting(nome + ".Mostrar", EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify, out var aberto))
                return aberto;
            var acesso = new EventWaitHandleSecurity();
            acesso.AddAccessRule(new EventWaitHandleAccessRule(Eu(), EventWaitHandleRights.FullControl, AccessControlType.Allow));
            acesso.AddAccessRule(new EventWaitHandleAccessRule(Administradores, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            acesso.AddAccessRule(new EventWaitHandleAccessRule(NestaSessao, EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify, AccessControlType.Allow));
            return EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, nome + ".Mostrar", out _, acesso);
        }
        catch (UnauthorizedAccessException)
        {
            // O sinal é de outra cópia que não deixa mexer: o app abre igual, só não
            // aparece sozinho quando clicarem no atalho de novo.
            return new EventWaitHandle(false, EventResetMode.AutoReset);
        }
    }

    private static SecurityIdentifier Eu()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User ?? NestaSessao;
    }
}
