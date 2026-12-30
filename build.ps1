# SPDX-License-Identifier: MPL-2.0
#Requires -Version 7.0
[CmdletBinding()]
param(
    [switch]$GuiOnly,
    [string]$EnginePackages,
    [string]$TestBfs
)
$ErrorActionPreference='Stop'
if ($EnginePackages) { $EnginePackages = (Resolve-Path -LiteralPath $EnginePackages).Path }
if ($TestBfs) { $TestBfs = (Resolve-Path -LiteralPath $TestBfs).Path }
if ($GuiOnly -and $TestBfs) { throw 'The smoke test requires both bundled engines.' }
Push-Location $PSScriptRoot
try {
    $output = New-Item -ItemType Directory -Force out
    $dist = New-Item -ItemType Directory -Force dist
    $lock = Get-Content engines.lock.json -Raw | ConvertFrom-Json -AsHashtable
    $packages = @()
    if (!$GuiOnly) {
        foreach ($entry in $lock.archives.GetEnumerator()) {
            $file = if ($EnginePackages) { Join-Path $EnginePackages $entry.Key } else { Join-Path $output.FullName $entry.Key }
            if (!$EnginePackages -and !(Test-Path -LiteralPath $file)) {
                $url = "https://github.com/$($lock.repository)/releases/download/$($lock.tag)/$($entry.Key)"
                Invoke-WebRequest -Uri $url -OutFile "$file.part" -MaximumRetryCount 2
                Move-Item -LiteralPath "$file.part" -Destination $file
            }
            if ((Get-FileHash -LiteralPath $file).Hash -ne $entry.Value) {
                throw "Unexpected engine archive: $file. Check engines.lock.json before using this binary."
            }
            $packages += $file
        }
    }
    if ($TestBfs) {
        # All preference changes and model imports must stay in the test copy.
        $qa = New-Item -ItemType Directory (Join-Path $output.FullName ("qa-" + [guid]::NewGuid().ToString('N')))
        dotnet build src/Solver.csproj -c Release -p:DefineConstants=QA -p:SelfContained=false -p:PublishSingleFile=false -o $qa.FullName
        if ($LASTEXITCODE) { throw 'QA build failed' }
        foreach ($package in $packages) { [IO.Compression.ZipFile]::ExtractToDirectory($package,$qa.FullName) }
        Copy-Item -LiteralPath $TestBfs -Destination (Join-Path $qa.FullName 'Bfs') -Recurse
        $process = Start-Process -FilePath (Join-Path $qa.FullName 'S.T Puzzle Solver.exe') -WindowStyle Hidden -PassThru
        if (!$process.WaitForExit(180000)) { $process.Kill($true); throw 'Smoke test timed out' }
        $log = Get-Content (Join-Path $qa.FullName 'qa.log')
        $log
        if ($process.ExitCode -ne 0 -or $log[-1] -ne 'PASS') { throw 'Smoke test failed' }
        Write-Host "Snapshots saved in $($qa.FullName)"
        return
    }

    dotnet publish src/Solver.csproj -c Release -o out/gui
    if ($LASTEXITCODE) { throw 'GUI publish failed' }
    # Include runtime notices from the same NuGet packs used by this build.
    $assets = Get-Content src/obj/project.assets.json -Raw | ConvertFrom-Json -AsHashtable
    $deps = $assets.project.frameworks.Values.downloadDependencies
    $licenses = New-Item -ItemType Directory -Force out/gui/licenses
    foreach ($runtime in 'Microsoft.NETCore.App.Runtime.win-x64','Microsoft.WindowsDesktop.App.Runtime.win-x64') {
        $dep = $deps | Where-Object name -eq $runtime | Select-Object -First 1
        if (!$dep) { throw "Cannot identify runtime pack $runtime" }
        $ver = ($dep.version -split ',')[0].Trim('[',' ')
        $path = $assets.packageFolders.Keys | ForEach-Object { Join-Path $_ "$($runtime.ToLowerInvariant())/$ver" } |
            Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        if (!$path) { throw "Missing runtime pack $runtime $ver" }
        $notices = Get-ChildItem -LiteralPath $path -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)(\.TXT)?$'
        if (!$notices) { throw "Missing license in $path" }
        foreach ($notice in $notices) {
            Copy-Item -LiteralPath $notice.FullName -Destination (Join-Path $licenses.FullName "$runtime-$($notice.Name)") -Force
        }
    }

    $names = @('ST-Puzzle-Solver-GUI-win-x64')
    if (!$GuiOnly) { $names += 'ST-Puzzle-Solver-win-x64' }
    $sums = foreach ($name in $names) {
        $destination = Join-Path $dist.FullName "$name.zip"
        $stream = [IO.File]::Open($destination,[IO.FileMode]::Create)
        try {
            $zip = [IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create)
            try {
                foreach ($file in 'LICENSE','README.md','README.en.md','NOTICE.md','engines.lock.json') {
                    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PWD.Path $file),$file) | Out-Null
                }
                $binary = 'S.T Puzzle Solver.exe'
                [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,(Join-Path $PWD.Path "out/gui/$binary"),$binary) | Out-Null
                foreach ($notice in Get-ChildItem $licenses.FullName -File -Filter 'Microsoft.*') {
                    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$notice.FullName,"licenses/$($notice.Name)") | Out-Null
                }
                if ($name -eq 'ST-Puzzle-Solver-win-x64') {
                    foreach ($file in $packages) {
                        $engine = [IO.Compression.ZipFile]::OpenRead($file)
                        try {
                            foreach ($entry in $engine.Entries) {
                                $inputStream = $entry.Open()
                                $target = $zip.CreateEntry($entry.FullName).Open()
                                try { $inputStream.CopyTo($target) }
                                finally { $target.Dispose(); $inputStream.Dispose() }
                            }
                        } finally { $engine.Dispose() }
                    }
                }
            } finally { $zip.Dispose() }
        } finally { $stream.Dispose() }
        "$((Get-FileHash $destination).Hash.ToLowerInvariant())  $name.zip"
    }
    $sums | Set-Content dist/SHA256SUMS -Encoding ascii
    $sums
} finally { Pop-Location }
