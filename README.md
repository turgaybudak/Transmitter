# 🚀 Transmitter

**Transmitter**, .NET 8 tabanlı yüksek performanslı veri export/import sistemidir. SQL Server veritabanları ve dosya sistemleri arasında güvenli, otomatik veri transferi sağlar.

---

## ✨ Temel Özellikler

- **Çoklu Format Desteği**: JSON, CSV, FILE (dosya transferi)
- **Chunk İşleme**: Büyük veri setlerini parçalara bölerek işler
- **MERGE Operasyonu**: INSERT/UPDATE/DELETE ile akıllı veri senkronizasyonu
- **ZIP Şifreleme**: AES-256 ile güvenli sıkıştırma
- **Hash Doğrulama**: SHA-256 ile dosya bütünlüğü kontrolü
- **Cron Zamanlama**: Esnek Quartz.NET tabanlı zamanlama
- **DTC Metadata**: Her export için detaylı metadata (.dtc) dosyası
- **Multi-Target**: Tek import ile birden fazla hedefe veri aktarımı
- **Arşivleme**: Başarılı/Başarısız/Eksik dosyaları otomatik arşivler
- **Parallel/Serial Mod**: İş yüküne göre paralel veya seri işlem

---

## 📋 Gereksinimler

- **.NET 8.0 SDK**
- **SQL Server 2016+** (veritabanı operasyonları için)
- **Windows/Linux** (PowerShell/Bash desteği)

---

## 🚀 Kurulum ve Çalıştırma

```bash
# Projeyi klonlayın
git clone <repository-url>
cd Transmitter

# Bağımlılıkları yükleyin
dotnet restore

# Uygulamayı çalıştırın
dotnet run --project TransmitterConsole/TransmitterConsole.csproj
```

---

## ⚙️ Konfigürasyon Yapısı

### ConnectionStrings

```json
{
  "ConnectionStrings": {
    "SDB": "Server=localhost;Database=SourceDB;User Id=sa;Password=***;TrustServerCertificate=True;",
    "TDB": "Server=localhost;Database=TargetDB;User Id=sa;Password=***;TrustServerCertificate=True;"
  }
}
```

### Export Job Parametreleri

| Parametre | Tip | Zorunlu | Açıklama | Varsayılan |
|-----------|-----|---------|----------|------------|
| `JobName` | string | ✓ | Job benzersiz adı | - |
| `CronExpression` | string | ✓ | Quartz cron ifadesi (ör: `0 */1 * * * ?`) | - |
| `ExportFormat` | string | ✓ | `JSON`, `CSV`, `FILE` | `JSON` |
| `ExportPath` | string | ✓ | Export dosyalarının kaydedileceği dizin | - |
| `Environment` | string | ✓ | Ortam adı (Production, Test, vb.) | - |
| `IsActive` | bool | - | Job aktif mi? | `true` |
| `RunMode` | string | - | `Serial` veya `Parallel` | `Serial` |
| `ChunkSize` | int | - | Chunk başına kayıt sayısı | `1000` |
| `EnableEncryption` | bool | - | ZIP şifreleme aktif mi? | `false` |
| `ZipPassword` | string | - | ZIP şifresi (EnableEncryption=true ise) | - |
| `CompressionLevel` | string | - | `Best`, `Fast`, `Default` | `Best` |
| `DatabaseKey` | string | ✓* | ConnectionStrings'deki key (DB export için) | - |
| `TableName` | string | ✓* | Export edilecek tablo adı (DB export için) | - |
| `FileSourcePath` | string | ✓* | Kaynak dosya dizini (FILE export için) | - |
| `Source` | string | - | Kaynak tanımlayıcı (FILE export için) | - |
| `WhereClause` | string | - | SQL WHERE koşulu (ör: `Status = @Status`) | - |
| `WhereParameters` | object | - | WHERE parametreleri (ör: `{"Status": "Active"}`) | - |
| `ColumnNames` | string[] | - | Export edilecek kolonlar (null ise tümü) | - |
| `QueryTimeoutSeconds` | int | - | SQL sorgu timeout (saniye) | `600` |
| `ConnectionTimeoutSeconds` | int | - | SQL bağlantı timeout (saniye) | `30` |

**\* Not**: DB export için `DatabaseKey` ve `TableName`, FILE export için `FileSourcePath` zorunludur.

### Import Job Parametreleri

