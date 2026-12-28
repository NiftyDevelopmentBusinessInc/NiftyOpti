#Requires -Version 7.0
# SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
# SPDX-License-Identifier: GPL-3.0-only
# Create a source archive from the reviewed Git index without committing or contacting a remote.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$project = Split-Path -Parent $PSScriptRoot
Push-Location -LiteralPath $project
try {
    # Relative paths work with Git for Windows and MSYS2, which format drive paths differently.
    $inside = git rev-parse --is-inside-work-tree
    if ($LASTEXITCODE -or $inside -ne 'true' -or (git rev-parse --show-prefix)) {
        throw 'Exécute cet outil depuis le dépôt Git de NiftyOpti.'
    }
    $tree = git write-tree
    if ($LASTEXITCODE) { throw 'Index Git illisible.' }
    git diff --quiet $tree --
    if ($LASTEXITCODE) { throw "Des fichiers suivis diffèrent de l’index. Vérifie les changements avant l’export." }
    $files = @(git -c core.quotepath=false ls-tree -r --name-only $tree)
    if ($LASTEXITCODE) { throw 'Liste des sources indisponible.' }
    $required = @('LICENSE', 'README.md', 'README.en.md', 'CONTRIBUTING.md', 'SECURITY.md', 'CHANGELOG.md',
        'build.ps1', 'src/App.cs', 'src/Knowledge.xml', 'src/Main.xaml', 'src/Logo.xaml', 'src/NiftyOpti.manifest',
        'tests/Tests.cs', 'tools/MakeIcon.cs', 'tools/Prepare-Release.ps1', 'tools/Export-Source.ps1',
        'tools/download.template.html', '.gitignore', '.gitattributes', '.github/workflows/windows.yml',
        'docs/images/logo.png', 'docs/images/niftyopti.png')
    foreach ($file in $required) {
        if ($file -cnotin $files) { throw "Fichier absent de l’index Git — $file" }
    }
    foreach ($dir in 'src','tests','tools','docs','.github') {
        foreach ($file in Get-ChildItem -LiteralPath $dir -File -Recurse -Force) {
            $name = [IO.Path]::GetRelativePath($project,$file.FullName).Replace('\','/')
            if ($name -cnotin $files -and ($dir -eq 'src' -or $name -match '\.(ps1|cs|xaml|xml|md|yml|html)$')) {
                throw "Fichier à examiner avant publication — $name"
            }
        }
    }
    foreach ($path in $files) {
        $allowed = $path -cin $required -or $path -cmatch '^src/[A-Za-z0-9_-]+\.cs$' -or
            $path -cmatch '^src/(Logo|illustration)\.png$' -or
            $path -cmatch '^docs/[A-Za-z0-9_-]+\.md$' -or $path -cmatch '^\.github/ISSUE_TEMPLATE/[A-Za-z0-9_-]+\.yml$' -or
            $path -ceq '.github/PULL_REQUEST_TEMPLATE.md'
        if (!$allowed -or ((Get-Item -Force -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Fichier inattendu dans l’index Git — $path"
        }
        if ($path -notmatch '\.md$') { continue }
        $markdown = Get-Content -LiteralPath $path -Raw -Encoding utf8
        foreach ($match in [regex]::Matches($markdown, '\]\(([^)]+)\)|<img\b[^>]*\bsrc="([^"]+)"')) {
            $link = ($match.Groups[1].Value + $match.Groups[2].Value).Split('#')[0]
            if (!$link -or $link.StartsWith('https://')) { continue }
            $target = [IO.Path]::GetFullPath($link, [IO.Path]::GetDirectoryName((Join-Path $project $path)))
            $name = [IO.Path]::GetRelativePath($project,$target).Replace('\','/')
            if ($name -cnotin $files) { throw "Lien local absent des sources — $path vers $link" }
        }
    }

    $manifest = [xml](Get-Content -LiteralPath 'src/NiftyOpti.manifest' -Raw)
    $version = ([version]$manifest.assembly.assemblyIdentity.version).ToString(3)
    $name = "NiftyOpti-$version"
    $null = New-Item -ItemType Directory -Force -Path 'dist'
    $relative = "dist/$name-sources.zip"
    $output = Join-Path $project $relative
    git archive --format=zip "--prefix=$name/" "--output=$relative" $tree
    if ($LASTEXITCODE) { throw 'Échec de la création du ZIP.' }
    $zip = [IO.Compression.ZipFile]::OpenRead($output)
    try {
        $names = @($zip.Entries | Where-Object Name | ForEach-Object { $_.FullName.Substring($name.Length+1) })
        if (Compare-Object -ReferenceObject $files -DifferenceObject $names -CaseSensitive) {
            throw "Contenu de l’archive différent de l’index Git."
        }
    } finally { $zip.Dispose() }
    Write-Host "Archive vérifiée — $($files.Count) fichiers, version $version"
    Get-Item -LiteralPath $output
} finally {
    Pop-Location
}
