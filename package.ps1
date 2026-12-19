$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $output = Join-Path $PSScriptRoot 'dist\v0.5.0'
    $app = Join-Path $output 'app'
    ./build.ps1 -OutputDir $app
    . ./desktop-runtime.ps1
    $files = [ordered]@{}
    foreach ($name in $desktopFiles) { $files[$name] = Join-Path $app $name }
    foreach ($name in 'Tinglan.exe','sherpa-onnx.dll','sherpa-onnx-c-api.dll','onnxruntime.dll') {
        $files[$name] = Join-Path $app $name
    }
    foreach ($name in 'LingyuServer.cjs','licenses/Lingyu-MIT.txt','licenses/Opensky-MIT.txt',
             'voice/model.int8.onnx','voice/tokens.txt','README.md','THIRD-PARTY.md','docs/jarvis.png','docs/mini.png',
             'licenses/FunASR-MODEL-LICENSE.txt','licenses/ONNX-Runtime.txt',
             'licenses/ONNX-Runtime-ThirdPartyNotices.txt','licenses/sherpa-onnx.txt') {
        $files[$name] = Join-Path $PSScriptRoot $name
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = Join-Path $output ('bundle-'+[guid]::NewGuid().ToString('N')+'.zip')
    $zip = [IO.Compression.ZipFile]::Open($archive,'Create')
    try {
        $index = foreach ($name in $files.Keys) {
            $path = $files[$name]
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$path,$name,'Optimal') | Out-Null
            (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash + ' ' + $name
        }
        $manifest = Join-Path $output 'files.txt'
        $index | Set-Content -Encoding Ascii -LiteralPath $manifest
    } finally { $zip.Dispose() }
    $exe = 'Tinglan-win-x64.exe'
    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    & $compiler /nologo /target:winexe /platform:x64 /codepage:65001 /optimize "/out:$output\$exe" "/resource:$archive,payload" "/resource:$manifest,files" /reference:System.IO.Compression.dll /reference:System.Windows.Forms.dll Launcher.cs
    if ($LASTEXITCODE) { throw 'Launcher build failed' }
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath "$output\$exe").Hash.ToLowerInvariant()
    "$hash  $exe" | Set-Content -Encoding Ascii -LiteralPath "$output\$exe.sha256"
    Write-Output "Built $output\$exe ($hash)"
} finally {
    if ($archive -and (Test-Path -LiteralPath $archive)) { Remove-Item -LiteralPath $archive }
    Pop-Location
}