| Parametre | Tip | Zorunlu | Açıklama | Varsayılan |
|-----------|-----|---------|----------|------------|
| `JobName` | string | ✓ | Job benzersiz adı | - |
| `ImportPath` | string | ✓ | DTC dosyalarının izleneceği dizin | - |
| `Targets` | array | ✓ | Hedef tablo/dizin listesi (en az 1) | - |
| `CronExpression` | string | ✓ | Quartz cron ifadesi | - |
| `IsActive` | bool | - | Job aktif mi? | `true` |
| `RunMode` | string | - | `Serial` veya `Parallel` | `Serial` |
| `FromTable` | string | - | Kaynak tablo adı (DTC doğrulama için) | - |
| `Source` | string | - | Kaynak tanımlayıcı (FILE import için) | - |
| `PrimaryKeyColumns` | string[] | - | MERGE için primary key kolonları | - |
| `BatchSize` | int | - | Bulk insert batch boyutu | `1000` |
| `TimeoutMinutes` | int | - | DTC timeout süresi (dakika) | `60` |
| `ValidateHashes` | bool | - | Dosya hash'lerini doğrula | `true` |
| `ArchivePath` | string | - | Arşiv dizini (Success/Failed/Incomplete) | - |
| `ZipPassword` | string | - | ZIP şifresi | - |
| `QueryTimeoutSeconds` | int | - | SQL sorgu timeout (saniye) | `600` |
| `ConnectionTimeoutSeconds` | int | - | SQL bağlantı timeout (saniye) | `30` |
| `EnableDeleteOnMerge` | bool | - | MERGE DELETE operasyonu | `false` |
| `TransactionIsolationLevel` | string | - | `ReadCommitted`, `Snapshot`, vb. | `ReadCommitted` |

### Import Target Parametreleri

| Parametre | Tip | Zorunlu | Açıklama |
|-----------|-----|---------|----------|
| `DatabaseKey` | string | ✓* | ConnectionStrings'deki key (DB import için) |
| `TableName` | string | ✓* | Hedef tablo adı (DB import için) |
| `TargetPath` | string | ✓* | Hedef dizin (FILE import için) |

**\* Not**: DB import için `DatabaseKey` ve `TableName`, FILE import için `TargetPath` zorunludur.

---

## 📦 Export Örnekleri

### 1. JSON Export (Veritabanı → JSON)

```json
{
  "ExportJobs": [
    {
      "JobName": "UserJsonExport",
      "DatabaseKey": "SDB",
      "TableName": "User",
      "CronExpression": "0 */1 * * * ?",
      "RunMode": "Serial",
      "ExportPath": "C:\\Exports\\User\\Json",
      "ExportFormat": "JSON",
      "ChunkSize": 50000,
      "IsActive": true,
      "EnableEncryption": true,
      "ZipPassword": "SecurePassword123!",
      "Environment": "Production",
      "CompressionLevel": "Best"
    }
  ]
}
```

**Çıktı Dosyaları:**
```
C:\Exports\User\Json\
├── User_Production_JSON_20241113120000_00001.zip
├── User_Production_JSON_20241113120000_00002.zip
└── User_Production_JSON_20241113120000.dtc
```

**DTC İçeriği:**
```json
{
  "TableName": "User",
  "DatabaseName": "SDB",
  "ExportFormat": "JSON",
  "TotalRecords": 125000,
  "ProcessedRecords": 125000,
  "ChunkCount": 3,
  "Files": [
    {
      "FileName": "User_Production_JSON_20241113120000_00001.zip",
      "Hash": "xK8f...",
      "FileSize": 10485760,
      "CreatedAt": "2024-11-13T12:00:05Z"
    }
  ],
  "EnableEncryption": true,
  "HasPassword": true
}
```

### 2. CSV Export (Veritabanı → CSV)

```json
{
  "ExportJobs": [
    {
      "JobName": "SalesCSVExport",
      "DatabaseKey": "SDB",
      "TableName": "Sales",
      "CronExpression": "0 0 2 * * ?",
      "ExportPath": "C:\\Exports\\Sales",
      "ExportFormat": "CSV",
      "ChunkSize": 100000,
      "WhereClause": "Date >= @StartDate AND Status = @Status",
      "WhereParameters": {
        "StartDate": "2024-01-01",
        "Status": "Active"
      },
      "ColumnNames": ["OrderId", "Date", "Amount", "CustomerName"],
      "IsActive": true,
      "EnableEncryption": false,
      "Environment": "Production",
      "CompressionLevel": "Fast"
    }
  ]
}
```

