# Membuat installer lalu ZIP siap kirim di artifacts\kirim\. Cara termudah: klik dua kali buat-zip.cmd.
# Berkas ini sengaja hanya memakai huruf ASCII, karena Windows PowerShell 5.1 membaca berkas tanpa BOM sebagai ANSI.
param([string]$Versi, [switch]$Tanya)
$ErrorActionPreference = 'Stop'
$akar = Split-Path $PSScriptRoot
$props = "$akar\Directory.Build.props"
$isi = [IO.File]::ReadAllText($props)
$lama = ([xml]$isi).Project.PropertyGroup.Version

if ($Tanya) { $Versi = (Read-Host "Versi sekarang $lama. Ketik versi baru, atau langsung Enter bila tetap").Trim() }
if (-not $Versi) { $Versi = $lama }
if ($Versi -notmatch '^\d+\.\d+\.\d+$') { throw "Versi harus seperti 1.2.3, bukan '$Versi'." }
if ([version]$Versi -lt [version]$lama) { throw "Versi $Versi lebih lama daripada $lama." }
if ($Versi -ne $lama) { [IO.File]::WriteAllText($props, $isi.Replace("<Version>$lama</Version>", "<Version>$Versi</Version>")) }

Write-Host "Membuat HanzDeck $Versi, sekitar 1-2 menit..."
& "$PSScriptRoot\buat.ps1"

$kirim = "$akar\artifacts\kirim"
New-Item -ItemType Directory -Force $kirim | Out-Null
$petunjuk = "$kirim\Cara pasang.txt"
[IO.File]::WriteAllText($petunjuk, [IO.File]::ReadAllText("$PSScriptRoot\Cara pasang.txt").Replace('{versi}', $Versi), (New-Object Text.UTF8Encoding($true)))
$zip = "$kirim\HanzDeck-$Versi.zip"
Compress-Archive -Path "$akar\artifacts\HanzDeck-$Versi-setup.exe", $petunjuk -DestinationPath $zip -Force
Write-Host "Selesai: $zip" -ForegroundColor Green
if ($Tanya) { explorer.exe "/select,$zip" }
