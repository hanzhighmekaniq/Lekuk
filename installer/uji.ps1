# Menguji pasang, perbarui, dan hapus HanzDeck di akun Windows yang masih bersih. Jangan dijalankan di akun yang memakai HanzDeck.
# Versi 0.9.9 masih bernama Lekuk. Folder data dan catatan di registry tetap memakai nama lama itu.
# Berkas ini sengaja hanya memakai huruf ASCII, karena Windows PowerShell 5.1 membaca berkas tanpa BOM sebagai ANSI.
param(
    [string]$Lama = "$PSScriptRoot\Lekuk-0.9.9-setup.exe",
    [string]$Baru = (Get-ChildItem "$PSScriptRoot\HanzDeck-*-setup.exe" | Sort-Object LastWriteTime | Select-Object -Last 1 -ExpandProperty FullName),
    [string]$Laporan = "$PSScriptRoot\laporan.txt"
)
$ErrorActionPreference = 'Stop'
$versiBaru = [regex]::Match($Baru, '(\d+\.\d+\.\d+)-setup').Groups[1].Value

$program = Join-Path $env:LOCALAPPDATA 'Programs\Lekuk'
$exe = Join-Path $program 'Lekuk.exe'
$data = Join-Path $env:LOCALAPPDATA 'Lekuk'
$pintasan = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Lekuk.lnk'
$hapus = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{6B0E2C5D-8F43-4E1C-9C57-3D2A7F10B6E4}_is1'
$mulai = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$penanda = Join-Path $data 'uji-penanda.txt'
$script:gagal = 0

# Pengaman: uji hapus membuang data Lekuk, jadi berhenti sebelum menyentuh apa pun bila akun ini sudah memakainya.
if ((Test-Path -LiteralPath $data) -or (Test-Path -LiteralPath $program) -or (Test-Path -LiteralPath (Join-Path $env:LOCALAPPDATA 'Programs\HanzDeck')) -or (Test-Path -LiteralPath $hapus)) {
    Write-Host 'BERHENTI: akun ini sudah memakai Lekuk. Jalankan uji ini di akun Windows yang baru.' -ForegroundColor Red
    Write-Host 'Tidak ada yang diubah.'
    exit 3
}

function Tulis([string]$teks, [string]$warna = 'Gray') {
    Write-Host $teks -ForegroundColor $warna
    Add-Content -LiteralPath $Laporan -Value $teks -Encoding UTF8
}
function Periksa([string]$nama, [bool]$benar, [string]$rincian = '') {
    if (-not $benar) { $script:gagal++ }
    $hasil = if ($benar) { 'LULUS' } else { 'GAGAL' }
    $warna = if ($benar) { 'Green' } else { 'Red' }
    $akhir = if ($rincian) { " ($rincian)" } else { '' }
    Tulis "  [$hasil] $nama$akhir" $warna
}
function Tanya([string]$nama, [string]$soal) {
    do { $jawab = (Read-Host "  >> $soal (y/t)").Trim().ToLower() } until ($jawab -in 'y', 't')
    $catatan = ''
    if ($jawab -eq 't') { $catatan = Read-Host '  >> Apa yang terlihat? (boleh dikosongkan)' }
    Periksa "Dilihat: $nama" ($jawab -eq 'y') $catatan
}
function Tunggu([double]$detik, [scriptblock]$sampai) {
    $jam = [Diagnostics.Stopwatch]::StartNew()
    while ($jam.Elapsed.TotalSeconds -lt $detik) { if (& $sampai) { return $true }; Start-Sleep -Milliseconds 300 }
    return [bool](& $sampai)
}
# Hanya Lekuk dari folder pemasangan akun ini; proses milik akun lain tidak ikut terhitung.
function Berjalan { @(Get-Process Lekuk, HanzDeck -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }).Count }
function Versi { if (Test-Path -LiteralPath $exe) { (Get-Item -LiteralPath $exe).VersionInfo.FileVersion -replace '^(\d+\.\d+\.\d+).*$', '$1' } else { 'tidak ada' } }
function Terdaftar { if (Test-Path -LiteralPath $hapus) { (Get-ItemProperty -LiteralPath $hapus).DisplayVersion } else { 'tidak ada' } }
function MulaiOtomatis { (Get-ItemProperty -LiteralPath $mulai -ErrorAction SilentlyContinue).Lekuk }
function JumlahRahasia { @(cmdkey /list | Select-String -SimpleMatch 'Lekuk/').Count }

