[CmdletBinding()]
param(
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $PSScriptRoot 'artifacts'
}
$frameworkRoot = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$wpfRoot = Join-Path $frameworkRoot 'WPF'
$compiler = Join-Path $frameworkRoot 'csc.exe'

if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The .NET Framework C# compiler was not found. Install the .NET Framework 4.8 Developer Pack or build with Visual Studio.'
}

New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$outputPath = Join-Path $OutputDirectory 'FriendAgentDesktop.exe'
$sourceRoot = Join-Path $PSScriptRoot 'src\FriendAgentDesktop'

$compileArguments = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    ('/out:' + $outputPath),
    ('/reference:' + (Join-Path $wpfRoot 'PresentationCore.dll')),
    ('/reference:' + (Join-Path $wpfRoot 'PresentationFramework.dll')),
    ('/reference:' + (Join-Path $wpfRoot 'WindowsBase.dll')),
    ('/reference:' + (Join-Path $frameworkRoot 'System.Xaml.dll')),
    ('/reference:' + (Join-Path $frameworkRoot 'System.Windows.Forms.dll')),
    ('/reference:' + (Join-Path $frameworkRoot 'System.Drawing.dll')),
    ('/reference:' + (Join-Path $frameworkRoot 'System.Net.Http.dll')),
    ('/reference:' + (Join-Path $frameworkRoot 'System.Web.Extensions.dll')),
    ('/reference:' + (Join-Path $frameworkRoot 'System.Security.dll')),
    (Join-Path $sourceRoot 'Program.cs'),
    (Join-Path $sourceRoot 'AgentSupport.cs'),
    (Join-Path $sourceRoot 'CharacterPack.cs')
)

& $compiler $compileArguments
if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code: $LASTEXITCODE"
}

Get-Item -LiteralPath $outputPath | Select-Object FullName, Length, LastWriteTime
