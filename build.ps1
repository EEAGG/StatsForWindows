param([switch]$Gallery, [switch]$Test, [switch]$Preview, [switch]$Package, [switch]$TaskbarTest, [switch]$Versioned)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $builder = Join-Path $framework 'MSBuild.exe'
    if (-not (Test-Path -LiteralPath $builder)) { throw 'Requires 64-bit Windows and .NET Framework 4.8.' }
    & .\tools\RestoreSensors.ps1
    & $builder Stats.csproj /nologo /verbosity:minimal /p:Configuration=Release
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    if ($Gallery -or $Test -or $Preview -or $TaskbarTest) {
        $references = @('System.Xaml.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'WPF\WindowsBase.dll', 'WPF\PresentationFramework.dll', 'WPF\PresentationCore.dll') | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
        & (Join-Path $framework 'csc.exe') /nologo /target:exe /platform:x64 /win32manifest:src\app.manifest /codepage:65001 /out:bin\Release\Stats.Tests.exe /reference:bin\Release\Stats.exe @references tests\Tests.cs tests\TaskbarPixels.cs
        if ($LASTEXITCODE -ne 0) { throw 'Test build failed.' }
        $options = @()
        if ($Preview) { $options += '--preview' }
        if ($TaskbarTest) { $options += '--taskbar' }
        if ($Gallery) {
            & .\bin\Release\Stats.Tests.exe --gallery
            if ($LASTEXITCODE -ne 0) { throw 'Gallery rendering failed.' }
        }
        if ($Test -or $Preview -or $TaskbarTest) { & .\bin\Release\Stats.Tests.exe @options }
        if ($LASTEXITCODE -ne 0) { throw 'Test run failed.' }
    }
    if ($Package) {
        # Keep the existing local launch path for shortcuts and the login entry.
        $release = '.\dist\Stats-1.1-x64'
        $version = [System.Reflection.AssemblyName]::GetAssemblyName((Resolve-Path -LiteralPath '.\bin\Release\Stats.exe').Path).Version.ToString(3)
        $launchPath = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "$release\Stats.exe"))
        if ($Versioned -or (Get-Process -Name Stats -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $launchPath })) {
            $release = ".\dist\Stats-$version-x64"
            Write-Output "Packaging separately in $release."
        }
        $archive = ".\dist\Stats-$version-x64.zip"
        New-Item -ItemType Directory -Path $release -Force | Out-Null
        Copy-Item -LiteralPath '.\bin\Release\Stats.exe' -Destination $release -Force
        foreach ($doc in @('README.md', 'README.en.md', 'README.zh-Hant.md')) {
            $content = Get-Content -LiteralPath $doc -Raw -Encoding UTF8
            $content = $content.Replace('](docs/images/', "](https://raw.githubusercontent.com/EEAGG/StatsForWindows/v$version/docs/images/")
            $content = $content.Replace('](src/', "](https://github.com/EEAGG/StatsForWindows/blob/v$version/src/")
            Set-Content -LiteralPath (Join-Path $release $doc) -Value $content -Encoding UTF8
        }
        Copy-Item -LiteralPath '.\licenses' -Destination $release -Recurse -Force
        Compress-Archive -LiteralPath "$release\Stats.exe", "$release\README.md", "$release\README.en.md", "$release\README.zh-Hant.md", "$release\licenses" -DestinationPath $archive -Force
        $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
        Set-Content -LiteralPath "$archive.sha256" -Encoding ASCII -Value "$hash  $(Split-Path $archive -Leaf)"
        Write-Output "Created $release\Stats.exe and $archive"
    }
} finally { Pop-Location }
