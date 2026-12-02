# Runs every check the CI runs:
#   tools:     every Python script compiles, every PowerShell script parses
#   hub:       formatting, a warnings-as-errors Release build, the tests
#   dashboard: formatting and lint, type check, unit tests, production build (into the hub's wwwroot)
#   firmware:  build, and the logic tests on this computer when gcc is installed (optional)
# All output stays under artifacts/, web/.svelte-kit/, the hub's wwwroot and firmware/.pio/.
#
#   ./tools/check.ps1            # tools + hub + dashboard
#   ./tools/check.ps1 -Firmware  # plus the firmware build
# Works in Windows PowerShell and in PowerShell 7 on any platform. Exits with 1 when a check fails or
# a tool is missing.
param([switch]$Firmware)

# Native tools (pio, dotnet, pnpm) write warnings to stderr; judge each step by its exit code instead.
$ErrorActionPreference = 'Continue'
$root = Split-Path $PSScriptRoot -Parent
# $IsWindows doesn't exist in Windows PowerShell 5.1, which runs only on Windows.
$onWindows = ($null -eq $IsWindows) -or $IsWindows

function Invoke-Step([string]$Name, [scriptblock]$Command, [string]$Failure) {
    Write-Host "== $Name" -ForegroundColor Cyan
    $global:LASTEXITCODE = 0
    try {
        & $Command
    } catch {
        throw "$Failure $($_.Exception.Message)"
    }
    if ($LASTEXITCODE) { throw $Failure }
}

function Find-Tool([string[]]$Names, [string]$Hint) {
    foreach ($name in $Names) {
        $command = Get-Command $name -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($command) { return $command.Source }
    }
    throw "$($Names[0]) isn't on PATH. $Hint"
}

Push-Location $root
try {
    $python = Find-Tool 'python', 'python3' 'Install Python 3.10 or later.'
    $dotnet = Find-Tool 'dotnet' 'Install the .NET 10 SDK.'
    $pnpm = Find-Tool 'pnpm' 'Install pnpm (corepack enable pnpm).'

    Invoke-Step 'Tools: Python compiles' {
        # The bytecode goes under artifacts/, not next to the scripts.
        $scripts = @(Get-ChildItem tools -Recurse -Filter *.py | ForEach-Object FullName)
        if ($scripts) { & $python -I -X "pycache_prefix=$(Join-Path $root 'artifacts/pycache')" -m py_compile @scripts }
    } 'A Python script in tools/ has a syntax error.'
    Invoke-Step 'Tools: PowerShell parses' {
        $problems = foreach ($script in Get-ChildItem tools -Recurse -Filter *.ps1) {
            $tokens = $null
            $errors = $null
            [void][System.Management.Automation.Language.Parser]::ParseFile($script.FullName, [ref]$tokens, [ref]$errors)
            foreach ($e in $errors) { "$($script.FullName):$($e.Extent.StartLineNumber): $($e.Message)" }
        }
        if ($problems) {
            $problems | ForEach-Object { Write-Host $_ -ForegroundColor Red }
            throw 'parse errors'
        }
    } 'A PowerShell script in tools/ has a parse error.'

    Invoke-Step 'Hub: formatting' { & $dotnet format Loomyn.slnx --verify-no-changes } 'Formatting differs. Fix it with: dotnet format Loomyn.slnx'
    Invoke-Step 'Hub: build (Release, warnings are errors)' { & $dotnet build Loomyn.slnx -c Release -nologo -v q } 'Hub build failed.'
    Invoke-Step 'Hub: tests' { & $dotnet test --solution Loomyn.slnx -c Release --no-build --results-directory artifacts/test-results } 'Hub tests failed.'

    Invoke-Step 'Dashboard: formatting and lint' { & $pnpm --dir web run lint } 'Dashboard lint failed. Formatting fixes: pnpm --dir web run format'
    Invoke-Step 'Dashboard: type check' { & $pnpm --dir web run check } 'Dashboard type check failed.'
    Invoke-Step 'Dashboard: unit tests' { & $pnpm --dir web test } 'Dashboard tests failed.'
    Invoke-Step 'Dashboard: build' { & $pnpm --dir web run build } 'Dashboard build failed.'

    if ($Firmware) {
        # PlatformIO on PATH, or where its installer puts it.
        $pio = (Get-Command pio -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
        if (-not $pio) {
            $pio = if ($onWindows) { Join-Path $HOME '.platformio/penv/Scripts/pio.exe' } else { Join-Path $HOME '.platformio/penv/bin/pio' }
            if (-not (Test-Path $pio)) { throw "PlatformIO isn't installed: no pio on PATH or at $pio." }
        }
        Invoke-Step 'Firmware: build' { & $pio run -d firmware -e a19ccecwf } 'Firmware build failed.'
        # The compressed update must fit the bulb's download partition (0xA6000 bytes) or OTA fails.
        $image = 'firmware/.pio/build/a19ccecwf/image_bk7231t_app.ota.rbl'
        $ota = Get-Item $image -ErrorAction SilentlyContinue
        if (-not $ota) { throw "The firmware build left no update image at $image." }
        if ($ota.Length -gt 0xA6000) { throw "Update image is $($ota.Length) bytes; the download partition holds $(0xA6000)." }
        Write-Host "   update image $([math]::Round($ota.Length / 1KB)) KB of $(0xA6000 / 1KB) KB"
        # The logic tests run on this computer and need a host GCC (pio's "native" platform).
        if (Get-Command gcc -ErrorAction SilentlyContinue) {
            Invoke-Step 'Firmware: logic tests' { & $pio test -d firmware -e native } 'Firmware tests failed.'
        } else {
            Write-Host '== Firmware: logic tests SKIPPED (no gcc on PATH: install one to run them)' -ForegroundColor Yellow
        }
    }

    Write-Host 'All checks passed.' -ForegroundColor Green
}
catch {
    Write-Host "FAILED: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
finally {
    Pop-Location
}
