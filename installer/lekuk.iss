; Installer Lekuk untuk satu pengguna, tanpa hak administrator. Dibuat lewat buat.ps1, yang mengisi Versi, Sumber, dan Hasil.

[Setup]
AppId={{6B0E2C5D-8F43-4E1C-9C57-3D2A7F10B6E4}
AppName=Lekuk
AppVersion={#Versi}
AppVerName=Lekuk {#Versi}
AppPublisher=Lekuk
VersionInfoVersion={#Versi}
SetupArchitecture=x64
MinVersion=10.0.19041
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Lekuk
DisableDirPage=yes
DisableProgramGroupPage=yes
AlwaysShowDirOnReadyPage=yes
SetupMutex=Lekuk.Setup
; Lekuk ditutup lewat --tutup di bawah; pilihan ini hanya cadangan bila berkasnya masih dipakai.
CloseApplications=yes
RestartApplications=no
UninstallDisplayName=Lekuk
UninstallDisplayIcon={app}\Lekuk.exe
SetupIconFile=..\src\Lekuk.App\Aset\lekuk.ico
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
OutputBaseFilename=Lekuk-{#Versi}-setup

[Languages]
Name: "id"; MessagesFile: "bahasa\Indonesian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ms"; MessagesFile: "bahasa\Malaysian.isl"
Name: "ar"; MessagesFile: "compiler:Languages\Arabic.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "pl"; MessagesFile: "compiler:Languages\Polish.isl"

[Messages]
; Halaman pertama sudah halaman siap memasang, jadi tidak ada tombol Kembali seperti yang disebut kalimat bawaannya.
en.ReadyLabel2a=Click Install to continue.
ms.ReadyLabel2a=Klik Pasang untuk meneruskan pemasangan.
ar.ReadyLabel2a=اضغط على تثبيت للاستمرار في عملية التثبيت.
ru.ReadyLabel2a=Нажмите «Установить», чтобы продолжить.
es.ReadyLabel2a=Haga clic en Instalar para continuar.
pt.ReadyLabel2a=Clique em Instalar para continuar.
tr.ReadyLabel2a=Devam etmek için Kur düğmesine tıklayın.
pl.ReadyLabel2a=Kliknij Instaluj, aby kontynuować.
; Terjemahan Indonesia bawaan Inno Setup kaku; kalimat yang paling sering terlihat ditulis ulang.
id.SetupAppTitle=Pasang
id.SetupWindowTitle=Pasang %1
id.UninstallAppTitle=Hapus
id.UninstallAppFullTitle=Hapus %1
id.SelectLanguageTitle=Pilih bahasa
id.SelectLanguageLabel=Bahasa untuk pemasangan ini:
id.ExitSetupTitle=Batalkan pemasangan
id.ExitSetupMessage=Lekuk belum terpasang. Bila keluar sekarang, tidak ada yang dipasang.%n%nKeluar?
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
id.HapusData=Hapus juga data Anda di Lekuk (tugas, catatan, pengaturan, dan API key)?%n%nPilih Tidak jika Anda berencana memasang Lekuk lagi.
en.HapusData=Also delete your Lekuk data (tasks, notes, settings and API keys)?%n%nChoose No if you plan to install Lekuk again.
ms.HapusData=Padam juga data Lekuk anda (tugasan, nota, tetapan dan kunci API)?%n%nPilih Tidak jika anda bercadang untuk memasang Lekuk semula.
ar.HapusData=هل تريد أيضًا حذف بياناتك في Lekuk (المهام والملاحظات والإعدادات ومفاتيح API)؟%n%nاختر «لا» إذا كنت تنوي تثبيت Lekuk مرة أخرى.
ru.HapusData=Удалить также ваши данные Lekuk (задачи, заметки, настройки и ключи API)?%n%nВыберите «Нет», если собираетесь установить Lekuk снова.
es.HapusData=¿Eliminar también sus datos de Lekuk (tareas, notas, configuración y claves de API)?%n%nElija No si piensa volver a instalar Lekuk.
pt.HapusData=Excluir também seus dados do Lekuk (tarefas, notas, configurações e chaves de API)?%n%nEscolha Não se pretende instalar o Lekuk novamente.
tr.HapusData=Lekuk verileriniz de silinsin mi (görevler, notlar, ayarlar ve API anahtarları)?%n%nLekuk'u yeniden yüklemeyi düşünüyorsanız Hayır'ı seçin.
pl.HapusData=Usunąć także dane programu Lekuk (zadania, notatki, ustawienia i klucze API)?%n%nWybierz Nie, jeśli planujesz ponownie zainstalować Lekuk.

[Files]
Source: "{#Sumber}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Lekuk"; Filename: "{app}\Lekuk.exe"

[Run]
; Bahasa yang dipilih di sini juga menjadi bahasa Lekuk, kecuali Lekuk sudah pernah dipakai.
Filename: "{app}\Lekuk.exe"; Parameters: "--bahasa {language}"; Description: "{cm:LaunchProgram,Lekuk}"; Flags: nowait postinstall skipifsilent
Filename: "{app}\Lekuk.exe"; Flags: nowait skipifnotsilent; Check: WasRunning

[Code]
var
  Running: Boolean;

function WasRunning: Boolean;
begin
  Result := Running;
end;

{ Versi lama menutup dirinya sendiri: datanya tersimpan dan taskbar kembali lebih dulu. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Running := FileExists(ExpandConstant('{app}\Lekuk.exe'))
    and Exec(ExpandConstant('{app}\Lekuk.exe'), '--tutup', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 2);
  Result := '';
end;

{ Yang pernah diubah di luar folder Lekuk dikembalikan sebelum berkasnya dihapus. }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Args: String;
  Code: Integer;
begin
  if CurUninstallStep <> usUninstall then Exit;
  Args := '--bersihkan';
  if not UninstallSilent and (MsgBox(CustomMessage('HapusData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
    Args := Args + ' --data';
  Exec(ExpandConstant('{app}\Lekuk.exe'), Args, '', SW_HIDE, ewWaitUntilTerminated, Code);
end;
