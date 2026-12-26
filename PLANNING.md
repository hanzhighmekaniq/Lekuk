# HanzDeck: planning

Notch interaktif untuk Windows. Dulu bernama "Lekuk"; sejak 25 Desember 2026 namanya **HanzDeck**.
Yang tetap memakai nama lama supaya data pengguna tidak hilang: folder data `%LOCALAPPDATA%\Lekuk`, kunci di Credential Manager, catatan di registry, `LEKUK_DATA`, dan nama proyek di kode.
Acuan fitur: `../Catatan fitur Aya Notch.txt` (tinjauan antarmuka Aya Notch v1.3.5, belum semua fungsinya diuji).

Disusun 23 Desember 2026.

## 1. Keputusan

Pemilik proyek menyerahkan pilihan ini kepada Claude. Semuanya masih bisa diubah.

| Hal | Pilihan | Alasan |
| --- | --- | --- |
| Stack | C# + WPF | Banyak fitur butuh akses langsung ke API Windows, tanpa jembatan ke bahasa lain |
| Runtime | .NET 10 LTS | Didukung sampai 14 November 2028 |
| Target | `net10.0-windows10.0.22621.0`, minimum 19041 | Membuka API WinRT dari WPF. Windows 11 diutamakan |
| Data | JSON untuk pengaturan, SQLite untuk data harian | Lokal, tanpa server |
| Identitas | Nama, logo, dan aset sendiri | Aman bila nanti dirilis. Aset Aya tidak disalin |
| AI coding | Claude Code lebih dulu | Punya hooks resmi yang terdokumentasi |
| Keuangan | Pencatatan lokal | Layanan Ayasa terikat akun mereka |
| Fitur Pro | Tidak ada pengunci | Semua fitur terbuka |

Alternatif yang tidak dipilih: **Tauri** (UI bebas, tetapi integrasi Windows harus lewat Rust), **Electron** (lebih berat untuk aplikasi yang selalu aktif), dan **WinUI 3** (jendela transparan berbentuk bebas lebih merepotkan).

## 2. Arsitektur

```
Lekuk.App      WPF: jendela notch, halaman, pengaturan, widget
Lekuk.Core     logika murni tanpa UI: timer, tugas, status AI, model pengaturan
Lekuk.Windows  integrasi OS: media, clipboard, baterai, layar, hotkey
Lekuk.Tests    pengujian Core
```

- `App` memakai `Core` dan `Windows`. `Core` tidak bergantung pada keduanya supaya mudah diuji.
- Setiap halaman notch adalah modul yang bisa dimatikan dan diurutkan. Modul nonaktif tidak menjalankan timer atau polling.
- Data disimpan di `%LOCALAPPDATA%\Lekuk`. API key disimpan terenkripsi, tidak di file pengaturan biasa.

### Animasi dan FPS

- Mode: Otomatis, 30, 60, 120, 144.
- Otomatis membaca refresh rate monitor tempat notch berada, dan turun saat hemat baterai.
- Diterapkan lewat `Timeline.DesiredFrameRate`. Microsoft menyebut nilai ini panduan, **bukan jaminan**, jadi hasilnya harus diukur.
- Laptop pengembangan: panel 144 Hz, Ryzen 7 8845HS, RTX 4050.
- Saat diam tidak ada animasi berjalan.

## 3. Status AI coding

### Cara kerja

Hook memanggil `curl.exe` bawaan Windows di latar belakang (async), yang mengirim event ke Lekuk di `127.0.0.1:47615` dengan token acak. Lekuk hanya mengamati: selalu membalas kosong, tidak pernah menyetujui atau menolak izin.

HTTP hook langsung tidak dipakai karena memunculkan pesan "hook failed" pada tiap alat saat Lekuk ditutup, dan tidak mendukung `SessionStart`. Token disimpan di `%LOCALAPPDATA%\Lekuk\hook-token.txt`, bukan di pengaturan Claude Code.

