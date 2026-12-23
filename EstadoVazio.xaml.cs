using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace XnomercyApp;

/// <summary>
/// O que uma aba mostra enquanto não tem nada: o que vai aparecer ali e o botão que falta
/// apertar. Antes Vendas, Coleta e Fama ficavam só com zeros, e Mapas com uma linha apagada.
/// Quem avisa se a captura está parada, ligada ou pausada é o UpdateCaptureIndicator
/// (MainWindow.Captura.cs).
/// </summary>
public partial class EstadoVazio : UserControl
{
    public EstadoVazio() => InitializeComponent();

    /// <summary>Clicou no botão: liga a captura, ou continua a pausada.</summary>
    public event RoutedEventHandler? IniciarClick;
    /// <summary>Clicou em "A captura está ligada e nada aparece?".</summary>
    public event RoutedEventHandler? AjudaClick;

    public Geometry Icone { get => Desenho.Data; set => Desenho.Data = value; }
    public string Titulo { get => TxtTitulo.Text; set => TxtTitulo.Text = value; }
    /// <summary>A frase com a captura parada: o que ligar e o que fazer no jogo.</summary>
    public string Parada { get; set; } = "";
    /// <summary>A frase com a captura ligada, esperando o primeiro dado.</summary>
    public string Ligada { get; set; } = "";

    public void Mostrar(bool ligada, bool pausada)
    {
        TxtFrase.Text = pausada ? "A captura está pausada: nada é contado até você continuar." : ligada ? Ligada : Parada;
        BtnIniciar.Content = pausada ? "CONTINUAR CAPTURA" : "INICIAR CAPTURA";
        // Com a captura ligada não há o que apertar: o mesmo clique só pausaria.
        BtnIniciar.Visibility = ligada && !pausada ? Visibility.Collapsed : Visibility.Visible;
    }

    private void BtnIniciar_Click(object sender, RoutedEventArgs e) => IniciarClick?.Invoke(this, e);
    private void BtnAjuda_Click(object sender, RoutedEventArgs e) => AjudaClick?.Invoke(this, e);
}
