# Membuat installer HanzDeck di artifacts\. Jalankan dari mana saja:
#   powershell -ExecutionPolicy Bypass -File installer\buat.ps1
param([string]$Dotnet = 'C:\Program Files\dotnet\dotnet.exe')
$ErrorActionPreference = 'Stop'
$akar = Split-Path $PSScriptRoot
$hasil = Join-Path $akar 'artifacts'
$program = Join-Path $hasil 'hanzdeck'
$versi = ([xml](Get-Content "$akar\Directory.Build.props" -Raw)).Project.PropertyGroup.Version

# Inno Setup diambil dari NuGet, jadi tidak ada yang dipasang ke komputer ini.
$inno = Join-Path $hasil 'alat\innosetup-7.1.1'
if (-not (Test-Path "$inno\tools\ISCC.exe")) {
    New-Item -ItemType Directory -Force $inno | Out-Null
    $paket = "$inno.zip"
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/7.1.1/tools.innosetup.7.1.1.nupkg' -OutFile $paket -UseBasicParsing
    if ((Get-FileHash $paket -Algorithm SHA512).Hash -ne '9C41B199181E64F9514B963B87B441CE92DDDD40D6F5C5C765532B38A53173BCE5927DF3BEF2EB7BFE856D206528295850FAF26BFE325484BB00621712EE2D6D') { throw 'Paket Inno Setup tidak sesuai dengan yang diharapkan.' }
    Expand-Archive $paket $inno -Force
}

# Hasil lama dihapus supaya berkas yang sudah tidak dipakai tidak ikut terbawa.
if (Test-Path "$program\HanzDeck.exe") { Remove-Item -LiteralPath $program -Recurse -Force }
& $Dotnet publish "$akar\src\Lekuk.App" -c Release -r win-x64 --self-contained -p:PublishReadyToRun=true -o $program -v q --nologo
if ($LASTEXITCODE) { throw 'Penerbitan gagal.' }

& "$inno\tools\ISCC.exe" /Qp "/DVersi=$versi" "/DSumber=$program" "/DHasil=$hasil" "$PSScriptRoot\hanzdeck.iss"
if ($LASTEXITCODE) { throw 'Pembuatan installer gagal.' }
Get-Item "$hasil\HanzDeck-$versi-setup.exe" | ForEach-Object { '{0} ({1:0.0} MB)' -f $_.FullName, ($_.Length / 1MB) }