| Event | Status di notch |
| --- | --- |
| `UserPromptSubmit` | Bekerja |
| `PreToolUse` / `PostToolUse` | Bekerja, dengan nama alat |
| `PermissionRequest` | Menunggu izin |
| `Notification` (`idle_prompt`) | Menunggu balasan |
| `Stop` | Selesai menjawab |
| `StopFailure` | Gagal (galat API) |
| `Interrupt` | Dihentikan |
| `TaskCreated` / `TaskCompleted` | Progres tugas, misalnya 3/7 |
| `SessionEnd` | Sesi ditutup |

### Batasannya

- **Tidak ada persentase progres resmi.** Angka 3/7 hanya muncul bila Claude membuat daftar tugas, dan jumlahnya bisa bertambah di tengah jalan. Selain itu yang tampil adalah status dan lama berjalan.
- Tidak ada event saat izin **disetujui**. Untuk perintah yang lama, status "Perlu izin" bertahan sampai perintahnya selesai.
- Event async bisa tiba sedikit tertukar urutannya; `AiSessions` menoleransi ini.
- `Interrupt` butuh Claude Code 2.1.335 ke atas (terpasang: 2.1.357).
- Bila Lekuk tidak berjalan, koneksi gagal dalam beberapa milidetik di latar belakang dan Claude Code tetap normal.
- Hook ditambahkan ke pengaturan Claude Code hanya setelah pengguna setuju, dengan cadangan dan tombol lepas.
- Isi prompt dan kode tidak disimpan. Hanya nama proyek, nama alat, nomor tugas, dan waktu, semuanya di memori.

Alat lain (Codex, Cursor, Gemini CLI, dan sebagainya) **belum diperiksa**. Tidak akan ditulis "didukung" sebelum integrasinya terbukti.

## 4. Tahapan

Tahap berikutnya dimulai setelah tahap sebelumnya lulus uji. Tahap 0 sampai 5 membentuk versi pertama.

### Tahap 0: setup awal
Solusi, empat proyek, Git, dan aplikasi kosong yang bisa dijalankan.
**Uji:** build tanpa galat, tes lulus, aplikasi terbuka dan tertutup bersih.

### Tahap 1: kerangka notch
Jendela transparan di tengah atas, buka/tutup lewat hover atau klik, animasi, FPS adaptif, ikon tray, satu instance.
**Uji:** ukur FPS pada 60 dan 144 Hz; coba skala 100/125/150%, dua monitor, dan aplikasi layar penuh; area di luar notch tetap bisa diklik; CPU saat diam mendekati nol.

### Tahap 2: pengaturan dan beranda
Penyimpanan pengaturan, tema, menempel/melayang, ukuran, opasitas, tiga slot idle, cincin status, navigasi, beranda.
**Uji:** pengaturan bertahan setelah restart; file rusak kembali ke bawaan tanpa crash.

### Tahap 3: status AI coding
Penerima hook, status per sesi, beberapa sesi bersamaan, pemasang dan pelepas hook.
**Uji:** putar ulang contoh event di tes; sesi Claude Code nyata untuk bekerja, izin, selesai, dan interupsi; matikan Lekuk dan pastikan Claude Code tetap normal.

### Tahap 4: musik dan lirik
Kontrol media Windows, sampul, seek, lirik sinkron LRCLIB, koreksi milidetik, lirik melayang.
**Uji:** Spotify dan pemutar di browser; lagu tanpa lirik; offline; pemutar tanpa dukungan seek.

### Tahap 5: timer dan clipboard
Timer, Pomodoro, stopwatch, rak file, riwayat teks di memori dengan batas item.
**Uji:** timer tetap tepat setelah laptop sleep; mengosongkan rak tidak menghapus file asli; isi yang ditandai rahasia oleh password manager tidak dicatat.

### Tahap 6: harian
Tugas, air minum, pengingat berulang, mode tenang, cuaca, ibadah, keuangan lokal.
**Uji:** pengingat, tunda, dan pergantian hari; jadwal salat dibandingkan dengan sumber resmi untuk beberapa kota.

### Tahap 7: kalender
Tampilan bulan/pekan, impor `.ics`, langganan iCalendar, lalu Google dan Outlook.
**Uji:** acara berulang, zona waktu, acara seharian, token kedaluwarsa.

