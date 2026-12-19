$winmd = @("Media","Graphics","Globalization","Storage","Foundation") |
    ForEach-Object { "/reference:$env:windir\System32\WinMetadata\Windows.$_.winmd" }
$desktopFiles = @(
    "desktop/service.cjs","desktop/quick.cjs","desktop/native.cjs","desktop/action-cache.cjs",
    "desktop/node_modules/@koromix/koffi-win32-x64/index.js",
    "desktop/node_modules/@koromix/koffi-win32-x64/package.json",
    "desktop/node_modules/@koromix/koffi-win32-x64/win32_x64/koffi.node",
    "licenses/Koffi-MIT.txt"
)
if (!(Test-Path -LiteralPath $desktopFiles[6])) {
    npm ci --prefix desktop --omit=optional --ignore-scripts --no-audit --no-fund
    if ($LASTEXITCODE) { throw "Failed to install pinned Koffi runtime" }
}
