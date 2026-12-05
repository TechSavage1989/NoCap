# Helpers for the Windows workflow jobs. They run the same on GitHub's hosted
# runners and on the self-hosted SERVER2025 runner, which runs as a plain
# service account: nothing here needs admin rights, Chocolatey, PowerShell 7,
# the GitHub CLI or the Azure CLI. Dot-source it:  . scripts/ci/tools.ps1

$ErrorActionPreference = 'Stop'

# Inno Setup's compiler. Uses an installed copy, else installs Inno Setup for
# this account only (no admin) into the runner's tool cache, after checking the
# download is signed by its publisher (Pyrsys B.V., the Inno Setup maintainers).
function Get-Iscc {
    $known = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
               "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe")
    $cache = Join-Path $env:RUNNER_TOOL_CACHE 'innosetup6'
    foreach ($p in $known + (Join-Path $cache 'ISCC.exe')) { if ($p -and (Test-Path $p)) { return $p } }
    $setup = Join-Path $env:RUNNER_TEMP 'innosetup.exe'
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    # the download page names the current release; fall back to the stable download link
    $urls = @()
    try {
        $page = (Invoke-WebRequest 'https://jrsoftware.org/isdl.php' -UseBasicParsing).Content
        $urls += [regex]::Matches($page, 'https://[^"''\s]*innosetup-6[0-9.]*\.exe') | ForEach-Object { $_.Value } | Select-Object -Unique
        $urls += [regex]::Matches($page, 'href="(?:https://jrsoftware\.org)?/?(download\.php/is[^"]*\.exe[^"]*)"') | ForEach-Object { 'https://jrsoftware.org/' + ($_.Groups[1].Value -replace '&amp;', '&') }
    } catch { Write-Host "Inno Setup download page unavailable: $($_.Exception.Message)" }
    $urls += 'https://jrsoftware.org/download.php/is.exe'
    $got = $false
    foreach ($u in $urls) {
        try { Write-Host "Downloading Inno Setup from $u"; Invoke-WebRequest $u -OutFile $setup -UseBasicParsing; $got = $true; break }
        catch { Write-Host "  failed: $($_.Exception.Message)" }
    }
    if (-not $got) { throw "Couldn't download Inno Setup" }
    $sig = Get-AuthenticodeSignature $setup
    Write-Host "Inno Setup download signed by: $($sig.SignerCertificate.Subject) ($($sig.Status))"
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch 'Pyrsys B.V.|Jordan Russell|Martijn Laan') { throw "Inno Setup download isn't signed by its author: $($sig.Status) $($sig.SignerCertificate.Subject)" }
    $p = Start-Process $setup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/CURRENTUSER', "/DIR=`"$cache`"" -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "Inno Setup install failed ($($p.ExitCode))" }
    $iscc = Join-Path $cache 'ISCC.exe'
    if (-not (Test-Path $iscc)) { throw "ISCC.exe not found after installing Inno Setup" }
    return $iscc
}

# The Azure Artifact Signing client, installed for this job only.
function Get-SignTool {
    $dir = Join-Path $env:RUNNER_TEMP 'sign-tool'
    $exe = Join-Path $dir 'sign.exe'
    if (-not (Test-Path $exe)) {
        dotnet tool install sign --tool-path $dir --version $env:SIGN_TOOL_VERSION | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "couldn't install the signing client" }
    }
    return $exe
}

# Signs one file. Where the Azure CLI is signed in (azure/login on GitHub's
# runners) the signing client uses that. Otherwise it signs in with the job's
# GitHub OIDC token (workload identity federation, the same federated credential
# azure/login uses), fetched fresh for each file because the token is
# short-lived. No password is stored anywhere.
function Invoke-Sign([string]$file) {
    $sign = Get-SignTool
    $extra = @()
    if ($env:NOCAP_AZ_LOGGED_IN -eq 'true') {
        & $sign code trusted-signing $file `
            --trusted-signing-endpoint $env:SIGN_ENDPOINT `
            --trusted-signing-account $env:SIGN_ACCOUNT `
            --trusted-signing-certificate-profile $env:SIGN_PROFILE
        if ($LASTEXITCODE -ne 0) { throw "signing $file failed" }
        return
    }
    if ((& $sign code trusted-signing --help 2>&1 | Out-String) -match 'azure-credential-type') { $extra = @('--azure-credential-type', 'workload-identity') }
    if (-not $env:ACTIONS_ID_TOKEN_REQUEST_URL) { throw "No OIDC token available; the job needs permissions: id-token: write" }
    $uri = $env:ACTIONS_ID_TOKEN_REQUEST_URL + '&audience=api://AzureADTokenExchange'
    $token = (Invoke-RestMethod $uri -Headers @{ Authorization = "bearer $env:ACTIONS_ID_TOKEN_REQUEST_TOKEN" } -UseBasicParsing).value
    $tokenFile = Join-Path $env:RUNNER_TEMP 'azure-federated-token'
    [IO.File]::WriteAllText($tokenFile, $token)
    $env:AZURE_FEDERATED_TOKEN_FILE = $tokenFile
    try {
        & $sign code trusted-signing $file `
            --trusted-signing-endpoint $env:SIGN_ENDPOINT `
            --trusted-signing-account $env:SIGN_ACCOUNT `
            --trusted-signing-certificate-profile $env:SIGN_PROFILE @extra
        if ($LASTEXITCODE -ne 0) { throw "signing $file failed" }
    }
    finally { Remove-Item $tokenFile -ErrorAction SilentlyContinue }
}