### Tahap 8: sistem
HUD baterai/volume/kecerahan/jaringan/Caps Lock, Pusat Kontrol, pintasan global, notifikasi Windows, tangkapan layar.
**Uji:** pintasan bentrok memberi pesan jelas; izin ditolak tidak membuat crash.

### Tahap 9: Tanya Aya versi sendiri
Obrolan lewat API key: Claude, OpenAI, Gemini, OpenRouter.
**Uji:** key salah, kuota habis, jaringan putus; key tidak muncul di log.

### Tahap 10: widget, prompter, standby, wallpaper
Galeri widget, prompter TXT/DOCX, standby layar penuh, wallpaper berotasi, pratinjau Spasi, Kamera Warna.
**Uji:** posisi widget bertahan saat monitor dilepas; wallpaper asli bisa dipulihkan.

### Tahap 11: dock dan bar atas
Launcher, grup, magnifikasi, bar atas, Menu Mulai, Stage Manager, opsi sembunyikan taskbar. Diletakkan belakangan karena paling berisiko.
**Uji:** taskbar **selalu** pulih setelah keluar, crash, atau proses dihentikan paksa.

### Tahap 12: rilis
Installer, startup Windows, bahasa, preset, impor/ekspor tata letak, pengenalan awal.
**Uji:** pasang, perbarui, dan hapus di Windows bersih.

## 5. Keterbatasan dan hal yang belum jelas

- Catatan acuan berasal dari melihat antarmuka. Perilaku detail Aya (kurva animasi, jeda hover) belum diketahui, jadi "semirip mungkin" akan disetel dari tangkapan layar atau rekaman bila tersedia.
- Perlu dibuktikan lewat prototipe sebelum dijanjikan: menyembunyikan indikator volume bawaan, hotspot, mode pesawat, cast, dan membaca notifikasi Windows tanpa paket MSIX.
- Google Calendar dan Outlook butuh pendaftaran aplikasi OAuth. Rilis publik mungkin perlu verifikasi dari penyedia.
- Berkas azan, font, dan ikon harus berlisensi jelas.
- Installer tanpa sertifikat penandatanganan bisa memicu peringatan SmartScreen.

## 6. Status

- [x] Planning
- [x] Tahap 0: setup awal (build tanpa peringatan, 15 tes lulus)
- [ ] Tahap 1: kode selesai, uji manual belum lengkap

Hasil ukur Tahap 1 (23 Desember 2026, panel 144 Hz, skala 125%, tersambung listrik):

| Mode | Target | Rata-rata | Jeda P95 | Jeda terburuk |
| --- | --- | --- | --- | --- |
| Otomatis | 144 | 141,1 FPS | 8,1 ms | 32 ms |
| 60 | 60 | 58,9 FPS | 37,7 ms | 45,6 ms |
| 30 | 30 | 31,1 FPS | 52,9 ms | 57,3 ms |

CPU saat diam 0,31% dari satu core, memori 114 MB. Ukur ulang: `HanzDeck.exe --measure <folder>`.
Mode 60 dan 30 rata-ratanya tepat, tetapi jarak antarframe belum merata.

Belum diuji: hover dan klik dengan mouse asli, menu tray, skala 100/150%, dua monitor, monitor 60 Hz. Saat diuji, Aya Notch sedang berjalan dan menutupi posisi yang sama.

- [x] Tahap 2: pengaturan dan beranda (30 tes lulus)

Tahap 2 mencakup pengaturan tersimpan, tema gelap/terang/ikut Windows, warna aksen, menempel/melayang,
tinggi, kepekatan, ukuran, tiga slot idle, cincin baterai, halaman Beranda dan Sistem, serta jendela pengaturan.
Diuji di aplikasi asli: ubah pengaturan, restart, file rusak, dan bersembunyi saat aplikasi layar penuh.

Ditunda karena bergantung pada tahap lain: slot dan cincin untuk tugas dan air (Tahap 6), urutan dan
nonaktif halaman (saat halamannya sudah banyak). Belum dibuat: gradien, pilih monitor, geser posisi,
dan pintasan Beranda yang bisa diubah.

