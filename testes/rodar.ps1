# Roda a suite do app. Use ANTES de publicar release e depois de mexer em
# MainWindow.*.cs, no XAML ou nos codigos de evento.
#
# O PYTHONIOENCODING nao e detalhe: sem ele o Python no Windows escreve em
# cp1252 e a suite quebra no primeiro acento, parecendo falha de codigo.
$env:PYTHONIOENCODING = 'utf-8'

# Pasta de dados TEMPORARIA pros testes (ver Network/PastaDados.cs). Sem isto os
# testes que abrem a janela real liam e gravavam os baus, mapas, lutas e sessoes
# de verdade de quem roda a suite.
$env:XNOMERCY_DADOS = Join-Path ([System.IO.Path]::GetTempPath()) ("xnomercy_testes_" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $env:XNOMERCY_DADOS | Out-Null
# As de verdade: a dos dados, a de passagem dela e a antiga, que e a do instalador e guardou
# os dados ate 22/12/2026 (Network/MudancaDosDados.cs).
$deVerdade = 'XnomercyApp-dados', 'XnomercyApp-dados.vindo', 'XnomercyApp' | ForEach-Object { Join-Path $env:LOCALAPPDATA $_ }
# Os catalogos (itens, magias, mapas) baixados ficam no cache de verdade: copia pra
# nao baixar 50 MB a cada rodada. So leitura do original.
foreach ($c in 'items_cache.json', 'items_cache.json.etag', 'spells_cache.xml', 'spells_cache.xml.etag', 'world_cache.json', 'world_cache.json.etag') {
    $origem = $deVerdade[0], $deVerdade[2] | ForEach-Object { Join-Path $_ $c } | Where-Object { Test-Path $_ } | Select-Object -First 1
    if ($origem) { Copy-Item $origem $env:XNOMERCY_DADOS }
}

# As de verdade tem que sair daqui como entraram: nome, tamanho e data de cada arquivo. Em
# 22/12/2026 um teste rodou nelas e apagou o historico de sessoes. Das pastas de dentro, so se
# existem: current, packages e WebView2 mudam sozinhas (instalador e navegador do app aberto).
function Get-FotoDados {
    foreach ($p in $deVerdade) {
        "$p existe: $(Test-Path $p)"
        Get-ChildItem $p -Force -ErrorAction SilentlyContinue | ForEach-Object {
            if ($_.PSIsContainer) { "$($_.FullName)\" }
            else { "$($_.FullName)  $($_.Length) bytes  $($_.LastWriteTime.ToString('dd/MM/yyyy HH:mm:ss'))" }
        }
    }
}
$fotoAntes = Get-FotoDados
function Test-DadosIntactos {
    $mudou = Compare-Object $fotoAntes (Get-FotoDados)
    if (-not $mudou) { return $true }
    Write-Host "`n  FALHA  uma pasta de dados de verdade mudou durante os testes" -ForegroundColor Red
    foreach ($m in $mudou) { Write-Host "         $(if ($m.SideIndicator -eq '<=') { 'antes ' } else { 'depois' })  $($m.InputObject)" }
    Write-Host '         Se o app estava aberto, foi ele: feche e rode de novo. Se nao estava, um teste escapou.'
    return $false
}

$reprovou = @()   # o nome de cada um: em 22/12/2026 um reprovou uma vez so, e so havia a conta
foreach ($t in 'test_xaml', 'test_cores', 'test_codigos', 'test_grupo') {
    Write-Host "`n--- $t ---"
    python "$PSScriptRoot\$t.py"
    if ($LASTEXITCODE -ne 0) { $reprovou += $t }
}

# -- Medidor de dano: roda o tracker REAL, nao le o fonte -----------------------
# Os testes acima leem o codigo. Este executa a DLL compilada, porque o bug que
# ele trava (dano de quem ainda nao tinha nome sumindo do ranking) so aparece
# rodando - lendo o fonte ele parecia correto.
#
# no-incremental de proposito: sem ele, trocar o arquivo por uma versao antiga e
# voltar deixa a DLL velha no lugar (Copy-Item preserva a data do arquivo e o
# MSBuild conclui que nao ha nada pra recompilar). Isso ja fez este teste
# reprovar contra o codigo certo uma vez.
#
# ESTE ARQUIVO PRECISA FICAR EM ASCII PURO. O PowerShell 5.1 le .ps1 sem BOM como
# cp1252: um travessao em UTF-8 vira os bytes E2 80 94, e 0x94 em cp1252 e ASPAS.
# A string fecha no meio e o script inteiro para de parsear.
$app = Split-Path $PSScriptRoot -Parent
$saida = dotnet build "$app\XnomercyApp.csproj" -c Release --nologo -v quiet --no-incremental
if ($LASTEXITCODE -ne 0) {
    $saida   # sem isto, um PC com o SDK velho do .NET nao diz por que nao compilou
    Remove-Item -Recurse -Force $env:XNOMERCY_DADOS -ErrorAction SilentlyContinue
    Write-Host "`nO app nao compilou: nenhum harness rodou" -ForegroundColor Red
    exit 1
}

# -- Antes de todos: os dados dos testes vao para a pasta temporaria? So le. Se nao, para aqui.
Write-Host "`n--- harness_trava (nenhum teste toca nos dados de verdade) ---"
dotnet run --project "$PSScriptRoot\harness_trava\harness_trava.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) {
    Write-Host "`nParei: os testes usariam a pasta de dados errada. Nenhum outro harness rodou." -ForegroundColor Red
    Test-DadosIntactos | Out-Null
    exit 1
}

# -- Os dados moram fora da pasta do instalador, que reinstalar apaga (22/12/2026)
Write-Host "`n--- harness_dados (os dados mudam de pasta) ---"
dotnet run --project "$PSScriptRoot\harness_dados\harness_dados.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_dados' }

Write-Host "`n--- harness_dano (roda o tracker) ---"
dotnet run --project "$PSScriptRoot\harness_dano\harness_dano.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_dano' }

# -- Grupo exato (eventos de grupo do jogo, 18/10/2026): roda o PartyTracker real
Write-Host "`n--- harness_grupo (grupo exato pelos eventos do jogo) ---"
dotnet run --project "$PSScriptRoot\harness_grupo\harness_grupo.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_grupo' }

# -- Registro de energia da guild lido do jogo (18/10/2026)
Write-Host "`n--- harness_energia (registro de energia da guild) ---"
dotnet run --project "$PSScriptRoot\harness_energia\harness_energia.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_energia' }

# -- Aba Coleta (18/10/2026)
Write-Host "`n--- harness_coleta (aba Coleta) ---"
dotnet run --project "$PSScriptRoot\harness_coleta\harness_coleta.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_coleta' }

# -- Aba Vendas (cartas do mercado, 18/10/2026)
Write-Host "`n--- harness_vendas (aba Vendas) ---"
dotnet run --project "$PSScriptRoot\harness_vendas\harness_vendas.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_vendas' }

# -- Correcoes da revisao de 18/10/2026 (prata liquida, fragmentos, saude, privacidade...)
Write-Host "`n--- harness_revisao (correcoes da revisao) ---"
dotnet run --project "$PSScriptRoot\harness_revisao\harness_revisao.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_revisao' }

# -- Valor do loot (ItemValues, 18/10/2026)
Write-Host "`n--- harness_valor (valor do loot) ---"
dotnet run --project "$PSScriptRoot\harness_valor\harness_valor.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_valor' }

# -- Mapas e Dungeons (MapHistory, 18/10/2026)
Write-Host "`n--- harness_mapas (mapas e dungeons) ---"
dotnet run --project "$PSScriptRoot\harness_mapas\harness_mapas.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_mapas' }

# -- Grupo e IP (GroupGear/ItemPowerCatalog, 18/10/2026)
Write-Host "`n--- harness_ip (grupo e IP) ---"
dotnet run --project "$PSScriptRoot\harness_ip\harness_ip.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_ip' }

# -- Captura sem Npcap (raw socket, 18/10/2026)
Write-Host "`n--- harness_semnpcap (captura sem Npcap) ---"
dotnet run --project "$PSScriptRoot\harness_semnpcap\harness_semnpcap.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_semnpcap' }

# -- Administrador so quando precisa e uma copia so do app (21/12/2026)
Write-Host "`n--- harness_elevacao (administrador so quando precisa) ---"
dotnet run --project "$PSScriptRoot\harness_elevacao\harness_elevacao.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_elevacao' }

# -- O login do Discord nao fica guardado no app (21/12/2026). Navegador embutido de
# -- verdade, sem janela, com paginas falsas: nao usa a internet.
Write-Host "`n--- harness_login (o login do Discord some depois de entrar) ---"
dotnet run --project "$PSScriptRoot\harness_login\harness_login.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_login' }

# -- Os catalogos (itens, magias, mapas, IP) carregam sem segurar a janela (22/12/2026)
Write-Host "`n--- harness_catalogos (catalogos em segundo plano) ---"
dotnet run --project "$PSScriptRoot\harness_catalogos\harness_catalogos.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_catalogos' }

# -- Descoberta de porta (ExitLag): a sondagem nao pode engolir o Join (29/10/2026)
Write-Host "`n--- harness_descoberta (porta nova, Join e primeiros eventos) ---"
dotnet run --project "$PSScriptRoot\harness_descoberta\harness_descoberta.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_descoberta' }

# -- calibracao dos numeros baixos e Leave
Write-Host "`n--- harness_calibracao (calibracao dos numeros baixos e Leave) ---"
dotnet run --project "$PSScriptRoot\harness_calibracao\harness_calibracao.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_calibracao' }

# -- lutas salvas e sessoes
Write-Host "`n--- harness_lutas (lutas salvas e sessoes) ---"
dotnet run --project "$PSScriptRoot\harness_lutas\harness_lutas.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_lutas' }

# -- pesca, faccao, bau e banco, perdas
Write-Host "`n--- harness_sat4 (pesca, faccao, bau e banco, perdas) ---"
dotnet run --project "$PSScriptRoot\harness_sat4\harness_sat4.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_sat4' }

# -- sessoes gravadas (dado real)
Write-Host "`n--- harness_sessoes (sessoes gravadas (dado real)) ---"
dotnet run --project "$PSScriptRoot\harness_sessoes\harness_sessoes.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_sessoes' }

# -- o que mudou
Write-Host "`n--- harness_novidades (o que mudou) ---"
dotnet run --project "$PSScriptRoot\harness_novidades\harness_novidades.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_novidades' }

# -- janela real recebe fama e prata
Write-Host "`n--- harness_janela (janela real recebe fama e prata) ---"
dotnet run --project "$PSScriptRoot\harness_janela\harness_janela.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_janela' }

# -- o que a pessoa ve: contraste, estado da captura, tamanho da janela, listas vazias (22/12/2026)
Write-Host "`n--- harness_visual (o que a pessoa ve na janela) ---"
dotnet run --project "$PSScriptRoot\harness_visual\harness_visual.csproj" -c Release --nologo
if ($LASTEXITCODE -ne 0) { $reprovou += 'harness_visual' }

Remove-Item -Recurse -Force $env:XNOMERCY_DADOS -ErrorAction SilentlyContinue
if (Test-DadosIntactos) { Write-Host "`n  ok     as pastas de dados de verdade sairam como entraram" } else { $reprovou += 'pastas de dados de verdade' }

if ($reprovou) {
    Write-Host "`n$($reprovou.Count) teste(s) reprovaram: $($reprovou -join ', ')" -ForegroundColor Red
    exit 1
}
Write-Host "`nTudo passou" -ForegroundColor Green
