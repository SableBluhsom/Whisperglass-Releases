$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if (git status --porcelain) { throw 'Commit the intended changes before staging.' }
$head = git rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Git revision unavailable.' }
$build = Join-Path $PSScriptRoot 'Whisperglass\bin\Release'
$manifest = Get-Content (Join-Path $build 'Whisperglass.json') -Raw | ConvertFrom-Json
$version = ([xml](Get-Content 'Whisperglass\Whisperglass.csproj' -Raw)).Project.PropertyGroup |
    Where-Object { $_.Version } | Select-Object -ExpandProperty Version -First 1
if (!$version -or $manifest.AssemblyVersion -ne $version -or $manifest.InternalName -ne 'Whisperglass' -or $manifest.DalamudApiLevel -ne 15) {
    throw 'Manifest mismatch.'
}
$assembly = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $build 'Whisperglass.dll'))
if ($assembly.Name -ne 'Whisperglass' -or $assembly.Version.ToString() -ne $version) { throw 'Assembly mismatch.' }
$stage = Join-Path (Join-Path $PSScriptRoot 'Whisperglass\bin\candidates') ('candidate-' + $head.Substring(0,7))
New-Item -ItemType Directory -Path $stage -Force | Out-Null
$binary = Join-Path $stage 'latest.zip'
Copy-Item -LiteralPath (Join-Path $build 'Whisperglass\latest.zip') -Destination $binary -Force
$expected = @('Whisperglass.dll','Whisperglass.json','Whisperglass.deps.json','LiteDB.dll','LICENSE.txt','LiteDB-LICENSE.txt','NAudio.Core.dll','NAudio.Wasapi.dll','NAudio-LICENSE.txt','System.Numerics.Tensors.dll','Tensors-LICENSE.txt')
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($binary)
try {
    if ($zip.Entries.Count -ne $expected.Count -or (Compare-Object $expected $zip.Entries.FullName)) { throw 'Unexpected package files.' }
    foreach ($entry in $zip.Entries) {
        $stream = $entry.Open()
        try { $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
        if ($hash -ne (Get-FileHash -LiteralPath (Join-Path $build $entry.Name) -Algorithm SHA256).Hash) { throw 'Package content mismatch.' }
    }
} finally { $zip.Dispose() }
$source = Join-Path $stage 'Whisperglass-source.zip'
git archive --format=zip --output=$source $head -- .editorconfig .gitignore LICENSE LiteDB-LICENSE.txt NAudio-LICENSE.txt Tensors-LICENSE.txt README.md repo.json CHANGELOG.md DEVELOPMENT.md RELEASE.md Stage-Candidate.ps1 Tests Whisperglass.sln Whisperglass
if ($LASTEXITCODE -ne 0) { throw 'Source packaging failed.' }
$zip = [IO.Compression.ZipFile]::OpenRead($source)
try {
    foreach ($entry in $zip.Entries) {
        if ($entry.FullName -match '(?i)(^|/)(bin|obj|Backups)/|\.(db|log|dll|exe|pdb|png|jpg|webp|zip)$') { throw 'Unexpected source asset.' }
    }
    if (!$zip.GetEntry('Whisperglass/Plugin.cs') -or !$zip.GetEntry('LICENSE')) { throw 'Missing source or license.' }
} finally { $zip.Dispose() }
$feed = Join-Path $stage 'repo.json'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'repo.json') -Destination $feed -Force
$entry = Get-Content $feed -Raw | ConvertFrom-Json
if (@($entry).Count -ne 1 -or $entry.AssemblyVersion -ne $version -or $entry.InternalName -ne $manifest.InternalName -or
    $entry.Author -ne $manifest.Author -or $entry.DalamudApiLevel -ne $manifest.DalamudApiLevel -or $entry.RepoUrl -ne $manifest.RepoUrl -or
    $entry.DownloadLinkInstall -ne $entry.DownloadLinkUpdate -or
    $entry.DownloadLinkInstall -ne ($manifest.RepoUrl + '/releases/download/v' + $assembly.Version.ToString(3) + '/latest.zip')) {
    throw 'Update repo.json to match the release before staging.'
}
@($binary,$source,$feed) | ForEach-Object {
    (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash + '  ' + [IO.Path]::GetFileName($_)
} | Set-Content -LiteralPath (Join-Path $stage 'SHA256SUMS.txt') -Encoding ascii
Write-Output "Verified Whisperglass $version at $head"
Get-ChildItem -LiteralPath $stage | Select-Object Name,Length