Performa setelah Tahap 2 (panel 144 Hz, laptop sedang dipakai): 127-129 FPS, jeda terburuk 16-20 ms.
Versi Tahap 1 dalam kondisi serupa: 132-136 FPS. CPU saat diam 0-0,2%, dengan satu lonjakan 4% yang tidak berulang.
Pelajaran: penyimpanan JSON di thread tampilan membuat animasi macet sekitar 100 ms; sekarang di latar belakang.
Ukur cepat: `HanzDeck.exe --fps <folder>`. Gambar tampilan: `HanzDeck.exe --snapshot <folder>`.

- [x] Tahap 3: status AI coding (60 tes lulus)

Diuji dengan sesi Claude Code nyata (2.1.357): mulai, bekerja, progres tugas, perlu izin, selesai, dan sesi ditutup;
pemasangan dan pelepasan hook lewat tombol pada folder pengaturan tiruan; Claude Code berjalan normal saat penerima mati.
Belum diuji dengan sesi nyata: interupsi, galat API, pertanyaan pilihan, dan beberapa sesi bersamaan (baru lewat tes otomatis).

- [x] Tahap 4: musik, lirik, dan kerangka halaman (87 tes lulus)

Diuji dengan sesi media Windows sungguhan (audio hening): judul, posisi, jeda, putar, geser posisi, lirik sinkron LRCLIB, dan lirik melayang.
Dua temuan yang diperbaiki: tombol putar bisa mengenai aplikasi lain setelah lagu dijeda, dan posisi melompat balik setelah digeser.
Judul yang tidak tampak seperti lagu (misalnya video media sosial di browser) tidak dikirim ke LRCLIB.
Belum diuji: aplikasi Spotify sungguhan, pemutar tanpa dukungan seek.

- [x] Tahap 5: timer, Pomodoro, stopwatch, rak, clipboard, peringatan, pintasan Beranda (101 tes lulus)

Diuji di aplikasi asli: timer selesai memunculkan pesan, tambah 5 menit, timer lanjut setelah aplikasi dibuka ulang,
teks bertanda rahasia tidak tercatat, klik menyalin ulang, berkas masuk rak, mengosongkan rak tidak menghapus berkas.
Belum diuji: seret dan lepas dengan mouse asli, laptop benar-benar tidur (baru lewat tes otomatis), tempel otomatis ke aplikasi lain.

- [x] Tahap 6: tugas, air minum, pengingat, ibadah, cuaca, keuangan, mode tenang (160 tes lulus)

Data harian disimpan di SQLite (`data.db`). Jadwal dibaca dari kalimat biasa ("rapat besok jam 10 sampai 11").
Cuaca dari Open-Meteo: hanya koordinat kota yang dikirim, paling sering tiap 30 menit, dan hanya bila ada tampilan yang memintanya.
Jadwal salat dihitung di komputer. Dibandingkan dengan jadwal resmi Kemenag untuk Jakarta, Bandung, Batam, Makassar, dan Jayapura
pada empat tanggal: 101 dari 120 waktu persis sama, sisanya selisih 1 menit, kecuali terbit di Bandung yang sampai 2 menit.
Tidak ada rekaman azan bawaan karena soal lisensi; pengguna memilih berkasnya sendiri.
Diuji di aplikasi asli: tambah tugas, pesan tugas dengan tunda, air, pengingat berulang, keuangan, cuaca langsung, dan data bertahan.
Belum diuji: lokasi perangkat, pengingat minum di aplikasi asli (baru lewat tes otomatis).

- [x] Tahap 7: kalender bulan dan pekan, langganan iCalendar, impor .ics (169 tes lulus)

Acara berulang, pengecualian, acara yang dipindah, acara seharian, dan zona waktu (termasuk nama zona ala Windows) diuji otomatis.
Diuji di aplikasi asli dengan kalender hari libur Indonesia dari Google: langganan, pembaruan, tugas di tanggal terpilih, dan penghapusan.
Alamat langganan bisa membuka kalender pribadi, jadi disimpan di Windows Credential Manager. Isi kalendernya tersimpan di folder data.
Google Calendar dan Outlook dipakai lewat tautan iCal pribadi (hanya baca). Masuk langsung lewat OAuth butuh pendaftaran aplikasi
atas nama pemilik proyek, jadi belum dibuat.
Belum diuji: tautan pribadi Google/Outlook sungguhan (butuh akun pemilik).

