$ErrorActionPreference = 'Stop'
$path = Resolve-Path 'ExplorersIcebox/bin/x64/Release/ExplorersIceboxPlus.dll'
$assembly = [Reflection.AssemblyName]::GetAssemblyName($path.Path)
if ($assembly.Name -ne 'ExplorersIceboxPlus' -or ($env:EXPECTED_PLUGIN_VERSION -and $assembly.Version.ToString() -ne $env:EXPECTED_PLUGIN_VERSION)) {
    throw 'Built DLL identity or version differs from release plan'
}
python -m unittest discover -s tools/tests -v
if ($LASTEXITCODE) { exit $LASTEXITCODE }
dotnet run --project Checks -c Release -- --ci
if ($LASTEXITCODE) { exit $LASTEXITCODE }
python tools/package_release.py --tag "v$($assembly.Version)"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
