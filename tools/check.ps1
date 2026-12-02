# Runs every check the CI runs:
#   hub:       formatting, a warnings-as-errors Release build, the tests
#   dashboard: formatting and lint, type check, unit tests, production build (into the hub's wwwroot)
#   firmware:  build, and the logic tests on this computer when gcc is installed (optional)
# All output stays under artifacts/, web/.svelte-kit/, the hub's wwwroot and firmware/.pio/.
#
#   ./tools/check.ps1            # hub + dashboard
#   ./tools/check.ps1 -Firmware  # plus the firmware build
# Works in Windows PowerShell and in PowerShell 7 on any platform.
param([switch]$Firmware)

# Native tools (pio, dotnet, pnpm) write warnings to stderr; judge each step by its exit code instead.
$ErrorActionPreference = 'Continue'
$root = Split-Path $PSScriptRoot -Parent

function Step([string]$Name, [scriptblock]$Command, [string]$Failure) {
    Write-Host "== $Name" -ForegroundColor Cyan
    & $Command
    if ($LASTEXITCODE) { throw $Failure }
}

Push-Location $root
try {
    Step 'Hub: formatting' { dotnet format Loomyn.slnx --verify-no-changes } 'Formatting differs. Fix it with: dotnet format Loomyn.slnx'
    Step 'Hub: build (Release, warnings are errors)' { dotnet build Loomyn.slnx -c Release -nologo -v q } 'Hub build failed.'
    Step 'Hub: tests' { dotnet test --solution Loomyn.slnx -c Release --no-build --results-directory artifacts/test-results } 'Hub tests failed.'

    Step 'Dashboard: formatting and lint' { pnpm --dir web run lint } 'Dashboard lint failed. Formatting fixes: pnpm --dir web run format'
    Step 'Dashboard: type check' { pnpm --dir web run check } 'Dashboard type check failed.'
    Step 'Dashboard: unit tests' { pnpm --dir web test } 'Dashboard tests failed.'
    Step 'Dashboard: build' { pnpm --dir web run build } 'Dashboard build failed.'

    if ($Firmware) {
        # PlatformIO on PATH, or where its installer puts it on Windows.
        $pio = (Get-Command pio -ErrorAction SilentlyContinue).Source
        if (-not $pio) { $pio = Join-Path $HOME '.platformio/penv/Scripts/pio.exe' }
        Step 'Firmware: build' { & $pio run -d firmware -e a19ccecwf } 'Firmware build failed.'
        # The compressed update must fit the bulb's download partition (0xA6000 bytes) or OTA fails.
        $ota = Get-Item 'firmware/.pio/build/a19ccecwf/image_bk7231t_app.ota.rbl'
        if ($ota.Length -gt 0xA6000) { throw "Update image is $($ota.Length) bytes; the download partition holds $(0xA6000)." }
        Write-Host "   update image $([math]::Round($ota.Length / 1KB)) KB of $(0xA6000 / 1KB) KB"
        # The logic tests run on this computer and need a host GCC (pio's "native" platform).
        if (Get-Command gcc -ErrorAction SilentlyContinue) {
            Step 'Firmware: logic tests' { & $pio test -d firmware -e native } 'Firmware tests failed.'
        } else {
            Write-Host '== Firmware: logic tests SKIPPED (no gcc on PATH: install one to run them)' -ForegroundColor Yellow
        }
    }

    Write-Host 'All checks passed.' -ForegroundColor Green
}
finally {
    Pop-Location
}