- [x] Tahap 8: Pusat Kontrol, indikator, pintasan global, tangkapan layar, pencarian, notifikasi Windows (209 tes lulus)

Diuji di aplikasi asli: tombol volume dan Caps Lock tampil di notch; volume dan kecerahan bisa digeser lalu kembali; tangkapan layar
1920 x 1080 tanpa notch di dalamnya; Esc membatalkan; pintasan yang bentrok diberitahukan; notifikasi Windows muncul sekitar 1 detik kemudian.
Performa: rata-rata 129 FPS pada mode otomatis, CPU diam 0,16% satu core, dan 0,47% dengan semua layanan serta notifikasi aktif.

Yang perlu diketahui:
- Indikator volume bawaan Windows hanya bisa dihindari dengan mengambil alih tombol volume. Pilihannya ada di Pengaturan dan mati sejak awal.
  Indikator kecerahan bawaan Windows tidak bisa disembunyikan aplikasi.
- Windows tidak memberi sakelar mode pesawat kepada aplikasi. Modul ini mematikan Wi-Fi dan Bluetooth sekaligus, lalu mengembalikannya.
- Membaca notifikasi butuh sekitar 0,1 detik kerja prosesor, jadi Lekuk hanya membaca saat penghitung perubahan di basis data notifikasi
  Windows bergerak. Isi notifikasi tidak disimpan.
- Pesan bawaan Windows tetap muncul kecuali "Jangan ganggu" dinyalakan di Windows.

Belum diuji: mematikan dan menyalakan Wi-Fi, Bluetooth, dan hotspot sungguhan (akan memutus koneksi pengguna); headset dicabut;
pengisi daya dicabut; kunci, tidur, mulai ulang, dan matikan; memilih area dengan mouse sungguhan; dua monitor.

- [x] Tahap 9: Tanya AI lewat API key untuk Claude, OpenAI, Gemini, dan OpenRouter (268 tes lulus)

Claude memakai SDK resmi Anthropic; OpenAI dan OpenRouter memakai Responses API, Gemini memakai Interactions API. Kunci disimpan di
Windows Credential Manager. Obrolan hanya ada di memori. OpenAI dan Gemini diminta tidak menyimpan percakapan (`store: false`).
Diuji di aplikasi asli dengan server tiruan: kunci salah ditolak, kunci benar tersimpan, jawaban mengalir, tombol berhenti memutus sambungan,
ganti model, pemberitahuan saat notch tertutup, dan server mati. Kunci dan isi obrolan tidak ditemukan di berkas data mana pun.
Balasan untuk kunci palsu dicek ke server asli keempat penyedia; Gemini ternyata membalas kode 400, bukan 401 seperti di dokumentasinya.

Yang perlu diketahui:
- Model bawaan Claude adalah Claude Opus 5.6, yang mewajibkan penyimpanan data 30 hari di Anthropic. Model lain bisa dipilih di halamannya.
- Bila pengaman Claude menolak, permintaan yang sama dicoba dengan model pengganti pilihan Anthropic (`fallbacks: "default"`).

Belum diuji: jawaban dari model sungguhan, karena butuh API key berbayar milik pengguna.

- [x] Tahap 10: widget desktop, catatan, prompter, layar siaga, wallpaper, pratinjau Spasi, Kamera Warna (328 tes lulus)

Widget: 16 jenis dalam empat ukuran, bisa digeser, dirapikan ke kisi, dikunci, diwarnai, dan ditaruh di belakang atau di depan jendela lain.
Catatan di widget dan di halaman Catatan memakai data yang sama. Wallpaper digambar sendiri (gradasi, abstrak, foto, pola) tanpa internet.

