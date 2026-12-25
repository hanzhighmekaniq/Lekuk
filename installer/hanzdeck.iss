; Installer HanzDeck untuk satu pengguna, tanpa hak administrator. Dibuat lewat buat.ps1, yang mengisi Versi, Sumber, dan Hasil.

[Setup]
AppId={{6B0E2C5D-8F43-4E1C-9C57-3D2A7F10B6E4}
AppName=HanzDeck
AppVersion={#Versi}
AppVerName=HanzDeck {#Versi}
AppPublisher=HanzDeck
VersionInfoVersion={#Versi}
SetupArchitecture=x64
MinVersion=10.0.19041
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\HanzDeck
DisableDirPage=yes
DisableProgramGroupPage=yes
AlwaysShowDirOnReadyPage=yes
SetupMutex=HanzDeck.Setup
; HanzDeck ditutup lewat --tutup di bawah; pilihan ini hanya cadangan bila berkasnya masih dipakai.
; Pemasangan yang dibatalkan di tengah jalan meninggalkan berkas campuran, jadi hanya bisa dibatalkan sebelum mulai.
AllowCancelDuringInstall=no
CloseApplications=yes
RestartApplications=no
UninstallDisplayName=HanzDeck
UninstallDisplayIcon={app}\HanzDeck.exe
SetupIconFile=..\src\Lekuk.App\Aset\hanzdeck.ico
WizardStyle=modern dynamic
WizardImageFile=gambar\samping.png
WizardImageFileDynamicDark=gambar\samping.png
WizardSmallImageFile=gambar\kecil.png
WizardSmallImageFileDynamicDark=gambar\kecil.png
; Selalu ditanyakan: banyak komputer di Indonesia memakai Windows berbahasa Inggris.
ShowLanguageDialog=yes
Compression=lzma2/max
SolidCompression=yes
OutputDir={#Hasil}
OutputBaseFilename=HanzDeck-{#Versi}-setup

[Languages]
Name: "id"; MessagesFile: "bahasa\Indonesian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ms"; MessagesFile: "bahasa\Malaysian.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Messages]
; Halaman pertama sudah halaman siap memasang, jadi tidak ada tombol Kembali seperti yang disebut kalimat bawaannya.
en.ReadyLabel2a=Click Install to continue.
ms.ReadyLabel2a=Klik Pasang untuk meneruskan pemasangan.
ru.ReadyLabel2a=Нажмите «Установить», чтобы продолжить.
es.ReadyLabel2a=Haga clic en Instalar para continuar.
; Terjemahan Indonesia bawaan Inno Setup kaku; kalimat yang paling sering terlihat ditulis ulang.
id.SetupAppTitle=Pasang
id.SetupWindowTitle=Pasang %1
id.UninstallAppTitle=Hapus
id.UninstallAppFullTitle=Hapus %1
id.SelectLanguageTitle=Pilih bahasa
id.SelectLanguageLabel=Bahasa untuk pemasangan ini:
id.ExitSetupTitle=Batalkan pemasangan
id.ExitSetupMessage=HanzDeck belum terpasang. Bila keluar sekarang, tidak ada yang dipasang.%n%nKeluar?
id.WizardReady=Siap memasang
id.ReadyLabel1=[name] siap dipasang di komputer Anda.
id.ReadyLabel2a=Klik Pasang untuk melanjutkan.
id.WizardInstalling=Memasang
id.InstallingLabel=Tunggu sebentar, [name] sedang dipasang.
id.StatusExtractFiles=Menyalin berkas...
id.FinishedHeadingLabel=[name] sudah terpasang
id.FinishedLabel=[name] bisa dibuka kapan saja dari Menu Mulai.
id.FinishedLabelNoIcons=[name] sudah terpasang di komputer Anda.
id.ClickFinish=Klik Selesai untuk menutup jendela ini.
id.ConfirmUninstall=Hapus %1 dari komputer ini?
id.WizardUninstalling=Menghapus
id.UninstallStatusLabel=Tunggu sebentar, %1 sedang dihapus.
id.StatusUninstalling=Menghapus %1...
id.UninstalledAll=%1 sudah dihapus dari komputer Anda.
id.ButtonOK=OK

[CustomMessages]
id.HapusData=Hapus juga data Anda di HanzDeck (tugas, catatan, pengaturan, dan API key)?%n%nPilih Tidak jika Anda berencana memasang HanzDeck lagi.
en.HapusData=Also delete your HanzDeck data (tasks, notes, settings and API keys)?%n%nChoose No if you plan to install HanzDeck again.
ms.HapusData=Padam juga data HanzDeck anda (tugasan, nota, tetapan dan kunci API)?%n%nPilih Tidak jika anda bercadang untuk memasang HanzDeck semula.
ru.HapusData=Удалить также ваши данные HanzDeck (задачи, заметки, настройки и ключи API)?%n%nВыберите «Нет», если собираетесь установить HanzDeck снова.
es.HapusData=¿Eliminar también sus datos de HanzDeck (tareas, notas, configuración y claves de API)?%n%nElija No si piensa volver a instalar HanzDeck.

[InstallDelete]
; Dulu bernama Lekuk; berkas dan pintasan lamanya dibuang saat diperbarui. Lekuk.Core.dll dan Lekuk.Windows.dll masih dipakai:
; bila dihapus di sini lalu pemasangannya gagal, versi yang lama tidak bisa dibuka lagi.
Type: files; Name: "{app}\Lekuk.exe"
Type: files; Name: "{app}\Lekuk.dll"
Type: files; Name: "{app}\Lekuk.deps.json"
Type: files; Name: "{app}\Lekuk.runtimeconfig.json"
Type: files; Name: "{autoprograms}\Lekuk.lnk"

[Files]
Source: "{#Sumber}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\HanzDeck"; Filename: "{app}\HanzDeck.exe"

[Run]
; Bahasa yang dipilih di sini juga menjadi bahasa HanzDeck, kecuali HanzDeck sudah pernah dipakai.
Filename: "{app}\HanzDeck.exe"; Parameters: "--bahasa {language}"; Description: "{cm:LaunchProgram,HanzDeck}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\HanzDeck.exe"; Flags: nowait skipifnotsilent; Check: WasRunning

[Code]
var
  Running, Finished: Boolean;

function WasRunning: Boolean;
begin
  Result := Running;
end;

{ Versi lama menutup dirinya sendiri: datanya tersimpan dan taskbar kembali lebih dulu. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Exe: String;
  Code: Integer;
begin
  Exe := ExpandConstant('{app}\HanzDeck.exe');
  if not FileExists(Exe) then Exe := ExpandConstant('{app}\Lekuk.exe');
  Running := FileExists(Exe) and Exec(Exe, '--tutup', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 2);
  Result := '';
end;

{ Bila pemasangannya gagal, HanzDeck yang tadi ditutup dibuka lagi. }
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then Finished := True;
end;

procedure DeinitializeSetup;
var
  Code: Integer;
begin
  if Running and not Finished then
    Exec(ExpandConstant('{app}\HanzDeck.exe'), '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

{ Yang pernah diubah di luar folder HanzDeck dikembalikan sebelum berkasnya dihapus. }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Args: String;
  Code: Integer;
begin
  if CurUninstallStep <> usUninstall then Exit;
  Args := '--bersihkan';
  if not UninstallSilent and (MsgBox(CustomMessage('HapusData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
    Args := Args + ' --data';
  Exec(ExpandConstant('{app}\HanzDeck.exe'), Args, '', SW_HIDE, ewWaitUntilTerminated, Code);
  { Pembaca kipas dipasang untuk seluruh komputer, jadi Windows meminta izin lagi. Bila ditolak, masih bisa dihapus dari Pengaturan Windows. }
  if not UninstallSilent and RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\HanzDeckSensor') then
    Exec(ExpandConstant('{app}\HanzDeckSensor.exe'), '--hapus', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;
