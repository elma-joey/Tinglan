param([string]$OutputDir = $PSScriptRoot)
$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    $net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $refs = @("WindowsBase","PresentationCore","PresentationFramework","System.Speech") |
        ForEach-Object { "/reference:$net\WPF\$_.dll" }
    if (!(Test-Path .\voice\model.int8.onnx)) { ./setup-voice.ps1 }
    New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
    Copy-Item -LiteralPath .\voice\sherpa-onnx.dll,.\voice\sherpa-onnx-c-api.dll,.\voice\onnxruntime.dll -Destination $OutputDir -Force
    & "$net\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize "/out:$OutputDir\Tinglan.exe" /resource:Main.xaml,Main.xaml /resource:Float.xaml,Float.xaml /reference:System.Xaml.dll /reference:System.Windows.Forms.dll /reference:voice\sherpa-onnx.dll $refs App.cs Desktop.cs Codex.cs Voice.cs Dialogue.cs Jarvis.cs Halo.cs Interface.cs
    if ($LASTEXITCODE) { throw "Build failed" }
    Write-Output "Built $OutputDir\Tinglan.exe"
} finally { Pop-Location }
