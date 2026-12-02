# IVA — Türkçe Kişisel Yapay Zekâ Asistanı

IVA, bilgisayarında **tamamen yerel** çalışan, Türkçe konuşan bir asistandır. Sohbet eder, derdini dinler,
konuşmanın bağlamını takip eder ve açık komutla belirli işleri yapar. Kurulumdan sonra sohbet, ses tanıma ve
ses sentezi internet olmadan çalışır; mikrofon kayıtları ve sohbet içeriği harici bir servise gönderilmez.

## Proje Yapısı (.NET 9)

| Proje | Sorumluluk |
|---|---|
| `Iva.Domain` | Temel modeller: sohbet turu (`ChatTurn`), not (`Note`), komut türleri ve izin verilen uygulamalar (`KnownApps`). |
| `Iva.Application` | İş akışı: `AssistantService` (komut mu, sohbet mi?), kural tabanlı `CommandParser`, sistem istemi, servis arayüzleri. |
| `Iva.Infrastructure` | Yerel entegrasyonlar: Ollama (`OllamaAiService`), Whisper.net (`WhisperSpeechToText`), Piper (`PiperTextToSpeech`), JSON not deposu, Windows uygulama başlatıcı, oturum belleği. |
| `Iva.Api` | ASP.NET Core API (`/api/ai/*`, `/api/health`) ve `wwwroot/index.html` sohbet arayüzü. |
| `Iva.Application.Tests` | Komut ayrıştırma, oturum bağlamı ve not kalıcılığı testleri (xUnit). |

## Kullanılan yerel bileşenler