# Start-Process -Wait juga menunggu Lekuk yang dibuka oleh pemasang, jadi yang ditunggu hanya proses pemasangnya.
function Jalankan([string]$berkas, [string[]]$isi, [int]$menit = 5) {
    $p = if ($isi) { Start-Process -FilePath $berkas -ArgumentList $isi -PassThru } else { Start-Process -FilePath $berkas -PassThru }
    $null = $p.Handle
    if (-not $p.WaitForExit($menit * 60000)) { return 'terlalu lama' }
    return $p.ExitCode
}
function Pasang([string]$berkas, [string]$log) {
    Jalankan $berkas @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/LANG=id', "/LOG=`"$PSScriptRoot\$log`"")
}
function BacaPengaturan {
    $isi = @{}
    $berkas = Join-Path $data 'pengaturan.json'
    if (Test-Path -LiteralPath $berkas) {
        foreach ($p in (Get-Content -LiteralPath $berkas -Raw -Encoding UTF8 | ConvertFrom-Json).PSObject.Properties) { $isi[$p.Name] = ConvertTo-Json $p.Value -Compress -Depth 20 }
    }
    return $isi
}
function Beda($a, $b) { @(@($a.Keys) + @($b.Keys) | Sort-Object -Unique | Where-Object { $a[$_] -ne $b[$_] }) }
function CatatGalat {
    $galat = Join-Path $data 'galat.txt'
    if (Test-Path -LiteralPath $galat) { Periksa 'Tidak ada catatan galat' $false; Tulis (Get-Content -LiteralPath $galat -Raw) }
}
function PeriksaTerhapus([int]$detik = 90) {
    $null = Tunggu $detik { -not (Test-Path -LiteralPath $hapus) -and -not (Test-Path -LiteralPath $program) }
    $sisa = if (Test-Path -LiteralPath $program) { 'sisa: ' + (@(Get-ChildItem -LiteralPath $program -Recurse -File | Select-Object -First 5 -ExpandProperty Name) -join ', ') } else { '' }
    Periksa 'Folder program hilang' (-not (Test-Path -LiteralPath $program)) $sisa
    Periksa 'Tidak terdaftar lagi di daftar aplikasi Windows' ((Terdaftar) -eq 'tidak ada')
    Periksa 'Pintasan Menu Mulai hilang' (-not (Test-Path -LiteralPath $pintasan))
    Periksa 'Tidak lagi mulai bersama Windows' (-not (MulaiOtomatis))
    Periksa 'HanzDeck tidak berjalan lagi' ((Berjalan) -eq 0)
}

