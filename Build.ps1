# Build standalone Windows packages outside the live game's LocalMods directory.
[CmdletBinding()]
param(
    [string]$GameDir = (Split-Path -Parent $PSScriptRoot),
    [string[]]$Mod = @()
)
$ErrorActionPreference = 'Stop'
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path
$gameFile = Join-Path $GameDir 'Barotrauma.dll'
if (!(Test-Path -LiteralPath $gameFile -PathType Leaf)) {
    throw 'Pass -GameDir with the path to your Barotrauma installation.'
}
$gameVersion = [Reflection.AssemblyName]::GetAssemblyName($gameFile).Version.ToString()
$root = Join-Path $PSScriptRoot 'LocalMods'
$packages = @(Get-ChildItem -LiteralPath $root -Directory | Where-Object {
    Test-Path -LiteralPath (Join-Path $_.FullName 'PluginInfo.xml') -PathType Leaf
})
foreach ($name in $Mod) {
    if ($name -notin $packages.Name) { throw "Unknown mod directory $name" }
}
$run = Join-Path $PSScriptRoot ('artifacts/' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -Path $run -ItemType Directory
$config = Join-Path $run 'NuGet.Config'
[IO.File]::WriteAllText($config, '<configuration><packageSources><clear /></packageSources></configuration>')
$count = 0
foreach ($package in $packages) {
    $id = $package.Name
    if ($Mod.Count -and $id -notin $Mod) { continue }
    $src = $package.FullName
    $dest = Join-Path $run "LocalMods/$id"
    $null = New-Item -Path "$dest/Windows" -ItemType Directory
    $manifest = ([xml][IO.File]::ReadAllText("$src/filelist.xml")).DocumentElement
    if ($manifest.gameversion -ne $gameVersion) {
        Write-Warning "$id targets $($manifest.gameversion) but the installed game is $gameVersion."
    }
    Copy-Item -LiteralPath "$src/filelist.xml", "$src/README.md" -Destination $dest
    foreach ($entry in $manifest.ChildNodes) {
        if ($entry.NodeType -ne 'Element') { continue }
        $ref = $entry.GetAttribute('file')
        if ($ref -notmatch '^%ModDir%/[\w-]+\.xml$') { throw "Unexpected file in $id ($ref)" }
        $file = $ref.Replace('%ModDir%', $src)
        [void]([xml][IO.File]::ReadAllText($file))
        Copy-Item -LiteralPath $file -Destination $dest
    }
    $info = ([xml][IO.File]::ReadAllText("$dest/PluginInfo.xml")).DocumentElement
    $project = "$src/Source/$id.csproj"
    foreach ($assembly in $info.MainAssemblyInfo) {
        $role = $assembly.targets
        if ($role -notin 'Client','Server' -or $assembly.assemblypath -notmatch '^%ModDir%/Windows/[\w-]+\.dll$') {
            throw "Unexpected assembly in $id"
        }
        $obj = Join-Path $run "obj/$id/$role"
        $options = @(
            'build', $project, '-c', 'Release', '--nologo', '-v:q', '--disable-build-servers', '--configfile', $config,
            '-p:NuGetAudit=false', "-p:GameDir=$GameDir", "-p:Host=$role",
            "-p:BaseIntermediateOutputPath=$obj/", "-p:IntermediateOutputPath=$obj/Release/",
            "-p:OutputPath=$dest/Windows/"
        )
        & dotnet @options | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "Build failed for $id ($role)" }
        $binary = $assembly.assemblypath.Replace('%ModDir%', $dest)
        $version = [Reflection.AssemblyName]::GetAssemblyName($binary).Version.ToString(3)
        if ($version -ne $manifest.modversion) { throw "Version mismatch in $id ($role)" }
        Write-Host "Built $($manifest.name) $version ($role)"
        $count++
    }
}
if (!$count) { throw 'No plugin assemblies found.' }
Write-Host "Verified $count assemblies against Barotrauma $gameVersion."
Join-Path $run 'LocalMods'
