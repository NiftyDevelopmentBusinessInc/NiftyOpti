#Requires -Version 7.0
# SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
# SPDX-License-Identifier: GPL-3.0-only
[CmdletBinding(DefaultParameterSetName='Preview')]
param(
    [Parameter(ParameterSetName='Preview')][switch]$CheckOnly,
    [Parameter(Mandatory,ParameterSetName='Azure')][string]$Dlib,
    [Parameter(Mandatory,ParameterSetName='Azure')][string]$Metadata,
    [Parameter(Mandatory,ParameterSetName='Local')][ValidatePattern('^[0-9A-Fa-f]{40}$')][string]$Thumbprint,
    [Parameter(Mandatory,ParameterSetName='Local')][ValidatePattern('^https?://')][string]$TimestampUrl,
    [ValidatePattern('^https://github\.com/[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+/?$')]
    [string]$SourceUrl = 'https://github.com/NiftyDevelopmentBusinessInc/NiftyOpti',
    [string]$Previous
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$project = Split-Path -Parent $PSScriptRoot
$preview = $PSCmdlet.ParameterSetName -eq 'Preview'
$kit = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
$tool = Get-ChildItem -Path "$kit\*\x64\signtool.exe" -File |
    Where-Object { $_.Directory.Parent.Name -match '^10\.0\.\d+\.\d+$' } |
    Sort-Object { [Version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
if (!$tool) { throw 'SignTool x64 absent. Installer le SDK Windows.' }
Write-Host "SignTool  $($tool.FullName)"
if ($PSCmdlet.ParameterSetName -eq 'Azure') {
    $Dlib = (Resolve-Path -LiteralPath $Dlib).Path
    $Metadata = (Resolve-Path -LiteralPath $Metadata).Path
    $config = Get-Content -LiteralPath $Metadata -Raw | ConvertFrom-Json
    if ($config.Endpoint -notmatch '^https://[a-z0-9]+\.codesigning\.azure\.net/?$' -or
        !$config.CertificateProfileName -or !$config.CodeSigningAccountName) { throw 'Configuration Azure incorrecte.' }
}
if ($Previous) { $Previous = (Resolve-Path -LiteralPath $Previous).Path }
Push-Location -LiteralPath $project
try {
    & '.\build.ps1' -Test -Stage
    $app = Get-Item -LiteralPath '.build\NiftyOpti.exe'
    $info = $app.VersionInfo
    if ($info.ProductName -ne 'NiftyOpti' -or $info.CompanyName -ne 'Nifty Development Business Incorporation') {
        throw 'Identité du produit incorrecte.'
    }
    $version = ([version]$info.FileVersion).ToString(3)
    if ($info.FileVersion -ne "$version.0") { throw 'La version de fichier attendue est X.Y.Z.0.' }
    $filename = "NiftyOpti-$version.exe"
    $sourcesName = "NiftyOpti-$version-sources.zip"
    $folder = Join-Path $project "dist\$version\niftyopti"
    if (!$preview -and (Test-Path -LiteralPath $folder)) { throw "Version $version déjà préparée. Vérifier dist avant de continuer." }
    if ($Previous) {
        $last = Get-AuthenticodeSignature -LiteralPath $Previous
        if ($last.Status -ne 'Valid' -or ([version](Get-Item -LiteralPath $Previous).VersionInfo.FileVersion) -ge [version]$info.FileVersion) {
            throw 'La version précédente doit être signée et plus ancienne.'
        }
    }
    if (!$preview) {
        $sources = & '.\tools\Export-Source.ps1'
        if ($sources.Name -ne $sourcesName) { throw 'Version des sources incorrecte.' }
        $signArgs = @('sign','/v','/fd','SHA256')
        if ($PSCmdlet.ParameterSetName -eq 'Azure') {
            $signArgs += @('/tr','http://timestamp.acs.microsoft.com','/td','SHA256','/dlib',$Dlib,'/dmdf',$Metadata)
        } else {
            $signArgs += @('/tr',$TimestampUrl,'/td','SHA256','/sha1',$Thumbprint)
        }
        & $tool.FullName @signArgs $app.FullName
        if ($LASTEXITCODE) { throw "Échec de la signature ou de l’horodatage." }
        & $tool.FullName verify /pa /all /v /tw $app.FullName
        if ($LASTEXITCODE) { throw 'Signature ou horodatage non vérifié.' }
        $signature = Get-AuthenticodeSignature -LiteralPath $app.FullName
        if ($signature.Status -ne 'Valid' -or !$signature.TimeStamperCertificate) { throw 'Signature horodatée requise.' }
        if ($Previous -and [Convert]::ToBase64String($last.SignerCertificate.SubjectName.RawData) -cne
            [Convert]::ToBase64String($signature.SignerCertificate.SubjectName.RawData)) { throw 'Le sujet du signataire a changé.' }
        $signer = $signature.SignerCertificate.GetNameInfo('SimpleName',$false)
    } else { $signer = 'Aperçu local · version non signée' }
    $digest = (Get-FileHash -LiteralPath $app.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $html = Get-Content -LiteralPath 'tools\download.template.html' -Raw -Encoding utf8
    $logo = [Convert]::ToBase64String([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath '.build\NiftyOpti.png').Path))
    $source = if ($SourceUrl) { '<a href="' + $SourceUrl + '">Code source sur GitHub ↗</a>' } else { '' }
    $sourcesLink = if ($preview) { 'Archive des sources disponible avec la version signée' }
                   else { '<a download href="windows/' + $sourcesName + '">Code source et licence de cette version (ZIP)</a>' }
    $download = if ($preview) { '<span class="cta">Aperçu · téléchargement désactivé</span>' }
                else { '<a class="cta" download href="windows/' + $filename + '">Télécharger NiftyOpti pour Windows</a>' }
    $html = $html.Replace('{{VERSION}}',$version).Replace('{{BUTTON}}',$download).Replace('{{HASH}}',$digest).
        Replace('{{SIGNER}}',[Net.WebUtility]::HtmlEncode($signer)).Replace('{{SOURCE}}',$source).Replace('{{LOGO}}',$logo).
        Replace('{{SOURCEZIP}}',$sourcesLink)
    if ($html.Contains('{{')) { throw 'Page de téléchargement incomplète.' }
    if ($preview) {
        Set-Content -LiteralPath '.build\apercu-site.html' -Value $html -Encoding utf8NoBOM
        Write-Host 'Aperçu créé dans .build\apercu-site.html. Aucun fichier signé ou publié.'
        return
    }
    $windows = New-Item -Path (Join-Path $folder 'windows') -ItemType Directory
    $copy = Join-Path $windows.FullName $filename
    Copy-Item -LiteralPath $app.FullName -Destination $copy
    Copy-Item -LiteralPath $sources.FullName -Destination (Join-Path $windows.FullName $sourcesName)
    if ((Get-FileHash -LiteralPath $copy).Hash -ne $digest) { throw 'Copie incohérente.' }
    Set-Content -LiteralPath (Join-Path $folder 'index.html') -Value $html -Encoding utf8NoBOM
    Set-Content -LiteralPath (Join-Path $windows.FullName 'stable.txt') -Value @($version,$digest) -Encoding ascii
    Write-Host "Dossier local prêt  $folder"
    Write-Host "Vérifier le signataire avant diffusion  $signer"
    Write-Host 'Aucun envoi effectué. Publier stable.txt en dernier.'
} finally { Pop-Location }
