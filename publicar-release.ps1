# Gera e publica uma release do XnomercyApp.
#
#   .\publicar-release.ps1 1.0.52
#   .\publicar-release.ps1 1.0.52 -SoGerar     # monta o pacote e NAO publica
#   .\publicar-release.ps1 1.0.52 -SemTestes   # pula a suite (so em emergencia)
#
# Desde 18/10/2026 a suite (testes\rodar.ps1) roda ANTES de compilar e a release
# para se algum teste reprovar. Antes ela dependia de alguem lembrar de rodar: uma
# release vai direto pra todo mundo pelo auto-update, e teste que nao roda nao
# protege nada.
#
# A checagem de tamanho no meio existe por um motivo: sem --self-contained o
# dotnet gera um build que depende do .NET instalado na maquina. Ele compila,
# empacota e sobe sem erro nenhum — e o pacote sai com ~3 MB em vez de ~77 MB.
# Quem atualizasse ficaria com um app que nao abre. Por isso o script para
# sozinho se a pasta publicada vier pequena demais.

param(
    [Parameter(Mandatory = $true)][string]$Versao,
    [switch]$SoGerar,
    [switch]$SemTestes
)

$ErrorActionPreference = 'Stop'

# Acha o projeto esteja o script dentro dele ou na pasta de cima. O script
# morava fora do repositorio, o que o deixava sem versionamento nenhum — junto
# com o motivo do --self-contained explicado la em cima, que custou uma release
# quebrada pra descobrir. Agora mora dentro, e esta deteccao existe pra quem ja
# tem o caminho antigo na memoria continuar rodando igual.
$proj = if (Test-Path (Join-Path $PSScriptRoot 'XnomercyApp.csproj')) { $PSScriptRoot }
        else { Join-Path $PSScriptRoot 'XnomercyApp' }
if (-not (Test-Path (Join-Path $proj 'XnomercyApp.csproj'))) {
    throw "nao achei XnomercyApp.csproj a partir de $PSScriptRoot"
}
$pub  = Join-Path $proj 'publish'
$rel  = Join-Path $proj 'Releases'
$repo = 'https://github.com/oseiasfilipeseverino/Xnomercy-App'
$vpk  = Join-Path $env:USERPROFILE '.dotnet\tools\vpk.exe'

# O que tem que estar instalado, conferido junto e antes de tudo, pra dizer de uma vez o que
# falta. SDK: o app e .NET 10, e o 8 nem compila. vpk: a mesma versao do Velopack que vai
# dentro do app, porque um monta o pacote e o outro o le no PC da guild.
$falta = @()
$sdk = "$(if (Get-Command dotnet -ErrorAction SilentlyContinue) { dotnet --version })"
if ($sdk -notmatch '^\d\d\.') {   # 10 ou mais novo: o 8 e o 9 tem um digito so
    $falta += "  SDK do .NET 10 (neste PC: $(if ($sdk) { $sdk } else { 'nenhum' }))",
              '     Baixe dotnet-sdk-10.0.405-win-x64.exe, ou um 10 mais novo: https://dotnet.microsoft.com/download/dotnet/10.0',
              '     Instale e abra outra janela do PowerShell.'
}
$velopack = ([xml](Get-Content (Join-Path $proj 'XnomercyApp.csproj') -Raw -Encoding UTF8)).SelectSingleNode("//PackageReference[@Include='Velopack']").Version
$doVpk = "$(if (Test-Path $vpk) { (Get-Item $vpk).VersionInfo.ProductVersion -replace '\+.*' })"
if ($doVpk -ne $velopack) {
    $falta += "  vpk $velopack, a mesma versao do Velopack do app (neste PC: $(if ($doVpk) { $doVpk } else { 'nenhum' }))",
              "     Rode: dotnet tool update -g vpk --version $velopack --allow-downgrade"
}
if ($falta) {
    # Sem throw: ele repete a mensagem com as linhas cortadas, e aqui ha comando pra copiar.
    Write-Host "`nParei antes de comecar. Falta instalar, nesta ordem:" -ForegroundColor Red
    $falta | ForEach-Object { Write-Host $_ }
    exit 1
}

