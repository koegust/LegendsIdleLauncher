param(
    [Parameter(Mandatory)][string]$Engine,
    [Parameter(Mandatory)][string]$App,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][string]$OutputFile
)
$ErrorActionPreference = 'Stop'
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$size = (Get-ChildItem -LiteralPath $App -Recurse -File | Measure-Object Length -Sum).Sum
$bytes = (Get-Item -LiteralPath $Engine).Length
$meta = Join-Path $root "obj\Pacotes\Setup-$Version.cs"
@"
[assembly:System.Reflection.AssemblyVersion("$Version.0")]
[assembly:System.Reflection.AssemblyProduct("Legends Idle Launcher")]
[assembly:System.Reflection.AssemblyTitle("Instalador do Legends Idle Launcher")]
internal static class Build {
    public const string Version = "$Version";
    public const long Space = $($size + $bytes + 64MB)L;
    public const long TempSpace = $($bytes + 16MB)L;
}
"@ | Set-Content -LiteralPath $meta -Encoding UTF8
$refs = 'WindowsBase','PresentationCore','PresentationFramework' | ForEach-Object { "/reference:$fx\WPF\$_.dll" }
& "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ /codepage:65001 "/out:$OutputFile" "/win32icon:$root\Assets\Launcher.ico" "/win32manifest:$PSScriptRoot\Setup.manifest" @refs /reference:System.Xaml.dll /reference:System.Windows.Forms.dll /reference:Microsoft.CSharp.dll "/resource:$PSScriptRoot\Window.xaml,Layout" "/resource:$root\Assets\LegendsIdleMark.png,Logo" "/resource:$root\Referencias\Runeterra\01-k7xr11.jpg,Landscape" "/resource:$Engine,Engine" $meta "$PSScriptRoot\Setup.cs"
if ($LASTEXITCODE) { throw 'Falha ao compilar o assistente.' }
Remove-Item -LiteralPath $meta
