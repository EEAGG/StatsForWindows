# Resolve only the .NET Framework assemblies used by the x64 sensor library.
# Pin the entire NuGet package, including runtime assets, rather than just the assembly version.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$cache = Join-Path $PSScriptRoot '..\obj\nuget'
$target = Join-Path $PSScriptRoot '..\obj\sensors'
New-Item -ItemType Directory -Path $cache,$target -Force | Out-Null
function Get-SensorAssembly($name, $version, $folder, $sha) {
    $id = $name.ToLowerInvariant()
    $archive = "$id.$version.nupkg"
    $package = Join-Path $cache $archive
    if (!(Test-Path -LiteralPath $package)) {
        Invoke-WebRequest -UseBasicParsing -Uri "https://api.nuget.org/v3-flatcontainer/$id/$version/$archive" -OutFile $package
    }
    if ((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -ne $sha) { throw "Unexpected package digest: $package" }
    $zip = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        $entry = $zip.GetEntry("$folder/$name.dll")
        if (!$entry) { throw "Missing $name runtime assembly in $package" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $target $entry.Name),$true)
        if ($name -eq 'LibreHardwareMonitorLib') {
            $ref = $zip.GetEntry('ref/net472/LibreHardwareMonitorLib.dll')
            $api = Join-Path $PSScriptRoot '..\obj\sensor-api'
            New-Item -ItemType Directory -Path $api -Force | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($ref,(Join-Path $api $ref.Name),$true)
        }
    } finally { $zip.Dispose() }
}
Get-SensorAssembly LibreHardwareMonitorLib 0.9.6 runtimes/win-x64/lib/net472 60DB5E0D9135F4658B385CAE139D3B9EAEAC0A8E867D322D20B5DBE4C4039197
Get-SensorAssembly DiskInfoToolkit 1.1.2 lib/net472 A997F0B3701E20B2AB9296E07EE4F74F877E75015277FB6BD314ADE1E2C4DB13
Get-SensorAssembly RAMSPDToolkit-NDD 1.4.2 lib/net472 57C893824A68C71538055F242586616D4205A671C300897C21B2A6F88270CE64
Get-SensorAssembly BlackSharp.Core 1.0.7 lib/net472 4F713FE18EE7C85A7C49F28309ADAA815714333326AA81FD4D4A81619ECAA0AB
Get-SensorAssembly HidSharp 2.6.4 lib/net35 CF55D4B4D7B42DC1D8496B7B592BA00D1ECD48A70BC07BD8DABD3E9976D108E7
Get-SensorAssembly System.Memory 4.6.3 lib/net462 26078AEB758C9AE985E8BF851F973026061DA6A5EB4837204D0C2D2204C72955
Get-SensorAssembly System.Buffers 4.6.1 lib/net462 B00451E91D016FBEC091AD1E361F3A7015E1D91D4047F7E48A74455B2A673D79
Get-SensorAssembly System.Numerics.Vectors 4.6.1 lib/net462 2BC500A86DCB02F2032D6D877F9E2D6E9E4A79080E57239B4198679D4031F2C7
Get-SensorAssembly System.Runtime.CompilerServices.Unsafe 6.1.2 lib/net462 5F6A7F53AF3465F92BEB6DA873EBE0E496206C313313B98BADEE4355A6B25937
