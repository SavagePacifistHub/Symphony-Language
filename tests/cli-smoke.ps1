param([Parameter(Mandatory=$true)][string]$Executable, [Parameter(Mandatory=$true)][string]$TestRoot)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$Executable = (Resolve-Path -LiteralPath $Executable).Path
if (Test-Path -LiteralPath $TestRoot) { throw "TestRoot must be new." }
New-Item -ItemType Directory -Path "$TestRoot/one path","$TestRoot/other path" -Force | Out-Null
$TestRoot = (Resolve-Path -LiteralPath $TestRoot).Path
$source = "$TestRoot/one path/Probe.fgsym"
$agent = "$TestRoot/one path/Agent.fgsym"
$model = "$TestRoot/other path/Authored.fgsym"
@('forge domain symph','comp 15','vers 2','role model','state reserved','score Probe','tier strongest','reserved_state unavailable_until_architecture_runtime_and_qualification_exist','stave profile_limits','limits prompt_tokens 800 result_tokens 300','endstave','end') | Set-Content -LiteralPath $source -Encoding ascii
@('forge domain symph','comp 15','vers 3','role model','state authored','score ExampleModel','tier very_light','tokens bpe8192 8192','pulse message 100 tokens','vm memory_mib 32','stave profile_limits','voice process_memory_mib 32','endstave','cadence eos','end') | Set-Content -LiteralPath $model -Encoding ascii
@('forge domain symph','comp 15','vers 3','role agent','state authored','score ExampleAgent','model ExampleModel','cadence handoff','end') | Set-Content -LiteralPath $agent -Encoding ascii
(Get-Content -LiteralPath $source) -replace 'tier strongest','tier invalid' | Set-Content -LiteralPath "$TestRoot/Invalid.fgsym" -Encoding ascii
(Get-Content -LiteralPath $model) -replace 'score ExampleModel','score DifferentModel' | Set-Content -LiteralPath "$TestRoot/Wrong.fgsym" -Encoding ascii
[byte[]]@(255,254) | Set-Content -LiteralPath "$TestRoot/InvalidUtf8.fgsym" -AsByteStream
[byte[]](0..63 | ForEach-Object {0}) | Set-Content -LiteralPath "$TestRoot/Invalid.symp1" -AsByteStream
Copy-Item -LiteralPath $source -Destination "$TestRoot/wrong.txt"
$passed=0
function Check([string]$name,[int]$expected,[string[]]$arguments) {
    $out = & $Executable @arguments
    $code = $LASTEXITCODE
    if($code -ne $expected){throw "$name expected $expected, received $code"}
    Write-Host "PASS $name ($code)"
    $script:passed++
    return $out
}
Push-Location $TestRoot
try {
    if((Check version 0 @('--version')) -ne 'Symphony 0.1.53'){throw 'wrong version'}
    Check help 0 @('--help') | Out-Null
    Check lex_relative 0 @('lex','one path/Probe.fgsym','--output','Probe.symt1') | Out-Null
    Check validate_absolute 0 @('validate-source',$source) | Out-Null
    Check compile 0 @('compile-reserved',$source,'--output','Probe.symp1') | Out-Null
    if((Get-FileHash -LiteralPath 'Probe.symp1').Hash -ne 'A6B642F9BCF144B32DB59431DCA92AFDD46E51A8DBA521D2503AB0F9F0ED9C68'){throw 'artifact differs from the original host'}
    Check inspect 0 @('inspect','Probe.symp1','--output','Response.bin') | Out-Null
    if((Get-Item -LiteralPath 'Response.bin').Length -ne 16){throw 'bad inspector response'}
    Check authored 0 @('validate-source',$model) | Out-Null
    Check agent_explicit 0 @('validate-source',$agent,'--model',$model) | Out-Null
    Check agent_model_missing 65 @('validate-source',$agent) | Out-Null
    Check agent_model_wrong 65 @('validate-source',$agent,'--model',"$TestRoot/Wrong.fgsym") | Out-Null
    Check agent_model_reserved 65 @('validate-source',$agent,'--model',$source) | Out-Null
    Check invalid_tier 65 @('validate-source','Invalid.fgsym') | Out-Null
    Check invalid_utf8 65 @('lex','InvalidUtf8.fgsym','--output','Invalid.symt1') | Out-Null
    Check invalid_plan 65 @('inspect','Invalid.symp1','--output','BadResponse.bin') | Out-Null
    Check extension 65 @('validate-source','wrong.txt') | Out-Null
    Check output_existing 65 @('lex',$source,'--output','Probe.symt1') | Out-Null
    Check flags 2 @('lex',$source,'--model',$model) | Out-Null
    if($passed -ne 17){throw "Unexpected count: $passed"}
    Write-Host "$passed/17 CLI tests passed."
} finally { Pop-Location }
