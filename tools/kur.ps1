<#
.SYNOPSIS
  Boyut'u "Program Files\Boyut" altına kurar ve Başlat menüsüne ekler. Zip'i açtığınız klasörden çalıştırın; yönetici izni ister.
.DESCRIPTION
  Kurulum isteğe bağlıdır: Boyut.exe herhangi bir klasörden de çalışır. Arka plan izleme ise yönetici yetkisini (hızlı MFT
  taraması) yalnızca burada kullanır, çünkü bu klasördeki exe'yi izinsiz bir program değiştiremez.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File kur.ps1
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File kur.ps1 -Kaldir
#>
param([switch]$Kaldir)

$ErrorActionPreference = 'Stop'
$source = $PSScriptRoot
$target = Join-Path $env:ProgramFiles 'Boyut'
$shortcut = Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\Boyut.lnk'

$identity = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $identity.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($Kaldir) { $arguments += ' -Kaldir' }
    $elevated = Start-Process "$PSHOME\powershell.exe" $arguments -Verb RunAs -PassThru -Wait
    if ($elevated.ExitCode) { throw "Kurulum tamamlanamadı (kod $($elevated.ExitCode))." }
    Write-Host $(if ($Kaldir) { 'Boyut kaldırıldı.' } else { "Boyut kuruldu: $target" })
    exit 0
}

if (-not $Kaldir -and -not (Test-Path (Join-Path $source 'Boyut.exe'))) { throw "Boyut.exe bu klasörde değil: $source" }
if (-not $Kaldir -and $source.TrimEnd('\') -eq $target) { throw 'Bu klasör zaten kurulu olan. Betiği, zip''i açtığınız klasörden çalıştırın.' }

# Only the installed copy: its files are in use while it runs.
Get-Process Boyut -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$target\*" } | Stop-Process -Force -PassThru | Wait-Process -Timeout 15

if ($Kaldir) {
    # Settings and scan history under %LOCALAPPDATA%\Boyut stay.
    Get-ScheduledTask -TaskPath '\Boyut\' -ErrorAction SilentlyContinue | Unregister-ScheduledTask -Confirm:$false
    Remove-Item $shortcut -Force -ErrorAction SilentlyContinue
    if (Test-Path (Join-Path $target 'Boyut.exe')) { Remove-Item $target -Recurse -Force }
    Write-Host 'Boyut kaldırıldı. Ayarlar ve tarama geçmişi duruyor: %LOCALAPPDATA%\Boyut'
    exit 0
}

# /MIR also removes files of an older version. Exit codes below 8 mean success.
robocopy $source $target /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Dosyalar kopyalanamadı (robocopy $LASTEXITCODE)." }

$link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
$link.TargetPath = Join-Path $target 'Boyut.exe'
$link.WorkingDirectory = $target
$link.Save()
Write-Host "Boyut kuruldu: $target"
exit 0