Diuji di aplikasi asli: widget berada di bawah semua jendela dan di atas desktop; posisi di luar layar dibetulkan; monitor yang dilepas tetap
diingat; posisi dan isi catatan kembali setelah dijalankan ulang. Wallpaper dipasang lalu dipulihkan, dan keadaan Windows dibandingkan sebelum
dan sesudahnya: berkas, gaya, dan daftar gambar terbaru sama persis. CPU diam 0,00% satu inti setelah menit pertama.

Yang perlu diketahui:
- Memasang wallpaper menggeser daftar "gambar terbaru" di Pengaturan Windows. Lekuk menyimpan daftar itu dan mengembalikannya saat dipulihkan.
- Pembaca PDF Windows memakai Direct3D, dan driver AMD di komputer ini gagal saat dibongkar di akhir proses. Lekuk mengakhiri prosesnya
  sendiri setelah semua data tersimpan.
- Pratinjau Spasi membaca tombol lewat raw input, bukan penangkap tombol global, jadi tidak memperlambat ketikan. Kamera hanya menyala setelah
  diminta dan mati saat halamannya ditinggalkan. Gambarnya tidak disimpan.

Belum diuji: kamera sungguhan; suara Bahasa Indonesia (belum terpasang di komputer ini); widget di monitor kedua.

- [x] Tahap 11: Dock, bar atas, Menu Mulai, Stage Manager, dan taskbar yang bisa disembunyikan (385 tes lulus)

Dock: aplikasi tersemat dan grup, magnifikasi, tiga susunan siap pakai, bentuk melayang atau selebar layar, paket ikon SVG/PNG, profil peramban,
tumpukan Unduhan, Tempat Sampah, dan pemutar musik. Isi awalnya diambil dari taskbar. Bar atas memuat nama dan menu aplikasi klasik.
Menu Mulai punya gaya klasik dan laci; sematan awalnya diambil dari Menu Mulai Windows. Stage Manager memakai gambar jendela yang hanya ada di memori.

Diuji di aplikasi asli:
- Taskbar pulih setelah Lekuk ditutup lewat pesan akhir sesi Windows (1,6 detik), dihentikan paksa (0,8 detik), penjaganya dihentikan, dan keduanya
  dihentikan bersamaan. Pada keadaan terakhir, perintah pemulihan yang dijalankan Windows saat masuk lagi butuh sekitar 20 detik.
- Tempat yang dipesan Dock dan bar atas kembali 0,3 detik setelah Lekuk dihentikan paksa, dan letak ikon desktop tidak berubah.
- Klik ikon, tanda aplikasi berjalan, grup, Menu Mulai dan pencariannya, pengaturan, dan susunan diuji di desktop Windows terpisah yang tidak terlihat.
  Geseran ikon diuji langsung pada penangannya, tanpa mouse.
- CPU diam 0,83% satu inti dengan Dock, bar atas, dan Stage Manager menyala.

Yang perlu diketahui:
- Animasi jendela yang mengecil ke ikon Dock memakai animasi asli Windows. Lekuk hanya menjawab pertanyaan Windows tentang letak ikonnya.
- Menggambar dengan WPF di thread latar membuat jendela tersembunyi yang tidak menjawab Windows, sehingga menutup Lekuk sempat tertahan 5 detik.
  Semua gambar latar kini lewat `Painter`, yang selalu menjawab.
- Ikon tersembunyi (tray) masih uji coba, karena memakai panel milik Windows.
- Bar atas hanya bisa menampilkan menu aplikasi yang memakai menu klasik Windows.

Belum diuji: memulai ulang Explorer sungguhan; monitor kedua; tombol Windows dan animasi mengecil di layar asli.

- [ ] Tahap 12: kode dan installer selesai (506 tes lulus), uji di Windows bersih belum

Pengenalan awal dengan notch contoh dan tur singkat, susunan siap pakai, ekspor/impor tata letak, pencarian pengaturan, mulai saat masuk
Windows, format jam 12/24, notch minimal dan tipis, pilihan layar dan posisi, serta warna sendiri.

