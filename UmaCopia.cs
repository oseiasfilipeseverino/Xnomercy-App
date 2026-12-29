using System.Security.AccessControl;
using System.Security.Principal;

namespace XnomercyApp;

/// <summary>
/// UMA cópia só do app (18/10/2026; saiu do Program.cs em 21/12/2026). O "X" esconde o
/// app na bandeja; abrir de novo pelo atalho subia uma SEGUNDA cópia: duas capturas, e
/// as duas gravando os mesmos arquivos (baús, mapas, lutas) — a última a gravar apagava
/// o que a outra tinha. A segunda só pede pra primeira aparecer e, quando ela responde
/// que apareceu, fecha. Sem resposta, a primeira pode estar saindo (troca de versão, ou
/// "Sair" agora mesmo): espera ela soltar a trava antes de desistir.
///
/// A trava e os sinais nascem com permissão explícita. Agora a cópia aberta pode estar
/// como administrador (Elevacao.cs) e a do atalho não: com a permissão que o Windows dá
/// sozinho, a do atalho seria barrada e fecharia com erro, sem mostrar a que está aberta.
/// </summary>
public sealed class UmaCopia : IDisposable
{
    private readonly Mutex _trava;
    private readonly EventWaitHandle _pedido;     // outra cópia abriu: apareça
    private readonly EventWaitHandle _resposta;   // apareci (vale pra todas as que pediram)

    private UmaCopia(Mutex trava, string nome)
    {
        _trava = trava;
        _pedido = AbrirSinal(nome + Pedido, EventResetMode.AutoReset);
        _resposta = AbrirSinal(nome + Resposta, EventResetMode.ManualReset);
    }

    private const string Pedido = ".Mostrar", Resposta = ".Mostrei";

    /// <summary>
    /// Entra como a única cópia, ou devolve null: na hora, se a outra respondeu que
    /// apareceu; depois da <paramref name="espera"/>, se ela não respondeu nem saiu.
    /// <paramref name="chamarAOutra"/>: pede pra outra aparecer na tela (o atalho clicado
    /// de novo); a cópia reaberta como administrador não pede, porque a outra está saindo
    /// pra dar lugar a ela.
    /// Chamar e soltar (Dispose) na mesma thread: a trava do Windows é da thread.
    /// </summary>
    public static UmaCopia? Entrar(string nome, bool chamarAOutra, TimeSpan espera)
    {
        var limite = DateTime.UtcNow + espera;
        while (true)
        {
            var trava = AbrirTrava(nome);
            if (trava != null)
            {
                if (Pegar(trava, TimeSpan.Zero)) return new UmaCopia(trava, nome);
                using var apareceu = chamarAOutra ? Chamar(nome) : null;
                var resto = limite - DateTime.UtcNow;
                if (resto > TimeSpan.Zero && Pegar(trava, resto, apareceu)) return new UmaCopia(trava, nome);
                trava.Dispose();
                return null;   // a outra cópia está aberta (e já apareceu, se foi chamada)
            }
            // Sem acesso à trava: é de uma versão antiga aberta como administrador. Não dá
            // pra chamar nem pra esperar por ela direto; olha de novo até o limite.
            if (DateTime.UtcNow >= limite) return null;
            Thread.Sleep(250);
        }
    }

    /// <summary>
    /// Roda <paramref name="mostrar"/> toda vez que o app for aberto de novo. Ele recebe o
    /// que chamar DEPOIS que a janela apareceu: é a resposta que faz a outra cópia desistir.
    /// </summary>
    public void AoPedirem(Action<Action> mostrar) =>
        new Thread(() =>
        {
            try { while (_pedido.WaitOne()) mostrar(() => _resposta.Set()); }
            catch (ObjectDisposedException) { /* o app está saindo */ }
        }) { IsBackground = true, Name = "uma-copia" }.Start();

    public void Dispose()
    {
        try { _trava.ReleaseMutex(); } catch (ApplicationException) { /* solta por outra thread: já era */ }
        _trava.Dispose();
        _pedido.Dispose();
        _resposta.Dispose();
    }

    /// <summary>Espera a trava, ou até a outra cópia responder (<paramref name="desistir"/>).</summary>
    private static bool Pegar(Mutex trava, TimeSpan espera, WaitHandle? desistir = null)
    {
        try { return WaitHandle.WaitAny(desistir == null ? new WaitHandle[] { trava } : new[] { trava, desistir }, espera) == 0; }
        catch (AbandonedMutexException) { return true; }   // a outra morreu sem soltar
    }

    /// <summary>Pede pra outra aparecer. Devolve a resposta dela (null: até a 1.1.15 não havia).</summary>
    private static EventWaitHandle? Chamar(string nome)
    {
        const EventWaitHandleRights Usar = EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify;
        EventWaitHandle? resposta = null;
        try
        {
            if (EventWaitHandleAcl.TryOpenExisting(nome + Resposta, Usar, out resposta)) resposta.Reset();   // a de um clique anterior não vale
            if (EventWaitHandleAcl.TryOpenExisting(nome + Pedido, Usar, out var pedido))
                using (pedido) pedido.Set();
        }
        catch { /* sem como avisar: segue esperando */ }
        return resposta;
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

    private static EventWaitHandle AbrirSinal(string nome, EventResetMode modo)
    {
        try
        {
            if (EventWaitHandleAcl.TryOpenExisting(nome, EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify, out var aberto))
                return aberto;
            var acesso = new EventWaitHandleSecurity();
            acesso.AddAccessRule(new EventWaitHandleAccessRule(Eu(), EventWaitHandleRights.FullControl, AccessControlType.Allow));
            acesso.AddAccessRule(new EventWaitHandleAccessRule(Administradores, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            acesso.AddAccessRule(new EventWaitHandleAccessRule(NestaSessao, EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify, AccessControlType.Allow));
            return EventWaitHandleAcl.Create(false, modo, nome, out _, acesso);
        }
        catch (UnauthorizedAccessException)
        {
            // O sinal é de outra cópia que não deixa mexer: o app abre igual, só não
            // aparece sozinho quando clicarem no atalho de novo.
            return new EventWaitHandle(false, modo);
        }
    }

    private static SecurityIdentifier Eu()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User ?? NestaSessao;
    }
}
