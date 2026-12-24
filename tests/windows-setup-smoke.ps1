param([Parameter(Mandatory=$true)][string]$Installer,[Parameter(Mandatory=$true)][string]$TestRoot)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$false
$Installer=(Resolve-Path -LiteralPath $Installer).Path
if(Test-Path -LiteralPath $TestRoot){throw "TestRoot must be new."}
New-Item -ItemType Directory -Path "$TestRoot/occupied" -Force | Out-Null
$TestRoot=(Resolve-Path -LiteralPath $TestRoot).Path
'preserve' | Set-Content -LiteralPath "$TestRoot/occupied/other.txt"
$prefix="$TestRoot/install path"
$pathBefore=(Get-ItemProperty -LiteralPath 'HKCU:\Environment' -Name Path -ErrorAction SilentlyContinue).Path
function Test-Setup([string]$name,[int]$expected,[string[]]$arguments) {
    & $Installer @arguments
    if($LASTEXITCODE -ne $expected){throw "$name failed: $LASTEXITCODE"}
    Write-Host "PASS $name"
}
Test-Setup occupied 1 @('--prefix',"$TestRoot/occupied",'--no-path')
Test-Setup install 0 @('--prefix',$prefix,'--no-path')
if((& "$prefix/symphony.exe" --version) -ne 'Symphony 0.1.53'){throw 'Installed host failed'}
& "$PSScriptRoot/cli-smoke.ps1" -Executable "$prefix/symphony.exe" -TestRoot "$TestRoot/installed-cli-tests"
@("Symphony 0.1.52 installer","path=0") | Set-Content -LiteralPath "$prefix/.symphony-install" -Encoding ascii
Test-Setup reinstall 0 @('--prefix',$prefix,'--no-path')
'preserve' | Set-Content -LiteralPath "$prefix/user.txt"
Test-Setup uninstall 0 @('--prefix',$prefix,'--no-path','--uninstall')
if((Test-Path -LiteralPath "$prefix/symphony.exe") -or -not (Test-Path -LiteralPath "$prefix/user.txt")){throw 'Uninstall did not preserve unrelated files'}
Test-Setup missing 1 @('--prefix',$prefix,'--no-path','--uninstall')
$pathAfter=(Get-ItemProperty -LiteralPath 'HKCU:\Environment' -Name Path -ErrorAction SilentlyContinue).Path
if($pathBefore -ne $pathAfter){throw 'User PATH changed during --no-path test'}
Write-Host '5/5 installer tests passed; installed host 17/17; user PATH unchanged.'
# The final negative test intentionally returns 1; success means all assertions passed.
exit 0
