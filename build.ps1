param(
    [string]$HostRoot = (Join-Path $PSScriptRoot '../community'),
    [switch]$Enhanced
)
$ErrorActionPreference = 'Stop'
$hostPath = (Resolve-Path -LiteralPath $HostRoot).Path
$variant = if ($Enhanced) { 'enhanced' } else { 'stable' }
$api = if ($Enhanced) { '1.16.0' } else { '1.15.0' }
$output = Join-Path $PSScriptRoot "out/$variant"
$stage = Join-Path $output ([guid]::NewGuid().ToString('N'))
$build = Join-Path $output 'build'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
dotnet build (Join-Path $PSScriptRoot 'SecRandomQuickDrawPlugin.csproj') -c Release "-p:HostRoot=$hostPath" "-p:Enhanced=$($Enhanced.IsPresent)" -o $build
if ($LASTEXITCODE) { throw 'Build failed' }
$manifest = Get-Content (Join-Path $PSScriptRoot 'manifest.json') -Raw | ConvertFrom-Json
$manifest.ApiVersion = $api
$manifest | ConvertTo-Json | Set-Content (Join-Path $stage 'manifest.json') -Encoding utf8NoBOM
foreach ($file in @($manifest.EntranceAssembly, 'SecRandomQuickDrawPlugin.deps.json', 'SecRandom.Integration.Client.dll', 'SecRandom.Integration.Abstractions.dll')) {
    Copy-Item -LiteralPath (Join-Path $build $file) -Destination $stage
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Assets/AppLogo.png') -Destination (Join-Path $stage 'icon.png')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE') -Destination $stage
$path = Join-Path $output "SecRandom-ICC-CE-$variant-$($manifest.Version).icpx"
if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
[IO.Compression.ZipFile]::CreateFromDirectory($stage, $path)
Remove-Item -LiteralPath $stage -Recurse -Force
Write-Output $path