| İş | Bileşen | Lisans | Not |
|---|---|---|---|
| Dil modeli | [Ollama](https://ollama.com) + `gemma3:4b` (varsayılan) | Ollama: MIT · Gemma: Gemma Kullanım Şartları | Gemma 3, Türkçe dahil 140+ dili destekler. 3,3 GB indirme. |
| Konuşma → metin | [Whisper.net](https://github.com/sandrohanea/whisper.net) 1.9.0 + `ggml-small.bin` | MIT (kütüphane ve Whisper modelleri) | Windows x64 CPU çalışma zamanı NuGet paketiyle gelir. ~466 MB model. |
| Metin → ses | [Piper](https://github.com/rhasspy/piper) 2023.11.14-2 Windows sürümü + `tr_TR-fahrettin-medium` | Piper: MIT · Ses: CC0 veri seti | ~63 MB ses modeli. |

> Ücretli API, kredi kartı, abonelik veya deneme kredisi gerekmez. Eski OpenAI entegrasyonu kaldırıldı.
>
> **Gizlilik uyarısı:** Ollama'da sonu `-cloud` ile biten model etiketleri (ör. `gemma3:4b-cloud`) istekleri buluta gönderir. IVA ile bunları kullanma.

### Bilgisayarına göre model seçimi

Önce donanımını öğren (CMD):

```cmd
systeminfo | findstr /C:"Total Physical Memory" /C:"Toplam Fiziksel Bellek"
nvidia-smi
```

| RAM / GPU | `Ollama__Model` | Whisper modeli |
|---|---|---|
| 8 GB RAM, GPU yok | `gemma3:1b` (815 MB, Türkçesi daha zayıf) | `ggml-base.bin` |
| 16 GB RAM veya 4+ GB VRAM | `gemma3:4b` (**varsayılan**) | `ggml-small.bin` (**varsayılan**) |
| 32 GB RAM veya 8+ GB VRAM | `gemma3:12b` (8,1 GB) | `ggml-medium.bin` |

CPU'da ilk yanıt model belleğe yüklenirken 30-90 saniye sürebilir; sonraki yanıtlar daha hızlıdır.

## Kurulum (Windows CMD)

Gerekenler: [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0), Windows 10/11 x64,
[Visual C++ Redistributable x64](https://aka.ms/vs/17/release/vc_redist.x64.exe) (Whisper.net için).
Whisper.net'in CPU çalışma zamanı AVX2 destekli bir işlemci ister.

Tüm modeller ve notlar `%LOCALAPPDATA%\IVA` klasöründe durur (ör. `C:\Users\<ad>\AppData\Local\IVA`).

### 1. Ollama ve dil modeli

```cmd
winget install --id Ollama.Ollama -e
ollama pull gemma3:4b
ollama run gemma3:4b "Merhaba, nasılsın?"
```

`winget` yoksa kurulum dosyasını https://ollama.com/download adresinden indir. Ollama kurulumdan sonra arka planda
`http://localhost:11434` adresinde çalışır.

### 2. Whisper modelini indir

```cmd
mkdir "%LOCALAPPDATA%\IVA\models"
curl -L -o "%LOCALAPPDATA%\IVA\models\ggml-small.bin" https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin
```

Ayrıca "IVA" uyandırma kelimesini hızlı kontrol etmek için küçük modeli indir (~142 MB):

```cmd
curl -L -o "%LOCALAPPDATA%\IVA\models\ggml-base.bin" https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin
```

### 3. Piper'ı indir

```cmd
curl -L -o "%TEMP%\piper_windows_amd64.zip" https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip
tar -xf "%TEMP%\piper_windows_amd64.zip" -C "%LOCALAPPDATA%\IVA"
dir "%LOCALAPPDATA%\IVA\piper\piper.exe"
```

Zip, `piper` adlı bir klasöre açılır (`piper.exe`, DLL'ler ve `espeak-ng-data`). İndirme bağlantısı çalışmazsa
https://github.com/rhasspy/piper/releases/tag/2023.11.14-2 sayfasından `piper_windows_amd64.zip` dosyasını elle indir.

### 4. Türkçe sesi indir

```cmd
mkdir "%LOCALAPPDATA%\IVA\voices"
curl -L -o "%LOCALAPPDATA%\IVA\voices\tr_TR-fahrettin-medium.onnx" https://huggingface.co/rhasspy/piper-voices/resolve/v1.0.0/tr/tr_TR/fahrettin/medium/tr_TR-fahrettin-medium.onnx
curl -L -o "%LOCALAPPDATA%\IVA\voices\tr_TR-fahrettin-medium.onnx.json" https://huggingface.co/rhasspy/piper-voices/resolve/v1.0.0/tr/tr_TR/fahrettin/medium/tr_TR-fahrettin-medium.onnx.json
```

Piper'ı tek başına dene (UTF-8 için önce `chcp 65001`):

```cmd
chcp 65001
echo Merhaba, ben IVA. | "%LOCALAPPDATA%\IVA\piper\piper.exe" --model "%LOCALAPPDATA%\IVA\voices\tr_TR-fahrettin-medium.onnx" --output_file "%TEMP%\iva-deneme.wav"
start "" "%TEMP%\iva-deneme.wav"
```

Alternatif sesler: `tr_TR-fettah-medium`, `tr_TR-dfki-medium`. Bunların lisansı farklıdır; `dfki` sesi CC BY-NC-SA 4.0
(yalnızca ticari olmayan kullanım). Ses değiştirirsen `Piper__VoiceModelPath` ayarını güncelle.

### 5. Derle, test et, çalıştır

```cmd
cd C:\Playground\IVA
dotnet build
dotnet test
dotnet run --project Iva.Api --launch-profile http
```

Tarayıcıda **http://localhost:5028** adresini aç. Sağ üstteki durum satırı eksik bileşenleri gösterir.
Ayrıntılı durum için: http://localhost:5028/api/health

## Ayarlar ve ortam değişkenleri

`Iva.Api/appsettings.json` içinde veya ortam değişkeniyle (`Bölüm__Anahtar`) değiştirilebilir:

| Ortam değişkeni | Varsayılan | Açıklama |
|---|---|---|
| `Ollama__Model` | `gemma3:4b` | Ollama model etiketi |
| `Ollama__BaseUrl` | `http://localhost:11434` | Ollama adresi |
| `Ollama__TimeoutSeconds` | `180` | Yanıt bekleme süresi |
| `Whisper__ModelPath` | `models\ggml-small.bin` | Göreli yollar `%LOCALAPPDATA%\IVA` klasörüne göredir |
| `Piper__ExecutablePath` | `piper\piper.exe` | |
| `Piper__VoiceModelPath` | `voices\tr_TR-fahrettin-medium.onnx` | Yanında `.onnx.json` olmalı |
| `Notes__FilePath` | `notes.json` | Notların saklandığı dosya |
| `IVA_DATA_DIR` | `%LOCALAPPDATA%\IVA` | Tüm verilerin kök klasörü |

Örnek (yalnızca o CMD penceresi için):

```cmd
set Ollama__Model=gemma3:1b
dotnet run --project Iva.Api --launch-profile http
```

## Özellikler

### Yazılı sohbet
- IVA samimi bir Türkçeyle konuşur, derdini anlattığında önce dinler, gerekirse kısa bir takip sorusu sorar.
- Aynı oturumdaki son 20 mesajı hatırlar. Geçmiş yalnızca bellekte tutulur: sayfa yenilenince, "Yeni oturum"a
  basılınca veya uygulama kapanınca silinir.
- Ollama kapalıysa ya da model indirilmemişse ne yapman gerektiğini söyleyen bir hata mesajı gösterir.

### Sesli sohbet ve "IVA" ile uyandırma
- Sayfayı açınca **IVA'yı uyandır**'a bas (tarayıcı mikrofonu ancak bir tıklamayla başlatır).
- Sonra **"IVA, hesap makinesini aç"** gibi tek cümleyle konuşabilirsin. Yalnızca "IVA" dersen kısa bir zil
  çalar ve IVA 8 saniye boyunca sıradaki cümleni dinler. IVA bir soru sorduysa ("…açmamı ister misin?")
  yine 8 saniye "IVA" demeden cevap verebilirsin.
- **"IVA"yı sesine alıştır (önerilir):** Ayarlar → "Sesimi tanıt" → 5 kez "IVA" de. Bundan sonra "IVA" kontrolü
  tamamen tarayıcıda, sesinin parmak izine (MFCC + DTW) bakılarak birkaç milisaniyede yapılır. "IVA" ile
  başlamayan sesler tarayıcıdan **hiç çıkmaz**, Whisper çalışmaz; dış sesler işlemciyi yormaz. Yalnızca
  "IVA"dan sonraki kısım Whisper'a gider. Sesin kaydedilmez; sayısal parmak izleri
  `%LOCALAPPDATA%\IVA\wake-profile.json` dosyasında durur. Çok kolay ya da çok zor uyanıyorsa
  Ayarlar → Hassasiyet'i değiştir (Tanılama açıkken her denemenin skoru geçmiş panelinde görünür).
  Bilinen sınırlar: "IVA" cümlenin **başında** olmalı ("Hey IVA" tanınmaz). "Eva", "Ivan" gibi çok benzeyen
  isimler IVA'yı uyandırabilir; bu durumda IVA sadece cevap verir, izinli liste dışında bir şey yapmaz.
- Ses profili yoksa: Tarayıcı ses seviyesine bakarak konuşma bölümlerini ayırır ve her bölümü yalnızca yerel IVA
  sunucusuna (`/api/ai/listen`) gönderir. Whisper metne çevirir; cümle "IVA" (veya "İva", "Hey IVA") ile
  başlamıyorsa metin hiçbir yere yazılmadan atılır. Hiçbir ses harici bir servise gitmez.
  Tarayıcının hazır ses tanıması (Web Speech API) bilinçli olarak kullanılmadı; Chrome ve Edge sesi buluta gönderir.
- IVA konuşurken mikrofon dinlenmez; böylece kendi sesini duyup tetiklenmez.
- Mikrofon düğmesine veya küreye tıklamak "IVA" demekle aynıdır.
- Ayarlar (sağ üst): "IVA ile uyandır" kapatılırsa yalnızca mikrofon düğmesiyle dinler; sesli yanıt ve zil açılıp kapatılabilir.
- Mikrofon izni verilmezse yazılı sohbet çalışmaya devam eder.
- Not: Odada çok konuşma varsa Whisper her konuşma bölümünü işler ve CPU kullanımı artar. Bu durumda
  "IVA ile uyandır"ı kapatıp mikrofon düğmesini kullanabilirsin.

### Komutlar
| Söyle / yaz | Ne olur |
|---|---|
| "Hesap Makinesi'ni aç" | `C:\Windows\System32\calc.exe` başlatılır |
| "Not al, yarın kargoyu hazırla" | Not `%LOCALAPPDATA%\IVA\notes.json` dosyasına kaydedilir |
| "Son notumu oku" | En son not okunur; IVA kapatılıp açıldıktan sonra da çalışır |

Güvenlik ve davranış:
- Komutlar **kural tabanlı** (`CommandParser`) tanınır. Dil modelinin çıktısı hiçbir zaman komut olarak
  çalıştırılmaz; CMD/PowerShell çağrılmaz. Açılabilen uygulamalar `WindowsAppLauncher` içindeki sabit listededir.
- Soru cümleleri ("Hesap Makinesi'ni nasıl açarım?") eylem değil, açıklama olarak sohbete gider.
- Belirsiz isteklerde ("Hesap makinesi") IVA önce sorar: "Hesap Makinesi'ni açmamı ister misin?" → "Evet" deyince açar.
- "Not al" deyip içerik vermezsen IVA ne not alacağını sorar.
- Eylem başarılıysa IVA bunu söyler; başarısızsa gerçek hatayı bildirir.

## API

| Uç nokta | Açıklama |
|---|---|
| `POST /api/ai/chat` | `{ "sessionId": "…" (isteğe bağlı), "message": "…" }` → `{ sessionId, reply, action, actionSucceeded }` |
| `GET/PUT/DELETE /api/wake/profile` | "IVA" ses profili (MFCC şablonları ve eşik) |
| `POST /api/ai/listen` | multipart: `audio`, `sessionId`, `awake` → `status`: `ignored` / `wake` / `empty` / `reply` (+ yanıt ve ses) |
| `POST /api/ai/voice` | multipart: `audio` (16 kHz mono WAV), `sessionId` → `{ transcript, reply, audioBase64, speechError, … }` |
| `POST /api/ai/speak` | `{ "text": "…" }` → `audio/wav` |
| `DELETE /api/ai/session/{id}` | Oturum geçmişini siler |
| `GET /api/health` | Ollama, Whisper modeli, Piper ve ses dosyasının durumu |

`Iva.Api/Iva.Api.http` dosyası Visual Studio'dan doğrudan istek göndermek için hazır örnekler içerir.

## Test adımları

Otomatik testler (`dotnet test`) şunları doğrular: komut ayrıştırma, soru cümlelerinin komut sayılmaması, belirsiz
istekte onay sorulması, oturum bağlamının modele gitmesi, oturumların birbirinden ayrı olması ve notun "yeniden
başlatma" sonrası okunması. Elle denemek için:

1. **Yazılı sohbet:** Arayüzde "Bugün çok yoruldum, biraz konuşalım" yaz. Ardından "Az önce neden yorgun
   olduğumu söylemiştim, hatırlıyor musun?" ya da "Bunun için ne önerirsin?" gibi önceki mesaja atıf yapan bir cümle yaz.
   IVA ilk mesajı hatırlamalı.
2. **Hata mesajı:** Görev çubuğundan Ollama'yı kapat (veya `taskkill /IM ollama.exe /F`), bir mesaj gönder.
   Ollama'yı başlatman gerektiğini söyleyen bir mesaj görmelisin. `set Ollama__Model=olmayan-model` ile
   çalıştırırsan `ollama pull` öneren mesajı görürsün.
3. **Sesli sohbet:** Konuş → "Bugün çok yoruldum, biraz konuşalım" → Durdur. Algılanan metin ve cevap ekrana
   gelmeli, cevap sesli okunmalı. Tarayıcı mikrofon izni isterse ver. İzni reddedip tekrar dene: hata mesajı
   çıkmalı ve yazılı sohbet çalışmaya devam etmeli.
4. **Uygulama açma:** "Hesap Makinesi'ni aç" (yazılı ve sesli). Hesap Makinesi açılmalı, IVA "Hesap Makinesi'ni açtım." demeli.
5. **Soru komut değildir:** "Hesap Makinesi'ni nasıl açarım?" → Hesap Makinesi **açılmamalı**, IVA açıklama yapmalı.
6. **Not:** "Not al, yarın kargoyu hazırla" → "Not aldım: …". Sonra uygulamayı CMD'de `Ctrl+C` ile kapat,
   tekrar `dotnet run --project Iva.Api --launch-profile http` ile aç, sayfayı yenile ve "Son notumu oku" de.
   Not okunmalı. Dosyayı görmek için: `type "%LOCALAPPDATA%\IVA\notes.json"`

## Hız ayarları

Her yanıtın üstünde süreler görünür: `ses→metin`, `yanıt`, `seslendirme`. Yavaş olan aşamaya göre:

- **ses→metin yavaşsa** daha küçük Whisper modeline geç (Türkçe doğruluğu biraz düşer):
  ```cmd
  curl -L -o "%LOCALAPPDATA%\IVA\models\ggml-base.bin" https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin
  set Whisper__ModelPath=models\ggml-base.bin
  ```
  NVIDIA ekran kartı varsa `Iva.Infrastructure.csproj` içine `Whisper.net.Runtime.Cuda` paketi eklenerek GPU kullanılabilir.
- **yanıt yavaşsa** daha küçük dil modeli kullan: `ollama pull gemma3:1b` ve `set Ollama__Model=gemma3:1b`.
  Yanıt uzunluğu `Ollama__MaxResponseTokens` (varsayılan 200) ile sınırlıdır.
- Modeller uygulama açılırken arka planda belleğe yüklenir (`Ollama__PreloadOnStartup`, `Whisper__PreloadOnStartup`).
  CMD penceresinde "Whisper modeli … ms'de yüklendi" yazısını gördükten sonra ilk denemeyi yap.

## Sorun giderme

- **"Yerel dil modeline ulaşamadım"**: Ollama çalışmıyor. Başlat menüsünden Ollama'yı aç ya da `ollama serve`.
- **"… modeli bilgisayarında bulunamadı"**: `ollama pull gemma3:4b` (veya ayarladığın model).
- **Whisper hatası / DLL yüklenemedi**: Visual C++ Redistributable x64'ü kur. İşlemcin AVX2 desteklemiyorsa
  `Iva.Infrastructure.csproj` içinde `Whisper.net.Runtime` yerine `Whisper.net.Runtime.NoAvx` kullan.
- **Türkçe karakterler seste bozuk**: Piper metni UTF-8 standart girdiden okur; IVA metni UTF-8 gönderir.
  Elle denerken önce `chcp 65001` çalıştır.
- **Mikrofon çalışmıyor**: Sayfayı `http://localhost:5028` adresinden aç (IP adresi değil); tarayıcı yalnızca
  güvenli bağlamda (localhost veya https) mikrofona izin verir. Windows Ayarlar → Gizlilik → Mikrofon iznini kontrol et.
