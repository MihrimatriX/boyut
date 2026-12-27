<#
.SYNOPSIS
  Arayüz duman testi: Boyut'u başlatır, bir klasörü tarar, sayfaları ve ayrıntı sekmelerini UI Automation ile gezer,
  her adımda ekran görüntüsü alır. Ardından küçük bir örnek klasörü iki kez tarayıp Değişimler ve kopya aramayı dener, dili
  İngilizceye çevirip uygulamayı arayüzden yeniden başlatır. Uygulama çökerse ya da hata.log yazılırsa başarısız olur.
  Ayarlarınız test boyunca kenara alınır, sonunda geri konur.
.EXAMPLE
  powershell -File tools/ui-smoke.ps1 -Exe src/Boyut.App/bin/x64/Release/net10.0-windows10.0.26100.0/win-x64/Boyut.exe
#>
param(
    [Parameter(Mandatory)][string]$Exe,
    [string]$Target = 'C:\Program Files',
    [string]$Out = 'ui-smoke',
    # Default: the window at its own startup size (what users see first). -Maximize for a full-screen pass.
    [switch]$Maximize
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class SmokeNative {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    // DWMWA_EXTENDED_FRAME_BOUNDS: the visible window, without the invisible resize borders.
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT rect, int size);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
}
"@
$UIA = [System.Windows.Automation.AutomationElement]
$Scope = [System.Windows.Automation.TreeScope]

New-Item -ItemType Directory -Force $Out | Out-Null
$errorLog = Join-Path $env:LOCALAPPDATA 'Boyut\hata.log'
Remove-Item $errorLog -ErrorAction SilentlyContinue

# Selecting a navigation item by automation leaves its tooltip open. A click on the empty middle of the status bar closes it.
function Close-Tooltip {
    $r = New-Object SmokeNative+RECT
    $hwnd = [IntPtr]$script:window.Current.NativeWindowHandle
    [SmokeNative]::SetForegroundWindow($hwnd) | Out-Null
    if ([SmokeNative]::DwmGetWindowAttribute($hwnd, 9, [ref]$r, 16) -ne 0) { return }
    [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point ([int](($r.Left + $r.Right) / 2 + 150)), ($r.Bottom - 14)
    Start-Sleep -Milliseconds 200
    [SmokeNative]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero) # left button down, up
    [SmokeNative]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
}