# A janela "O que mudou" (Novidades.cs) precisa da nota desta versao — sem ela a
# guild atualiza e nao fica sabendo de nada.
if (-not (Select-String -Path (Join-Path $proj 'Novidades.cs') -SimpleMatch "(`"$Versao`"" -Quiet)) {
    throw "Novidades.cs nao tem a nota da versao $Versao. Acrescente antes de publicar."
}

if (-not $SemTestes) {
    Write-Host "`n=== 0/4  Testes (testes\rodar.ps1) ===" -ForegroundColor Cyan
    # Em outro processo: o rodar.ps1 termina com exit, e aqui so interessa o codigo.
    powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $proj 'testes\rodar.ps1')
    if ($LASTEXITCODE -ne 0) { throw 'testes reprovaram - release NAO publicada' }
} else {
    Write-Host "`n*** testes PULADOS (-SemTestes) ***" -ForegroundColor Yellow
}

Write-Host "`n=== 1/4  Compilando $Versao (self-contained) ===" -ForegroundColor Cyan
if (Test-Path $pub) { Remove-Item $pub -Recurse -Force }
dotnet publish "$proj\XnomercyApp.csproj" -c Release -r win-x64 --self-contained true `
    -p:Version=$Versao -o $pub
if ($LASTEXITCODE -ne 0) { throw 'falhou no dotnet publish' }

Write-Host "`n=== 2/4  Conferindo o build ===" -ForegroundColor Cyan
$mb = [math]::Round(((Get-ChildItem $pub -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), 1)
Write-Host "  pasta publicada: $mb MB"
if ($mb -lt 50) {
    throw "build de $mb MB — veio SEM o runtime embutido. Um pacote assim instala e nao abre. Abortado."
}
$exe = Join-Path $pub 'XnomercyApp.exe'
if (-not (Test-Path $exe)) { throw "XnomercyApp.exe nao foi gerado em $pub" }
Write-Host "  ok: runtime embutido e exe no lugar" -ForegroundColor Green

Write-Host "`n=== 3/4  Empacotando com Velopack ===" -ForegroundColor Cyan
# --runtime: sem ele o vpk poe o Update.exe de 32 bits num app que so existe em 64.
& $vpk pack --packId XnomercyApp --packVersion $Versao --packDir $pub `
    --mainExe XnomercyApp.exe --runtime win-x64 --outputDir $rel
if ($LASTEXITCODE -ne 0) { throw 'falhou no vpk pack' }

$full = Join-Path $rel "XnomercyApp-$Versao-full.nupkg"
$fullMb = [math]::Round(((Get-Item $full).Length / 1MB), 1)
Write-Host "  pacote completo: $fullMb MB"
if ($fullMb -lt 50) { throw "pacote de $fullMb MB — pequeno demais. Nao publique." }
Write-Host "  ok: tamanho compativel com o .NET 10 embutido (~77 MB)" -ForegroundColor Green

if ($SoGerar) {
    Write-Host "`nPacote pronto em $rel (nao publicado, -SoGerar)." -ForegroundColor Yellow
    # O Setup.exe por cima de um app instalado troca a pasta dele INTEIRA. Desde a 1.1.15
    # os dados moram em outra (%LocalAppData%\XnomercyApp-dados) e nao sao tocados. Quem
    # esta na 1.1.14 ou anterior ainda os tem na pasta que e trocada: o app novo os traz
    # durante a instalacao (Network\MudancaDosDados.cs), sem o login e com prazo.
    Write-Host "Teste o Setup.exe antes de publicar, de preferencia num PC SEM o app. Por cima da 1.1.14 ou anterior, copie antes a pasta de dados: ela e trocada, e o app tem uma chance so de salvar os dados." -ForegroundColor Yellow
    exit 0
}

Write-Host "`n=== 4/4  Publicando no GitHub ===" -ForegroundColor Cyan
$token = (gh auth token).Trim()
if (-not $token) { throw 'gh sem token. Rode: gh auth login' }
& $vpk upload github --repoUrl $repo --token $token --publish `
    --releaseName $Versao --tag $Versao --outputDir $rel
if ($LASTEXITCODE -ne 0) { throw 'falhou no vpk upload' }

Write-Host "`nPublicado: $repo/releases/tag/$Versao" -ForegroundColor Green
Write-Host "Quem tem o app instalado ve o aviso de atualizacao na proxima abertura."