**Log Örneği:**
```
✓ EXPORT: SalesCSVExport [CSV] → 245678/245678 kayıt (12.3sn)
```

### 3. FILE Export (Dosya → ZIP)

Bir dizindeki dosyaları chunk'lar halinde ZIP'leyip başka dizine taşır.

```json
{
  "ExportJobs": [
    {
      "JobName": "DocumentsFileExport",
      "Source": "User",
      "FileSourcePath": "C:\\SourceDocs",
      "CronExpression": "0 0 3 * * ?",
      "ExportPath": "C:\\Exports\\Documents",
      "ExportFormat": "FILE",
      "ChunkSize": 100,
      "IsActive": true,
      "EnableEncryption": true,
      "ZipPassword": "FileBackup2024!",
      "Environment": "Production",
      "CompressionLevel": "Best"
    }
  ]
}
```

**Nasıl Çalışır:**
1. `FileSourcePath` dizinindeki dosyaları tarar
2. Her chunk'ta (örn: 100 dosya) bir ZIP oluşturur
3. Dosyaları ZIP'e ekler ve kaynak dizinde `_Archived` alt klasörüne taşır
4. DTC metadata dosyası oluşturur

---

## 📥 Import Örnekleri

### 1. JSON Import (JSON → Veritabanı, Tek Hedef)

```json
{
  "ImportJobs": [
    {
      "JobName": "UserImportJob",
      "FromTable": "User",
      "Targets": [
        {
          "DatabaseKey": "TDB",
          "TableName": "User"
        }
      ],
      "ImportPath": "C:\\Imports\\User",
      "RunMode": "Serial",
      "IsActive": true,
      "TimeoutMinutes": 120,
      "ValidateHashes": true,
      "ArchivePath": "C:\\Imports\\Archive",
      "BatchSize": 70000,
      "ZipPassword": "SecurePassword123!"
    }
  ]
}
```

**Nasıl Çalışır:**
1. `ImportPath` dizinindeki `.dtc` dosyalarını izler
2. DTC'de belirtilen ZIP dosyalarını doğrular (hash kontrolü)
3. ZIP'leri açar ve JSON dosyalarını okur
4. `TDB` veritabanındaki `User` tablosuna MERGE yapar
5. Başarılı: `ArchivePath/Success` dizinine taşır

**Log Örneği:**
```
✓ IMPORT: UserImportJob [JSON] → 125000 kayıt (8.5sn)
✓ MERGE: User → Toplam 125000 (+1200 ~123500 -300) [7.2sn]
```

### 2. CSV Import (CSV → Veritabanı, Çoklu Hedef)

```json
{
  "ImportJobs": [
    {
      "JobName": "SalesDataImport",
      "FromTable": "Sales",
      "Targets": [
        {
          "DatabaseKey": "TDB",
          "TableName": "Sales"
        },
        {
          "DatabaseKey": "TDB2",
          "TableName": "SalesBackup"
        }
      ],
      "ImportPath": "C:\\Imports\\Sales",
      "PrimaryKeyColumns": ["OrderId"],
      "BatchSize": 50000,
      "IsActive": true,
      "ArchivePath": "C:\\Imports\\Archive",
      "EnableDeleteOnMerge": false,
      "TransactionIsolationLevel": "ReadCommitted"
    }
  ]
}
```

**Özellikler:**
- Tek import ile 2 farklı veritabanına/tabloya veri aktarır
- `PrimaryKeyColumns` ile MERGE karşılaştırması yapar
- `EnableDeleteOnMerge=false` ile sadece INSERT/UPDATE yapar (DELETE yok)

### 3. FILE Import (ZIP → Dosya Sistemi)

```json
{
  "ImportJobs": [
    {
      "JobName": "FileImportJob",
      "Source": "User",
      "ImportPath": "C:\\Imports\\Files",
      "Targets": [
        {
          "TargetPath": "C:\\FinalDocs"
        },
        {
          "TargetPath": "\\\\Server\\Share\\Backup"
        }
      ],
      "RunMode": "Serial",
      "IsActive": true,
      "TimeoutMinutes": 60,
      "ValidateHashes": true,
      "ArchivePath": "C:\\Imports\\Archive",
      "ZipPassword": "FileBackup2024!"
    }
  ]
}
```

