"""As cores do app moram num lugar só: Cores.xaml, com os nomes e os valores do kit da guild.

Até 22/12/2026 cada tela escrevia a cor direto (#86efac, #fde047, White): 33 cores em 329
lugares, várias fora do kit. O compilador não acusa nem cor solta nem nome de recurso errado
no XAML, então este teste confere que:

  1. nenhuma tela escreve cor direto, nem em código (#C8963E), nem por nome (White);
  2. o Cores.xaml é igual ao kit (Identidade Visual XnoMercy, DESIGN.md);
  3. todo recurso usado no XAML e toda cor do Cores.cs existem. Dentro de um modelo de lista
     ou de botão, o nome errado só quebraria com aquela tela aberta.

Uso:  python test_cores.py
"""
import pathlib
import re
import sys

BASE = pathlib.Path(__file__).parent.parent          # a pasta do projeto

KIT = {
    'Abismo': '#0A0707', 'Escudo': '#8E0E10', 'Cobra': '#D7261E', 'Ouro': '#C8963E',
    'Creme': '#E6D3AE', 'Grafite': '#2A2523',
    'Fundo2': '#191513', 'Fundo3': '#241F1B', 'Fundo4': '#2F2A23',
    'Borda': '#322C25', 'BordaForte': '#3A342C', 'CampoBorda': '#767676',
    'Texto': '#D9C7A4', 'Texto2': '#A09279', 'OuroClaro': '#D2A961',
    'VermelhoTexto': '#E77D78', 'VermelhoFundo': '#B01F19', 'VermelhoEscuro': '#8C1914',
    'Sucesso': '#49AA19', 'SucessoTexto': '#4ADE80',
}

falhas = []


def checar(cond, label):
    if not cond:
        falhas.append(label)


def soltas(texto, xaml):
    """As cores escritas direto num arquivo. Transparent não é cor: é a falta dela."""
    hexa = r'#[0-9A-Fa-f]{6}(?:[0-9A-Fa-f]{2})?\b'
    if xaml:
        texto = re.sub(r'<!--.*?-->', '', texto, flags=re.S)
        pintura = r'[\w.]*(?:Foreground|Background|Brush|Stroke|Fill|Color)'
        achado = (re.findall(hexa, texto)
                  + re.findall(rf'\b{pintura}="([A-Za-z]+)"', texto)
                  + re.findall(rf'Property="{pintura}"\s+Value="([A-Za-z]+)"', texto))
    else:
        texto = re.sub(r'^\s*//.*$', '', texto, flags=re.M)
        achado = (re.findall(rf'"({hexa})', texto)
                  + re.findall(r'\b(?:Brushes|Colors)\.(\w+)', texto)
                  + re.findall(r'\bColor\.From\w+|\b(?:Brush|Color)Converter\b', texto))
    return [c for c in achado if c not in ('Transparent', 'True', 'False')]   # LastChildFill="True"


arquivos = [f for f in sorted([*BASE.rglob('*.xaml'), *BASE.rglob('*.cs')])
            if not {'obj', 'bin', 'testes'} & set(f.relative_to(BASE).parts)]
textos = {f.name: f.read_text(encoding='utf-8-sig') for f in arquivos}

# 1. Cor solta.
for nome, texto in textos.items():
    if nome != 'Cores.xaml':
        achado = soltas(texto, nome.endswith('.xaml'))
        checar(not achado, f'{nome}: {len(achado)} cor(es) escrita(s) direto, ex.: {sorted(set(achado))[:6]}')

# 2. O Cores.xaml e o kit.
cores = textos.get('Cores.xaml', '')
valor = dict(re.findall(r'<Color x:Key="(\w+)">(#\w+)</Color>', cores))
pinceis = {n: valor.get(v.removeprefix('{StaticResource ').rstrip('}'), v)
           for n, v in re.findall(r'<SolidColorBrush x:Key="(\w+)" Color="([^"]+)"', cores)}
checar({n: c for n, c in pinceis.items() if n in KIT} == KIT,
       f'Cores.xaml diferente do kit: {sorted(n for n in KIT if pinceis.get(n) != KIT[n])}')
fora = sorted(c for c in {*pinceis.values(), *valor.values()} if c not in KIT.values())
checar(not fora, f'Cores.xaml tem cor que não é do kit: {fora}')

# 3. Nome usado e que não existe.
chaves = {n: set(re.findall(r'x:Key="(\w+)"', t)) for n, t in textos.items() if n.endswith('.xaml')}
for nome, daqui in chaves.items():
    usados = set(re.findall(r'\{StaticResource (\w+)\}', textos[nome]))
    faltam = usados - daqui - chaves.get('App.xaml', set()) - chaves.get('Cores.xaml', set())
    checar(not faltam, f'{nome} usa recurso que não existe: {sorted(faltam)}')
no_codigo = set(re.findall(r'static Brush (\w+) =>', textos.get('Cores.cs', '')))
checar(no_codigo and no_codigo <= pinceis.keys(), f'Cores.cs com nome que não está no Cores.xaml: {sorted(no_codigo - pinceis.keys())}')

# 4. O detector só vale se acusa de verdade.
for certo, xaml, exemplo in (
    (1, True, '<TextBlock Foreground="#86efac"/>'), (1, True, '<Setter Property="Foreground" Value="White"/>'),
    (1, True, '<Path Stroke="Black"/>'), (0, True, '<Border Background="Transparent" BorderBrush="{StaticResource Ouro}"/>'),
    (1, False, 'Foreground = B("#86efac"),'), (1, False, 'Background = Brushes.Black,'),
    (0, False, 'Background = Brushes.Transparent, Foreground = Cores.Ouro,'), (0, False, '    // era "#86efac"'),
):
    checar(len(soltas(exemplo, xaml)) == certo, f'o detector errou em: {exemplo}')

print(f'   {len(arquivos)} arquivos | {len(pinceis)} cores no Cores.xaml | {len(no_codigo)} usadas no código')

if falhas:
    print(f'\nFALHOU: {len(falhas)}\n')
    for f in falhas:
        print(f'  - {f}')
    sys.exit(1)
print('\nOK: as cores do app são as do kit')