Bahasa: Indonesia, Inggris, Melayu, Spanyol, dan Rusia. Arab, Portugis, Turki, dan Polandia belum diterjemahkan, jadi tidak ditawarkan.
Pemilik proyek memutuskan bahasa cukup sampai di sini (24 Desember 2026). Bila berkas terjemahannya ditambahkan ke `src/Lekuk.Core/Bahasa`,
bahasanya muncul sendiri di aplikasi; di `installer/hanzdeck.iss` barisnya perlu ditambahkan lagi.

Installer: Inno Setup, untuk satu pengguna tanpa hak administrator, sekitar 63 MB. Buat ulang:
`powershell -ExecutionPolicy Bypass -File installer\buat.ps1`. Hasilnya `artifacts\HanzDeck-<versi>-setup.exe`, tidak masuk Git. `buat-zip.cmd` membuat ZIP siap kirim, dan `rilis.cmd` mengunggahnya ke GitHub Releases, tempat HanzDeck di komputer lain mencari pembaruan sekali sehari.

Belum diuji: pasang, perbarui, dan hapus di Windows bersih; terjemahan Melayu, Spanyol, dan Rusia oleh penutur aslinya.
Installer belum ditandatangani, jadi SmartScreen bisa memberi peringatan.

### Versi 1.5.0 (26 Desember 2026, 674 tes lulus)

Bug yang diperbaiki:
- Mode tenang juga menahan notch yang membuka sendiri karena status AI.
- Kalender yang gagal diambil dicoba lagi setelah 1, 2, 4, 8, 16, lalu 30 menit, bukan langsung menunggu 30 menit.
- Pengingat awal waktu ibadah sesaat setelah tengah malam sudah berbunyi sebelum harinya berganti.
- Dock tidak lagi menata ulang isinya selagi sedang ditata; dulu ini sekali membuat HanzDeck berhenti saat layarnya berubah.
- Data yang terkunci atau disk yang penuh tidak lagi menghentikan HanzDeck: pengguna diberi tahu, dan data di disk tidak disentuh.
- Pengingat penting yang hilang sebelum dilihat ditandai terlewat: angka di notch tertutup, lonceng di notch terbuka, dan di halaman Notifikasi.

Tambahan:
- Cadangan harian (`Backups`, `BackupService`): satu ZIP per hari di `cadangan` atau folder pilihan, 14 terakhir disimpan, API key tidak ikut.
  Pemulihan disiapkan di folder `pulihkan` dan baru ditukar saat HanzDeck dibuka lagi. Data yang rusak otomatis diganti cadangan terakhir yang utuh.
- Tugas berulang dan pengingat mingguan atau bulanan (`Repeat`): "setiap senin dan kamis", "setiap hari kerja", "setiap tanggal 5", di kelima bahasa.
  Kalender hanya menampilkan jadwal terdekat dari tugas berulang; berikutnya muncul setelah yang ini diselesaikan.
- Riwayat salinan juga mengingat gambar, paling banyak 48 MB dan hanya di memori.
- Persentase unduhan pembaruan di notch dan Pengaturan.
- Gerakan: halaman notch bergeser searah ikonnya, sampul lagu berganti dengan memudar, tugas yang selesai dicoret lalu menutup, widget dan kartu
  Stage Manager muncul dan menutup, serta notch berdenyut saat timer selesai.

Pemeriksa tampilan `data-baru` menguji semua ini di luar layar. Gerak widget diperiksa hanya dengan `LEKUK_TERSEMBUNYI=1`, di desktop Windows terpisah.

Belum diuji: menyalin gambar lewat clipboard sungguhan, FPS gerakan baru di layar asli, dan terhentinya Dock yang lama tidak berhasil diulang.

### Versi 1.5.1 (26 Desember 2026, 674 tes lulus): lebar notch seragam

- Semua halaman, daftar semua halaman, dan kartu peringatan selebar `NotchRules.PanelWidth` (700). Halaman hanya menentukan `PageHeight`; tingginya mengikuti isi.
- Panel di pojok layar (Pusat Kontrol dan Cari dari bar atas) tetap ramping lewat `PageWidth`.
- Ukuran ubin Pusat Kontrol di notch hanya mengubah tingginya. Beranda "Melebar" menjadi "Isi halaman: Lengkap".
- Pemeriksa `periksa` memastikan tidak ada halaman yang lebarnya berbeda.

