# Reproducible Release build, test, self-contained win-x64 publish, and portable ZIP packager for RightPort.
param(
    [string]$Version = '1.0.0',
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
$DistDir = Join-Path $RepoRoot 'dist'
$PublishDir = Join-Path $DistDir 'RightPort-win-x64'
$ZipPath = Join-Path $DistDir "RightPort-v$Version-win-x64-portable.zip"

Write-Host "==> Restoring & testing RightPort..."
dotnet test (Join-Path $RepoRoot 'tests\RightPort.Tests\RightPort.Tests.csproj') -c $Configuration --nologo
if ($LASTEXITCODE -ne 0) { throw "Tests failed." }

Write-Host "==> Publishing self-contained win-x64 build..."
if (Test-Path $PublishDir) { Remove-Item -Recurse -Force $PublishDir }
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null

dotnet publish (Join-Path $RepoRoot 'src\RightPort.App\RightPort.App.csproj') `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:PublishReadyToRun=true `
    -p:DebugType=none `
    -p:Version=$Version `
    -o $PublishDir `
    --nologo
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }

Write-Host "==> Creating portable ZIP..."
if (Test-Path $ZipPath) { Remove-Item -Force $ZipPath }
Compress-Archive -Path (Join-Path $PublishDir '*') -DestinationPath $ZipPath -CompressionLevel Optimal

$zipSizeMb = [math]::Round((Get-Item $ZipPath).Length / 1MB, 1)
Write-Host "==> Portable ZIP ready: $ZipPath ($zipSizeMb MB)"

# Optional: compile Windows installer if Inno Setup (ISCC.exe) is installed
$iscc = Get-Command iscc -ErrorAction SilentlyContinue
if (-not $iscc) {
    $candidates = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) { $iscc = $c; break }
    }
}
if ($iscc) {
    Write-Host "==> Building Inno Setup installer..."
    & $iscc "/DMyAppVersion=$Version" (Join-Path $RepoRoot 'installer\RightPort.iss')
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup build failed." }
} else {
    Write-Host "==> Inno Setup (ISCC.exe) not installed; skipped .exe installer compilation. Run installer\RightPort.iss after installing Inno Setup 6."
}
