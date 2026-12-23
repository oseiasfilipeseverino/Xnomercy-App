using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace XnomercyApp;

/// <summary>As cores do Cores.xaml para as telas montadas no código. Nome errado não compila.</summary>
internal static class Cores
{
    public static Brush Abismo => Ler();
    public static Brush Fundo2 => Ler();
    public static Brush Fundo3 => Ler();
    public static Brush Fundo4 => Ler();
    public static Brush Creme => Ler();
    public static Brush Texto => Ler();
    public static Brush Texto2 => Ler();
    public static Brush Ouro => Ler();
    public static Brush OuroClaro => Ler();
    public static Brush OuroFundo => Ler();
    public static Brush VermelhoTexto => Ler();
    public static Brush Sucesso => Ler();
    public static Brush SucessoTexto => Ler();

    private static Brush Ler([CallerMemberName] string nome = "") => (Brush)Application.Current.FindResource(nome);
}
