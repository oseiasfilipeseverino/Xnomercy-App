using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace XnomercyApp;

/// <summary>
/// A janela nasce inteira dentro da tela (22/12/2026). Ela abre com 1280x800, mas num notebook
/// Full HD com o zoom do Windows em 150% sobram uns 1280x688 acima da barra de tarefas, e com
/// 125% o Windows ainda abre a janela deslocada para baixo: o pé dela ficava para fora.
/// Quem tem espaço não percebe nada. Só encolhe o que passa e puxa para dentro.
///
/// Pergunta ao Windows pelo monitor onde a janela abriu, e não pelo principal
/// (SystemParameters.WorkArea): com dois monitores, os tamanhos podem ser diferentes.
/// </summary>
public static class JanelaNaTela
{
    /// <summary>Área livre (sem a barra de tarefas) do monitor onde a janela está, em pixels. Trocável no teste.</summary>
    public static Func<IntPtr, Rect> AreaUtil = AreaDoMonitor;

    /// <summary>Onde a janela tem que ficar para caber inteira na área.</summary>
    public static Rect Encaixar(Rect janela, Rect area)
    {
        double largura = Math.Min(janela.Width, area.Width), altura = Math.Min(janela.Height, area.Height);
        return new Rect(Math.Clamp(janela.X, area.X, area.Right - largura),
                        Math.Clamp(janela.Y, area.Y, area.Bottom - altura), largura, altura);
    }

    /// <summary>Ajusta a janela depois de criada e antes de aparecer. Chamar no construtor.</summary>
    public static void Caber(Window janela) => janela.SourceInitialized += (_, _) =>
    {
        var hwnd = new WindowInteropHelper(janela).Handle;
        var area = AreaUtil(hwnd);
        if (area.IsEmpty || !GetWindowRect(hwnd, out var r)) return;
        // O tamanho mínimo também não pode passar da tela (zoom de 200%), senão ele ganha do ajuste.
        double zoom = HwndSource.FromHwnd(hwnd)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        janela.MinWidth = Math.Min(janela.MinWidth, area.Width / zoom);
        janela.MinHeight = Math.Min(janela.MinHeight, area.Height / zoom);
        var onde = Encaixar(r.ParaRect(), area);
        if (onde != r.ParaRect())
            SetWindowPos(hwnd, IntPtr.Zero, (int)onde.X, (int)onde.Y, (int)onde.Width, (int)onde.Height, SemMudarOrdem | SemAtivar);
    };

    private static Rect AreaDoMonitor(IntPtr hwnd)
    {
        var info = new InfoDoMonitor { Tamanho = Marshal.SizeOf<InfoDoMonitor>() };
        return GetMonitorInfo(MonitorFromWindow(hwnd, MaisProximo), ref info) ? info.Util.ParaRect() : Rect.Empty;
    }

    private const uint MaisProximo = 2, SemMudarOrdem = 0x4, SemAtivar = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct Lados
    {
        public int Esquerda, Topo, Direita, Pe;
        public readonly Rect ParaRect() => new(new Point(Esquerda, Topo), new Point(Direita, Pe));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct InfoDoMonitor { public int Tamanho; public Lados Tela, Util; public uint Marcas; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint opcao);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref InfoDoMonitor info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Lados r);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr depois, int x, int y, int l, int a, uint opcoes);
}
