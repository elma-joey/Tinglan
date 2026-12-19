$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $refs = @("WindowsBase","PresentationCore","PresentationFramework","System.Speech") |
        ForEach-Object { "/reference:$net\WPF\$_.dll" }
    New-Item -ItemType Directory -Path .\checks -Force | Out-Null
    & "$net\csc.exe" /nologo /codepage:65001 /out:checks\TestCli.exe TestCli.cs
    if ($LASTEXITCODE) { throw "CLI fixture compile failed" }
    & "$net\csc.exe" /nologo /main:Smoke /define:SMOKE /codepage:65001 /platform:x64 /out:Smoke.exe /resource:Main.xaml,Main.xaml /resource:Float.xaml,Float.xaml /reference:System.Xaml.dll /reference:System.Windows.Forms.dll /reference:sherpa-onnx.dll $refs App.cs Desktop.cs Codex.cs Smoke.cs Voice.cs Dialogue.cs Jarvis.cs Halo.cs Interface.cs
    if ($LASTEXITCODE) { throw "Test compile failed" }
    Set-Location checks
    ..\Smoke.exe
    if ($LASTEXITCODE) { throw "Test failed" }
} finally { Pop-Location }