**Nasıl Çalışır:**
1. `ImportPath`'deki DTC dosyasını bulur
2. ZIP dosyalarını açar (şifre ile)
3. Dosyaları 2 farklı hedefe kopyalar (lokal + network path)
4. Başarılı: DTC ve ZIP'leri `ArchivePath/Success`'e taşır

---

## 📊 MERGE Operasyonu

Transmitter, akıllı veri senkronizasyonu için **MERGE** kullanır:

- **INSERT (+)**: Hedefte olmayan kayıtlar eklenir
- **UPDATE (~)**: Hedefte olan ama değişen kayıtlar güncellenir
- **DELETE (-)**: Kaynakta olmayan kayıtlar silinir (opsiyonel)

**Hash Tabanlı Karşılaştırma:**
```sql
-- Her satır için hash hesaplanır
HASHBYTES('SHA2_256', CONCAT(Column1, Column2, ...))

-- Sadece hash değişenler UPDATE edilir (performans)
```

**DELETE Operasyonu:**
```json
{
  "EnableDeleteOnMerge": false  // Varsayılan: false (güvenlik)
}
```

⚠️ **Dikkat**: `EnableDeleteOnMerge=true` deadlock riskini artırır. Yoğun sistemlerde `false` kullanın.

---

## 📅 Cron İfadeleri

Transmitter, Quartz.NET cron formatını kullanır:

`[saniye] [dakika] [saat] [gün] [ay] [haftanın günü] [yıl]`

| Açıklama | Cron İfadesi | Kullanım |
|----------|--------------|----------|
| Her dakika | `0 */1 * * * ?` | Test ve geliştirme |
| Her 5 dakika | `0 */5 * * * ?` | Sık veri güncellemeleri |
| Her gün 02:00 | `0 0 2 * * ?` | Günlük export |
| Her 6 saatte bir | `0 0 */6 * * ?` | Periyodik senkronizasyon |
| Pazartesi 08:00 | `0 0 8 ? * MON` | Haftalık raporlar |
| Her ayın 1'inde | `0 0 0 1 * ?` | Aylık arşivleme |

**Örnekler:**
- `0 0 0 * * ?` → Her gün gece yarısı
- `0 30 10 * * ?` → Her gün 10:30
- `0 0 12 1 1 ?` → Her yıl 1 Ocak 12:00

---

## 🗂️ DTC (Data Transfer Contract) Metadata

Her export işlemi bir `.dtc` dosyası oluşturur. Bu dosya:
- Export edilen veri hakkında metadata içerir
- Dosya hash'lerini ve boyutlarını tutar
- Import işlemi sırasında doğrulama için kullanılır

**DTC Örneği:**
```json
{
  "TableName": "User",
  "DatabaseName": "SDB",
  "ExportFormat": "JSON",
  "ExportStartTime": "2024-11-13T12:00:00Z",
  "ExportEndTime": "2024-11-13T12:05:30Z",
  "TotalRecords": 250000,
  "ProcessedRecords": 250000,
  "ExportFailedRecords": 0,
  "ChunkCount": 5,
  "Files": [
    {
      "FileName": "User_Production_JSON_20241113120000_00001.zip",
      "Hash": "xK8fY2...",
      "FileSize": 52428800,
      "CreatedAt": "2024-11-13T12:01:00Z"
    }
  ],
  "Environment": "Production",
  "ChunkSize": 50000,
  "EnableEncryption": true,
  "HasPassword": true,
  "CompressionLevel": "Best"
}
```

---

## 📁 Arşivleme Sistemi

Import işlemi sonrası dosyalar otomatik arşivlenir:

```
C:\Imports\Archive\
├── Success\    → Başarıyla import edilen DTC ve ZIP'ler
├── Failed\     → Hatalı import'lar
└── Incomplete\ → Eksik dosyalı import'lar (DTC var ama ZIP eksik)
```

**Arşivleme Akışı:**
1. **Success**: Tüm dosyalar bulundu, hash doğrulandı, import başarılı
2. **Incomplete**: DTC'de belirtilen ZIP dosyalarından bazıları eksik
3. **Failed**: Import sırasında hata oluştu (SQL hatası, network vb.)

---

## ⚡ Performans İpuçları

### Export Optimizasyonu

