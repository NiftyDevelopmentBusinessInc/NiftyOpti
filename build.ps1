#Requires -Version 7.0
# SPDX-FileCopyrightText: 2026 Nifty Development Business Incorporation
# SPDX-License-Identifier: GPL-3.0-only
param([switch]$Test, [switch]$Stage, [switch]$Isolated, [switch]$Readme)
$ErrorActionPreference = 'Stop'
if ($Isolated -or $Readme) { $Test = $true }
if ($Readme) { $Isolated = $true }
Push-Location -LiteralPath $PSScriptRoot
try {
    $fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $compiler = Join-Path $fx 'csc.exe'
    if (-not (Test-Path -LiteralPath $compiler)) { throw 'Compilateur .NET Framework x64 absent.' }
    $null = New-Item -ItemType Directory -Force -Path '.build'
    $flags = @('/nologo','/optimize+','/platform:x64','/codepage:65001','/warnaserror+',
        "/lib:$fx\WPF",'/r:PresentationCore.dll,WindowsBase.dll,PresentationFramework.dll,System.Xaml.dll')
    & $compiler @flags '/out:.build\MakeIcon.exe' 'tools\MakeIcon.cs'
    if ($LASTEXITCODE) { throw 'Compilation de MakeIcon impossible.' }
    $hasPng = Test-Path -LiteralPath 'src\Logo.png' -PathType Leaf
    $logo = if ($hasPng) { 'src\Logo.png' } else { 'src\Logo.xaml' }
    & '.\.build\MakeIcon.exe' $logo '.build\NiftyOpti.ico'
    if ($LASTEXITCODE) { throw 'Conversion de l icone impossible.' }
    $flags += @('/win32icon:.build\NiftyOpti.ico','/win32manifest:src\NiftyOpti.manifest',
        '/resource:src\Main.xaml,Main.xaml','/resource:src\Knowledge.xml,Knowledge.xml','/resource:LICENSE,LICENSE',
        '/r:System.Xml.Linq.dll,System.Management.dll,System.Runtime.dll',
        "/lib:$env:WINDIR\System32\WinMetadata",
        '/r:Windows.Management.winmd,Windows.ApplicationModel.winmd,Windows.Foundation.winmd')
    if ($hasPng) { $flags += '/resource:.build\NiftyOpti.png,Logo.png' }
    else { $flags += '/resource:src\Logo.xaml,Logo.xaml' }
    if (Test-Path -LiteralPath 'src\illustration.png' -PathType Leaf) {
        $flags += '/resource:src\illustration.png,illustration.png'
    }
    $sources = (Get-ChildItem -LiteralPath src -Filter '*.cs').FullName
    & $compiler @flags '/target:winexe' '/out:.build\NiftyOpti.exe' @sources
    if ($LASTEXITCODE) { throw 'Compilation impossible.' }
    if ($Test) {
        & $compiler @flags '/target:exe' '/main:NiftyOpti.Tests' '/out:.build\Tests.exe' @sources 'tests\Tests.cs'
        if ($LASTEXITCODE) { throw 'Compilation des tests impossible.' }
        if ($Isolated) { & '.\.build\Tests.exe' '--isolated' }
        else { & '.\.build\Tests.exe' }
        if ($LASTEXITCODE) { throw 'Echec des tests.' }
        if ($Readme) {
            $null = New-Item -ItemType Directory -Force -Path 'docs\images'
            Copy-Item -LiteralPath '.build\NiftyOpti.png' -Destination 'docs\images\logo.png' -Force
            Copy-Item -LiteralPath '.build\Demo.png' -Destination 'docs\images\niftyopti.png' -Force
        }
    }
    if ($Stage) { Get-Item -LiteralPath '.build\NiftyOpti.exe' | Select-Object FullName, Length; return }
    Copy-Item -LiteralPath '.build\NiftyOpti.exe' -Destination '.\NiftyOpti.exe' -Force
    Get-Item -LiteralPath '.\NiftyOpti.exe' | Select-Object FullName, Length
} finally {
    Pop-Location
}