function Shot([string]$name) {
    Start-Sleep -Milliseconds 700
    Close-Tooltip
    Start-Sleep -Milliseconds 1000
    $hwnd = [IntPtr]$script:window.Current.NativeWindowHandle
    [SmokeNative]::SetForegroundWindow($hwnd) | Out-Null
    $r = New-Object SmokeNative+RECT
    if ([SmokeNative]::DwmGetWindowAttribute($hwnd, 9, [ref]$r, 16) -eq 0) {
        $b = New-Object System.Drawing.Rectangle $r.Left, $r.Top, ($r.Right - $r.Left), ($r.Bottom - $r.Top)
    } else {
        $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    }
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
    $bmp.Save((Join-Path $Out "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    Write-Host "  ekran görüntüsü: $name"
}

function Assert-Alive {
    if ($script:app.HasExited) { throw "Boyut kapandı (çıkış kodu $($script:app.ExitCode))." }
    if (Test-Path $errorLog) { Get-Content $errorLog | Write-Host; throw 'Boyut hata.log yazdı.' }
}

function Find([string]$name, [int]$timeoutSeconds = 15) {
    # "#Id" looks an element up by AutomationId (e.g. NavigationView's settings item, whose name is localized by Windows).
    $cond = if ($name.StartsWith('#')) { New-Object System.Windows.Automation.PropertyCondition($UIA::AutomationIdProperty, $name.Substring(1)) }
            else { New-Object System.Windows.Automation.PropertyCondition($UIA::NameProperty, $name) }
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        Assert-Alive
        $found = $script:window.FindAll($Scope::Descendants, $cond)
        foreach ($e in $found) { if (-not $e.Current.IsOffscreen) { return $e } }
        if ($found.Count -gt 0) { return $found[0] }
        Start-Sleep -Milliseconds 500
    }
    throw "Arayüzde bulunamadı: $name"
}

function Activate([string]$name) {
    $e = Find $name
    foreach ($p in @([System.Windows.Automation.SelectionItemPattern]::Pattern, [System.Windows.Automation.InvokePattern]::Pattern,
                     [System.Windows.Automation.ExpandCollapsePattern]::Pattern, [System.Windows.Automation.TogglePattern]::Pattern)) {
        $pattern = $null
        if ($e.TryGetCurrentPattern($p, [ref]$pattern)) {
            switch ($pattern.GetType().Name) {
                'SelectionItemPattern' { $pattern.Select() }
                'InvokePattern' { $pattern.Invoke() }
                'ExpandCollapsePattern' { $pattern.Expand() }
                'TogglePattern' { $pattern.Toggle() }
            }
            Write-Host "› $name"
            return
        }
    }
    throw "Etkinleştirilemedi: $name"
}

function Attach([System.Diagnostics.Process]$process) {
    $script:app = $process
    $null = $process.Handle # keeps ExitCode readable
    $script:window = $null
    $deadline = (Get-Date).AddSeconds(60)
    while (-not $script:window -and (Get-Date) -lt $deadline) {
        Start-Sleep -Seconds 1
        Assert-Alive
        $cond = New-Object System.Windows.Automation.PropertyCondition($UIA::ProcessIdProperty, $script:app.Id)
        $script:window = $UIA::RootElement.FindFirst($Scope::Children, $cond)
    }
    if (-not $script:window) { throw 'Boyut penceresi açılmadı.' }
}

# A second start hands its folder to the open window and exits.
# The tree opens when the scan ends: $expected is a name that only then shows up.
function Scan-InOpenWindow([string]$folder, [string]$expected) {
    $second = Start-Process -FilePath $Exe -ArgumentList "`"$folder`"" -PassThru
    if (-not $second.WaitForExit(20000)) { $second.Kill(); throw 'İkinci örnek, açık pencereye devretmedi.' }
    Write-Host "› ikinci örnek: $folder"
    Find $expected 60 | Out-Null
    Start-Sleep -Seconds 1
    Assert-Alive
}

# Presses a button that restarts Boyut and goes on with the new window.
function Restart-With([string]$button) {
    $old = $script:app
    Activate $button
    if (-not $old.WaitForExit(20000)) { throw 'Eski pencere kapanmadı.' }
    $new = Get-Process Boyut -ErrorAction SilentlyContinue | Where-Object Id -ne $old.Id | Select-Object -First 1
    if (-not $new) { throw 'Boyut yeniden başlamadı.' }
    Attach $new
}

function Write-Bytes([string]$path, [int]$megabytes, [int]$seed) {
    New-Item -ItemType Directory -Force (Split-Path $path) | Out-Null
    $bytes = New-Object byte[] ($megabytes * 1MB)
    (New-Object Random $seed).NextBytes($bytes)
    [IO.File]::WriteAllBytes($path, $bytes)
}

# Known settings (Turkish, whatever the machine speaks); the user's own file comes back at the end.
$settings = Join-Path $env:LOCALAPPDATA 'Boyut\settings.json'
$settingsBackup = "$settings.smoke"
New-Item -ItemType Directory -Force (Split-Path $settings) | Out-Null
if (Test-Path $settings) { Move-Item $settings $settingsBackup -Force }
[IO.File]::WriteAllText($settings, '{ "Language": "Turkish" }')
$demo = Join-Path $env:LOCALAPPDATA 'Temp\Boyut örnek' # %TEMP% may be a short 8.3 path
try {

# A bigger desktop when the machine allows it (Windows Server); otherwise keep what we have.
try { Set-DisplayResolution -Width 1920 -Height 1080 -Force -ErrorAction Stop } catch { Write-Host "Çözünürlük değiştirilemedi: $($_.Exception.Message)" }

Write-Host "Başlatılıyor: $Exe `"$Target`""
Attach (Start-Process -FilePath $Exe -ArgumentList "`"$Target`"" -PassThru)
$wp = $null
if ($Maximize -and $script:window.TryGetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern, [ref]$wp)) {
    $wp.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Maximized)
}

# The scan finishes and the tree opens on its own; its details pane has these tabs.
Find 'Harita' 120 | Out-Null
Start-Sleep -Seconds 3
Shot '01-agac-harita'
foreach ($tab in 'İçerik', 'Türler', 'Dosyalar', 'Bilgi') {
    Activate $tab
    Shot ('02-agac-' + $tab)
}
Activate 'Harita'

Activate 'Genişlet'
Activate '2 düzey'
Shot '03-agac-2-duzey'

Activate 'Ayrıntı bölmesi'
Shot '04-agac-bolmesiz'
Activate 'Ayrıntı bölmesi'

foreach ($page in 'Ana sayfa', 'Değişimler', 'Gelişmiş arama', 'Temizlik ve türler', '#SettingsItem') {
    Activate $page
    Start-Sleep -Milliseconds 500
    # Selecting a rail item by automation focuses it and shows its tooltip: move focus into the page.
    $focusable = @{ 'Ana sayfa' = 'Tara'; 'Gelişmiş arama' = 'Arama sorgusu'; 'Temizlik ve türler' = 'Seçilenleri temizle' }[$page]
    if ($focusable) { try { (Find $focusable 5).SetFocus() } catch { } }
    Shot ('05-' + $page.TrimStart('#'))
}

# A query fills the result list
Activate 'Gelişmiş arama'
$query = Find 'Arama sorgusu'
$query.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('*.dll;*.exe size:>20mb')
Write-Host '› sorgu yazıldı'
Start-Sleep -Seconds 2
Shot '05-Gelişmiş arama-sonuçlar'

# The other theme (CI machines run light), then back to the tree
Activate '#SettingsItem'
Activate 'Koyu'
Activate 'Klasör ağacı'
Shot '06-agac-koyu-tema'
Activate '#SettingsItem'
Activate 'Sistem ayarını kullan'

# Two scans of a folder that changes in between: a real difference and real duplicates
Remove-Item $demo -Recurse -Force -ErrorAction SilentlyContinue
Write-Bytes "$demo\Videolar\tatil.mp4" 48 1
Write-Bytes "$demo\Videolar\doğum günü.mp4" 30 2
Write-Bytes "$demo\Belgeler\sunum.pptx" 12 3
Write-Bytes "$demo\Eski\yedek.zip" 25 4
Write-Bytes "$demo\Web projesi\node_modules\paket\index.js" 9 5
Set-Content "$demo\Web projesi\package.json" '{}'
Scan-InOpenWindow $demo 'Eski'
Copy-Item "$demo\Videolar\tatil.mp4" "$demo\Belgeler\tatil - Kopya.mp4"
Copy-Item "$demo\Belgeler\sunum.pptx" "$demo\Videolar\sunum (1).pptx"
Write-Bytes "$demo\Yeni klasör\oyun kaydı.mkv" 64 6
Remove-Item "$demo\Eski" -Recurse
Scan-InOpenWindow $demo 'Yeni klasör'
Activate 'Değişimler'
Start-Sleep -Seconds 2
Shot '07-degisimler-fark'
Find 'Boyut geçmişi (tıkla: karşılaştır)' | Out-Null
Find 'Yeni klasör' | Out-Null
Activate 'Temizlik ve türler'
Activate 'Kopya dosyalar'
Activate 'Kopyaları bul'
Start-Sleep -Seconds 4
Shot '08-kopyalar'
Find "$demo\Belgeler\tatil - Kopya.mp4" | Out-Null

# English, switched and restarted from the settings page
Activate '#SettingsItem'
Find 'Ayarlar' | Out-Null
Activate 'Dil'
Activate 'English'
(Find 'Dil').GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()
Shot '09-ayarlar-dil'
Restart-With 'Şimdi yeniden başlat'
Shot '10-en-home'
Find 'What shall we analyze?' | Out-Null
Write-Bytes "$demo\Videolar\konser.mkv" 40 7 # so that Changes has a difference to show
Scan-InOpenWindow $demo 'Yeni klasör'
Find 'Map' | Out-Null
Shot '11-en-tree'
foreach ($page in 'Changes', 'Advanced search', 'Cleanup and types', '#SettingsItem') {
    Activate $page
    Start-Sleep -Seconds 1
    $focusable = @{ 'Changes' = 'Difference map'; 'Advanced search' = 'Search query'; 'Cleanup and types' = 'Clean selected' }[$page]
    if ($focusable) { try { (Find $focusable 5).SetFocus() } catch { } }
    Shot ('12-en-' + $page.TrimStart('#'))
}
Find 'Settings' | Out-Null

# The big folder in English: the pictures of the English web page (docs/en) come from here
Scan-InOpenWindow $Target 'dotnet' # large on every CI image, so it is near the top of the list
Shot '14-en-tree-large'
Activate 'Advanced search'
(Find 'Search query').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('*.dll;*.exe size:>20mb')
(Find 'Search query').SetFocus()
Start-Sleep -Seconds 2
Shot '14-en-search-results'
Activate 'Cleanup and types'
Start-Sleep -Seconds 1
try { (Find 'Clean selected' 5).SetFocus() } catch { }
Shot '14-en-cleanup-large'

# CI runs as administrator without UAC prompts; elsewhere someone would have to answer the prompt.
if ($env:CI) {
    Activate '#SettingsItem'
    Restart-With 'Restart Boyut as administrator'
    Find 'What shall we analyze?' | Out-Null
    if ((Find 'What shall we analyze?').Current.IsOffscreen) { throw 'Yeniden başlayan pencere görünmüyor.' }
    Shot '13-en-restarted'
}

Assert-Alive
Write-Host 'Duman testi geçti.' -ForegroundColor Green
$script:app.CloseMainWindow() | Out-Null
if (-not $script:app.WaitForExit(15000)) { $script:app.Kill() }
}
finally {
    if ($script:app -and -not $script:app.HasExited) { $script:app.Kill(); $script:app.WaitForExit(5000) | Out-Null }
    Remove-Item $settings, $demo -Recurse -Force -ErrorAction SilentlyContinue
    if (Test-Path $settingsBackup) { Move-Item $settingsBackup $settings -Force }
}