| Senaryo | Önerilen ChunkSize | CompressionLevel | Açıklama |
|---------|-------------------|------------------|----------|
| Küçük kayıtlar (<1KB) | 50000-100000 | `Fast` | Yüksek kayıt sayısı |
| Orta kayıtlar (1-10KB) | 10000-50000 | `Best` | Dengeli performans |
| Büyük kayıtlar (>10KB) | 1000-5000 | `Best` | Dosya boyutu önemli |
| FILE export | 50-200 dosya | `Best` | Dosya sayısına göre |

### Import Optimizasyonu

| Parametre | Önerilen Değer | Açıklama |
|-----------|---------------|----------|
| `BatchSize` | 50000-100000 | Bulk insert performansı |
| `QueryTimeoutSeconds` | 600-1800 | Büyük tablolar için |
| `EnableDeleteOnMerge` | `false` | Deadlock riskini azaltır |
| `TransactionIsolationLevel` | `ReadCommitted` | Performans/tutarlılık dengesi |
| `ConnectionTimeoutSeconds` | 30-60 | Network gecikmeleri için |

### MERGE Performansı

- **Primary Key**: Tablo primary key'i varsa otomatik kullanılır
- **Index**: MERGE kolonlarında index olmalı
- **Hash Karşılaştırma**: Sadece değişen satırlar UPDATE edilir
- **Batch Size**: Büyük batch'ler daha hızlı ama memory kullanır

---

## 🔒 Güvenlik

### ZIP Şifreleme

```json
{
  "EnableEncryption": true,
  "ZipPassword": "Guclu$ifre123!",
  "CompressionLevel": "Best"
}
```

- **Algoritma**: WinZip AES-256
- **Şifre Karmaşıklığı**: Minimum 12 karakter, özel karakter içermeli
- **Şifre Yönetimi**: Environment variable veya Azure Key Vault kullanın

### Hash Doğrulama

```json
{
  "ValidateHashes": true  // Varsayılan: true
}
```

- **Algoritma**: SHA-256
- **Kontrol**: Her dosya import öncesi doğrulanır
- **Bütünlük**: Dosya değiştirilmişse import başarısız olur

### Connection String Güvenliği

**Öneriler:**
- Şifreleri appsettings.json'da saklamayın
- Azure Key Vault veya Windows Credential Manager kullanın
- SQL Authentication yerine Windows Authentication tercih edin

---

## 🐛 Hata Yönetimi ve Logging