Set-Content -LiteralPath $Laporan -Value "Uji pemasang HanzDeck, $(Get-Date -Format 'yyyy-MM-dd HH:mm')" -Encoding UTF8
try {
    $os = Get-CimInstance Win32_OperatingSystem
    Tulis "$($os.Caption) build $($os.BuildNumber), bahasa $((Get-UICulture).Name)"
    foreach ($berkas in $Lama, $Baru) { Tulis "$(Split-Path $berkas -Leaf)  SHA256 $((Get-FileHash -LiteralPath $berkas).Hash.Substring(0, 16))" }

    Tulis "`r`n1. Pasang versi lama (0.9.9)" 'Cyan'
    $kode = Pasang $Lama 'log-1-pasang.txt'
    Periksa 'Pemasang selesai tanpa galat' ($kode -eq 0) "kode $kode"
    if ($kode -ne 0) { throw 'Pemasangan pertama gagal, jadi uji berikutnya tidak bisa dilanjutkan.' }
    Periksa 'Versi program 0.9.9' ((Versi) -eq '0.9.9') (Versi)
    Periksa 'Terdaftar di daftar aplikasi Windows' ((Terdaftar) -eq '0.9.9') (Terdaftar)
    Periksa 'Pintasan ada di Menu Mulai' (Test-Path -LiteralPath $pintasan)

    Tulis "`r`n2. Buka pertama kali" 'Cyan'
    Start-Process -FilePath $exe -ArgumentList '--bahasa', 'id'
    Periksa 'Aplikasi berjalan' (Tunggu 20 { (Berjalan) -gt 0 })
    Write-Host '  Ikuti pengenalannya di layar sampai notch muncul di tengah atas.' -ForegroundColor Yellow
    $null = Read-Host '  >> Setelah notch muncul, klik jendela ini lalu tekan Enter'
    Tanya 'pengenalan tampil dan notch muncul' 'Apakah pengenalannya berjalan baik dan notch muncul?'
    Periksa 'Masih berjalan' ((Berjalan) -gt 0)
    Periksa 'Pengaturan tersimpan' (Tunggu 10 { Test-Path -LiteralPath (Join-Path $data 'pengaturan.json') })

    Tulis "`r`n3. Perbarui ke $versiBaru saat Lekuk sedang berjalan" 'Cyan'
    Set-Content -LiteralPath $penanda -Value 'uji' -Encoding ASCII
    if (-not (Test-Path -LiteralPath $mulai)) { $null = New-Item -Path $mulai }
    Set-ItemProperty -LiteralPath $mulai -Name 'Lekuk' -Value "`"$exe`" --mulai" # sama seperti sakelar di Pengaturan
    Start-Sleep -Seconds 2
    $sebelum = BacaPengaturan
    $kode = Pasang $Baru 'log-2-perbarui.txt'
    $lamaExe = $exe; $lamaPintasan = $pintasan
    $exe = Join-Path $program 'HanzDeck.exe'; $pintasan = Join-Path (Split-Path $pintasan) 'HanzDeck.lnk'
    Periksa 'Pemasang selesai tanpa galat' ($kode -eq 0) "kode $kode"
    Periksa 'Program dan pintasan bernama Lekuk sudah dibuang' (-not (Test-Path -LiteralPath $lamaExe) -and -not (Test-Path -LiteralPath $lamaPintasan) -and (Test-Path -LiteralPath $pintasan))
    Periksa "Versi program $versiBaru" ((Versi) -eq $versiBaru) (Versi)
    Periksa 'Versi di daftar aplikasi Windows ikut berubah' ((Terdaftar) -eq $versiBaru) (Terdaftar)
    Periksa 'HanzDeck terbuka lagi sendiri' (Tunggu 20 { (Berjalan) -gt 0 })
    Start-Sleep -Seconds 5
    $beda = Beda $sebelum (BacaPengaturan)
    Periksa 'Pengaturan tidak berubah' ($sebelum.Count -gt 0 -and $beda.Count -eq 0) ($beda -join ', ')
    Periksa 'Data tidak hilang' (Test-Path -LiteralPath $penanda)
    Periksa 'Tetap mulai bersama Windows' ((MulaiOtomatis) -like '*\HanzDeck.exe*')
    Tanya 'notch muncul lagi setelah diperbarui' 'Apakah notch muncul lagi, tanpa mengulang pengenalan?'

    Tulis "`r`n4. Hapus, data disimpan" 'Cyan'
    $kode = Jalankan (Join-Path $program 'unins000.exe') @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$PSScriptRoot\log-3-hapus.txt`"")
    Periksa 'Penghapus selesai tanpa galat' ($kode -eq 0) "kode $kode"
    PeriksaTerhapus
    Periksa 'Data masih ada' ((Test-Path -LiteralPath $penanda) -and (Test-Path -LiteralPath (Join-Path $data 'pengaturan.json')))

    Tulis "`r`n5. Pasang lagi, lalu hapus beserta datanya" 'Cyan'
    $program = Join-Path $env:LOCALAPPDATA 'Programs\HanzDeck'; $exe = Join-Path $program 'HanzDeck.exe'
    $kode = Pasang $Baru 'log-4-pasang-lagi.txt'
    Periksa 'Pemasang selesai tanpa galat' ($kode -eq 0) "kode $kode"
    Start-Process -FilePath $exe
    Periksa 'Aplikasi berjalan' (Tunggu 20 { (Berjalan) -gt 0 })
    Tanya 'langsung memakai data lama' 'Apakah notch langsung muncul, tanpa mengulang pengenalan?'
    Write-Host '  Jendela penghapus akan muncul. Pilih Ya untuk menghapus, dan Ya lagi untuk menghapus datanya.' -ForegroundColor Yellow
    $null = Read-Host '  >> Tekan Enter untuk membukanya'
    CatatGalat # sebelum ikut terhapus bersama datanya
    $kode = Jalankan (Join-Path $program 'unins000.exe') @("/LOG=`"$PSScriptRoot\log-5-hapus-data.txt`"") 10
    Periksa 'Penghapus selesai tanpa galat' ($kode -eq 0) "kode $kode"
    PeriksaTerhapus 180
    Periksa 'Folder data hilang' (Tunggu 10 { -not (Test-Path -LiteralPath $data) })
    Periksa 'Tidak ada kunci tersisa di Windows Credential Manager' ((JumlahRahasia) -eq 0)
    Tanya 'keadaan setelah dihapus' 'Apakah kalimat di jendela penghapus wajar, dan taskbar serta desktop normal?'
}
catch {
    $script:gagal++
    Tulis "BERHENTI KARENA GALAT: $($_.Exception.Message) (baris $($_.InvocationInfo.ScriptLineNumber))" 'Red'
}
finally {
    CatatGalat
    if ($script:gagal) { Tulis "`r`nHASIL: $($script:gagal) pemeriksaan gagal" 'Red' } else { Tulis "`r`nHASIL: semua lulus" 'Green' }
    Write-Host "Laporan: $Laporan"
}
exit [int]($script:gagal -gt 0)
