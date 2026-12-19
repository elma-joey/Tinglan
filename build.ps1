param([string]$OutputDir = $PSScriptRoot)
$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    . ./desktop-runtime.ps1
    $net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $refs = @("WindowsBase","PresentationCore","PresentationFramework","System.Speech","UIAutomationClient","UIAutomationTypes") |
        ForEach-Object { "/reference:$net\WPF\$_.dll" }
    if (!(Test-Path .\voice\model.int8.onnx)) { ./setup-voice.ps1 }
    New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
    Copy-Item -LiteralPath .\voice\sherpa-onnx.dll,.\voice\sherpa-onnx-c-api.dll,.\voice\onnxruntime.dll -Destination $OutputDir -Force
    & "$net\csc.exe" /nologo /target:winexe /platform:x64 /codepage:65001 /optimize "/out:$OutputDir\Tinglan.exe" /resource:Main.xaml,Main.xaml /resource:Float.xaml,Float.xaml /reference:System.Xaml.dll /reference:System.Windows.Forms.dll /reference:voice\sherpa-onnx.dll $refs $winmd /reference:System.Runtime.dll /reference:System.Runtime.WindowsRuntime.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll App.cs ChatBridge.cs ScreenView.cs ScreenText.cs LiveDesktop.cs LiveCommand.cs VisualTask.cs Desktop.cs Codex.cs Voice.cs Dialogue.cs Jarvis.cs Halo.cs Interface.cs FastSpeech.cs Microphone.cs
    if ($LASTEXITCODE) { throw "Build failed" }
    if ((Resolve-Path $OutputDir).Path -ne $PSScriptRoot) {
        foreach ($name in $desktopFiles) {
            $target = Join-Path $OutputDir $name
            New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
            Copy-Item -LiteralPath $name -Destination $target -Force
        }
        Copy-Item -LiteralPath .\LingyuServer.cjs -Destination $OutputDir -Force
        New-Item -ItemType Directory -Path (Join-Path $OutputDir 'licenses') -Force | Out-Null
        Copy-Item -LiteralPath .\licenses\Lingyu-MIT.txt,.\licenses\Opensky-MIT.txt -Destination (Join-Path $OutputDir 'licenses') -Force
    }
    Write-Output "Built $OutputDir\Tinglan.exe"
} finally { Pop-Location }