### Log Seviyeleri

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft": "Warning",
      "Quartz": "Information"
    }
  }
}
```

### Log Formatı

**Export Başarılı:**
```
✓ EXPORT: UserJsonExport [JSON] → 125000/125000 kayıt (15.2sn)
```

**Export Başarısız:**
```
✗ Export hatası: UserJsonExport - Connection timeout
```

**Import + MERGE:**
```
✓ IMPORT: UserImportJob [JSON] → 125000 kayıt (8.5sn)
✓ MERGE: User → Toplam 125000 (+1200 ~123500 -300) [7.2sn]
```

**Chunk İşleme:**
```
Chunk 1: User_Production_JSON_20241113120000_00001.zip, 50000 kayıt, 45.23MB
Chunk 2: User_Production_JSON_20241113120000_00002.zip, 50000 kayıt, 46.01MB
```

**Arşivleme Logları:**
```
Dosyalar arşivlendi (Success): User_Production_JSON_20241113120000.dtc, ...
Dosyalar arşivlendi (Failed): Sales_Production_CSV_20241113130000.dtc, ...
Eksik dosyalar: User_Production_JSON_20241113120000_00002.zip
```

---

## 🆘 Sık Sorulan Sorular (SSS)

### Export Sorunları

**S: Export edilirken "Connection timeout" hatası alıyorum?**

C: `ConnectionTimeoutSeconds` ve `QueryTimeoutSeconds` değerlerini artırın:
```json
{
  "ConnectionTimeoutSeconds": 60,
  "QueryTimeoutSeconds": 1800
}
```

**S: ChunkSize nasıl belirlenir?**

C: Kayıt boyutuna göre:
- Küçük kayıtlar: 50000-100000
- Orta kayıtlar: 10000-50000
- Büyük kayıtlar: 1000-5000

**S: FILE export kaynak dosyaları siler mi?**

C: Hayır, sadece `_Archived` alt klasörüne taşır.

### Import Sorunları

**S: "Hash validation başarısız" hatası alıyorum?**

C: Dosya transfer sırasında bozulmuş. `ValidateHashes: false` ile atlatabilirsiniz (önerilmez).

**S: MERGE çok yavaş çalışıyor?**

C:
- `BatchSize` değerini artırın (70000-100000)
- Hedef tabloda primary key/index olduğundan emin olun
- `EnableDeleteOnMerge: false` yapın

**S: Deadlock hatası alıyorum?**

C:
```json
{
  "EnableDeleteOnMerge": false,
  "TransactionIsolationLevel": "ReadCommitted",
  "BatchSize": 50000
}
```

### Genel Sorular

**S: Network path kullanabilir miyim?**

C: Evet, UNC path formatı desteklenir:
```json
{
  "ExportPath": "\\\\Server\\Share\\Exports"
}
```

**S: Birden fazla tabloya aynı anda export yapabilir miyim?**

C: Evet, her tablo için ayrı ExportJob tanımlayın:
```json
{
  "ExportJobs": [
    {
      "JobName": "Table1Export",
      "TableName": "Table1"
    },
    {
      "JobName": "Table2Export",
      "TableName": "Table2"
    }
  ]
}
```

**S: Import sırasında bazı kolonları atlamak istiyorum?**

C: Export'ta `ColumnNames` ile sadece istediğiniz kolonları export edin.

**S: Cron expression test edebilir miyim?**

C: [Cron Expression Descriptor](https://www.freeformatter.com/cron-expression-generator-quartz.html) kullanın.

---

## 📚 Teknik Detaylar

### Kullanılan Teknolojiler

- **.NET 8.0**: Ana framework
- **Quartz.NET**: Job zamanlama
- **Microsoft.Data.SqlClient**: SQL Server bağlantısı
- **DotNetZip (Ionic.Zip)**: ZIP sıkıştırma ve şifreleme
- **System.Text.Json**: JSON işleme
- **Microsoft.Extensions.Hosting**: Generic Host

### Proje Yapısı

```
Transmitter/
├── TransmitterConsole/              → Ana uygulama
│   ├── Program.cs                   → Entry point
│   └── appsettings.json             → Konfigürasyon
├── JobScheduler/                    → Job yönetimi
│   ├── Jobs/                        → Export/Import job'ları
│   │   ├── GenericExportJob.cs
│   │   └── GenericImportJob.cs
│   ├── Services/                    → Format servisleri
│   │   ├── Export/
│   │   │   ├── JsonExportService.cs
│   │   │   ├── CsvExportService.cs
│   │   │   └── FileExportService.cs
│   │   ├── Import/
│   │   │   ├── JsonImportService.cs
│   │   │   ├── CsvImportService.cs
│   │   │   └── FileImportService.cs
│   │   └── DatabaseService.cs
│   ├── Helpers/
│   │   ├── MergeHelper.cs           → MERGE SQL üretimi
│   │   ├── ZipHelper.cs             → ZIP işlemleri
│   │   ├── DataReaderHelper.cs      → Veri okuma yardımcıları
│   │   └── FileArchiveHelper.cs     → Dosya arşivleme
│   ├── Models/
│   │   ├── Configuration/           → Config modelleri
│   │   ├── Export/                  → Export modelleri
│   │   └── Import/                  → Import modelleri
│   ├── Configuration/
│   │   └── ServiceConfiguration.cs  → DI servisleri
│   └── HostedServices/
│       └── JobSchedulerHostedService.cs → Quartz host
└── README.md
```

### Dependency Injection

Tüm servisler `ServiceConfiguration.cs`'de kayıtlı:

```csharp
builder.Services.AddJobSchedulerServices(builder.Configuration);
```

**Kayıtlı Servisler:**
- `IDatabaseService` → `DatabaseService`
- `IExportFormatService` → `JsonExportService`, `CsvExportService`, `FileExportService`
- `IImportFormatService` → `JsonImportService`, `CsvImportService`, `FileImportService`
- `IJobSchedulerService` → `JobSchedulerService`
- `IHostedService` → `JobSchedulerHostedService`

---

## 📄 Lisans

Bu proje [MIT Lisansı](LICENSE) altında lisanslanmıştır.

---

## 🔗 Faydalı Kaynaklar

- [Quartz.NET Documentation](https://www.quartz-scheduler.net/)
- [.NET 8 Hosting](https://learn.microsoft.com/en-us)
