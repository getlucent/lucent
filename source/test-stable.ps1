param([switch]$Live)
& (Join-Path $PSScriptRoot "../tests/test-stable.ps1") -Live:$Live
