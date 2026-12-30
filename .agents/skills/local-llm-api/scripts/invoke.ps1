#requires -Version 7.4
param([string]$Mode='Models',[switch]$Stream,[int]$TimeoutSeconds=30,[int]$MaxTokens=256)
& "$PSScriptRoot/../../../../.team/relay/local-llm.ps1" @PSBoundParameters
exit $LASTEXITCODE
