$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path "$PSScriptRoot\voice" | Out-Null
Push-Location "$PSScriptRoot\voice"
function Get-TinglanAsset([string]$file,[string]$url,[string]$sha) {
    if (!(Test-Path -LiteralPath $file) -or (Get-FileHash -LiteralPath $file).Hash -ne $sha) {
        curl.exe -fSL --retry 2 -o $file $url
        if ($LASTEXITCODE -or (Get-FileHash -LiteralPath $file).Hash -ne $sha) { throw "Download or SHA-256 check failed: $file" }
    }
}
try {
    $model = "sherpa-onnx-sense-voice-zh-en-ja-ko-yue-int8-2025-09-09"
    Get-TinglanAsset sv.tar.bz2 "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/$model.tar.bz2" 7305f7905bfcf77fa0b39388a313f3da35c68d971661a65475b56fb2162c8e63
    $p = "org.k2fsa.sherpa.onnx"
    Get-TinglanAsset sherpa.zip "https://api.nuget.org/v3-flatcontainer/$p/2.0.4/$p.2.0.4.nupkg" 899D99B2D6DAC47490771872C9317238077FD2A931B2DF705D82620EE820687D
    $p += ".runtime.win-x64"
    Get-TinglanAsset native.zip "https://api.nuget.org/v3-flatcontainer/$p/2.0.4/$p.2.0.4.nupkg" 0BE6EC94FF038281433A58A7F88D28F44EFD33F6B2E7D72D2200E02DF3F7D40D
    tar.exe -xf sherpa.zip --strip-components 2 lib/net45/sherpa-onnx.dll
    if ($LASTEXITCODE) { throw "Managed library extraction failed" }
    tar.exe -xf native.zip --strip-components 3 "runtimes/win-x64/native/*.dll"
    if ($LASTEXITCODE) { throw "Native library extraction failed" }
    tar.exe -xf sv.tar.bz2 --strip-components 1 "$model/model.int8.onnx" "$model/tokens.txt"
    if ($LASTEXITCODE) { throw "Model extraction failed" }
} finally { Pop-Location }
