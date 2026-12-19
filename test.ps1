$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    . ./desktop-runtime.ps1
    node desktop/fixture.cjs --test
    if ($LASTEXITCODE) { throw "Desktop tests failed" }
    node -e 'const {selectModels}=require("./LingyuServer.cjs"), assert=require("node:assert/strict");const image=model=>({model,inputModalities:["image"]});const sol=image("gpt-6.2-sol"), terra=image("gpt-6.1-terra");assert.equal(selectModels([sol,terra]).best.id,terra.model);assert.equal(selectModels([{...terra,hidden:true},sol]).best.id,sol.model);assert.throws(()=>selectModels([{...terra,inputModalities:["text"]}]));console.log("PASS Terra preference and catalog fallback")'
    if ($LASTEXITCODE) { throw "Model selection failed" }
    $net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $refs = @("WindowsBase","PresentationCore","PresentationFramework","System.Speech","UIAutomationClient","UIAutomationTypes") |
        ForEach-Object { "/reference:$net\WPF\$_.dll" }
    New-Item -ItemType Directory -Path .\checks -Force | Out-Null
    & "$net\csc.exe" /nologo /codepage:65001 /out:checks\TestCli.exe /reference:System.Web.Extensions.dll TestCli.cs
    if ($LASTEXITCODE) { throw "CLI fixture compile failed" }
    & "$net\csc.exe" /nologo /main:Smoke /define:SMOKE /codepage:65001 /platform:x64 /out:Smoke.exe /resource:Main.xaml,Main.xaml /resource:Float.xaml,Float.xaml /reference:System.Xaml.dll /reference:System.Windows.Forms.dll /reference:sherpa-onnx.dll $refs $winmd /reference:System.Runtime.dll /reference:System.Runtime.WindowsRuntime.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll App.cs ChatBridge.cs ScreenView.cs ScreenText.cs LiveDesktop.cs LiveCommand.cs VisualTask.cs Desktop.cs Codex.cs Smoke.cs Voice.cs Dialogue.cs Jarvis.cs Halo.cs Interface.cs FastSpeech.cs Microphone.cs
    if ($LASTEXITCODE) { throw "Test compile failed" }
    Set-Location checks
    ..\Smoke.exe
    if ($LASTEXITCODE) { throw "Test failed" }
} finally { Pop-Location }