### Versi 1.5.2 (26 Desember 2026, 684 tes lulus): panel CPU, RAM, GPU, suhu, dan kipas

- Tiap angka di bar atas membuka panelnya sendiri (`LoadPanel`), bukan lagi halaman Sistem yang sama. Halaman itu ada di "Lihat semua".
- Susunannya seragam: angka, grafik satu menit (`LoadHistory`, `LineGraph`), lalu aplikasi penyebabnya (`ProcessLoad`, `AppUse`). RPM dan suhu di dua grafik sejajar, bukan satu grafik berskala ganda.
- Proses hanya dibaca selama panelnya terbuka: sekitar 9 ms tiap 1,5 detik. Proses satu aplikasi dijumlahkan, dan bagian Windows menjadi satu baris.
- Tombol tutup hanya ada pada aplikasi yang punya jendela, bertanya dulu, dan menutup seperti tombol silang. Urutan barisnya diam selama mouse di atasnya.
- Pemeriksa: `dock-beban-gelap`, `dock-beban-terang`, dan `dock-beban-hidup` (proses sungguhan, hanya dengan `LEKUK_TERSEMBUNYI=1`; hasilnya di `beban.txt`).
- Bug diperbaiki: klik ketiga pada ikon Dock tidak membuka lagi jendela yang baru diperkecil (`RunningApps.Active`). Pemeriksanya `dock-klik`.

Belum diuji: menutup aplikasi lewat tombolnya, dan panelnya di layar asli.

## Sumber

- Claude Code hooks: https://code.claude.com/docs/en/hooks
- Dukungan .NET: https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core
- WinRT di aplikasi desktop: https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/winrt-apis-desktop-apps
- Volume: https://learn.microsoft.com/windows/win32/api/endpointvolume/
- Notifikasi: https://learn.microsoft.com/windows/apps/design/shell/tiles-and-notifications/notification-listener
- Penghitung perubahan SQLite WAL: https://www.sqlite.org/walformat.html
- iCal.NET: https://github.com/ical-org/ical.net
- Cuaca dan pencarian kota: https://open-meteo.com/en/docs
- Pembanding jadwal salat (data Kemenag): https://api.myquran.com
- Lirik LRCLIB: https://lrclib.net/docs
- Format clipboard yang dikecualikan: https://learn.microsoft.com/en-us/windows/win32/dataxchg/clipboard-formats
- FPS animasi WPF: https://learn.microsoft.com/en-us/dotnet/api/system.windows.media.animation.timeline.desiredframerate
- SDK C# Anthropic: https://github.com/anthropics/anthropic-sdk-csharp
- OpenAI Responses API: https://developers.openai.com/api/docs/guides/streaming-responses
- Gemini Interactions API: https://ai.google.dev/gemini-api/docs/streaming
- OpenRouter: https://openrouter.ai/docs/api-reference/streaming
- Wallpaper per monitor: https://learn.microsoft.com/windows/win32/api/shobjidl_core/nn-shobjidl_core-idesktopwallpaper
- Raw input: https://learn.microsoft.com/windows/win32/inputdev/about-raw-input
- Pembaca PDF Windows: https://learn.microsoft.com/uwp/api/windows.data.pdf
- Ruang warna OKLab: https://bottosson.github.io/posts/oklab/
- Tempat di tepi layar (appbar): https://learn.microsoft.com/windows/win32/shell/application-desktop-toolbars
- Kabar jendela dari shell: https://learn.microsoft.com/windows/win32/api/winuser/nf-winuser-registershellhookwindow
- Identitas aplikasi pada jendela: https://learn.microsoft.com/windows/win32/api/shellapi/nf-shellapi-shgetpropertystoreforwindow
- Isi Menu Mulai: https://learn.microsoft.com/powershell/module/startlayout/export-startlayout
- Gambar SVG (SharpVectors, BSD-3-Clause): https://github.com/ElinamLLC/SharpVectors
