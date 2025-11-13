using JobScheduler.Interfaces;
using JobScheduler.Base;
using Microsoft.Extensions.Logging;
using Quartz;
using System.Security.Cryptography;
using Ionic.Zip;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;
using JobScheduler.Models.Export;
using JobScheduler.Models.Configuration;

namespace JobScheduler.Jobs
{
    public class GenericExportJob : JobBase<GenericExportJob, ExportDataItem>
    {
        private readonly IDatabaseService _databaseService;
        private readonly IServiceProvider _serviceProvider;
        private ExportJobConfiguration _config = null!;
        private IExportFormatService _formatService = null!;
        private readonly List<ExportFailedRecord> _ExportFailedRecords = new();
        private ExportProcessingStats _stats = new();
        private int _currentChunkIndex = 0;
        private List<ExportDataItem> _currentChunk = new();
        private readonly Dictionary<string, ExportFileHashInfo> _fileHashes = new();
        private readonly List<string> _tempFiles = new();
        private string _exportTimestamp = string.Empty;

        public GenericExportJob(
            ILogger<GenericExportJob> logger,
            IDatabaseService databaseService,
            IServiceProvider serviceProvider)
            : base(logger)
        {
            _databaseService = databaseService ?? throw new ArgumentNullException(nameof(databaseService));
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        }

        protected override async Task InitializeAsync(CancellationToken cancellationToken)
        {
            var context = GetCurrentContext();
            
            if (context?.JobDetail.JobDataMap != null)
            {
                var configJson = context.JobDetail.JobDataMap.GetString("JobConfig");
                if (!string.IsNullOrEmpty(configJson))
                {
                    _config = JsonSerializer.Deserialize<ExportJobConfiguration>(configJson)
                        ?? throw new InvalidOperationException("Job yapılandırması serileştirilemiyor");
                }
            }

            if (_config == null)
                throw new InvalidOperationException("Job yapılandırması bulunamadı");

            ValidateConfiguration();

            RunMode = _config.RunMode.Equals("Parallel", StringComparison.OrdinalIgnoreCase)
                ? RunMode.Parallel
                : RunMode.Serial;

            _formatService = GetFormatService(_config.ExportFormat);
            _stats = new ExportProcessingStats { StartTime = DateTime.Now };
            _exportTimestamp = DateTime.Now.ToString("yyyyMMddHHmmss");

            if (_config.ExportFormat.Equals("FILE", StringComparison.OrdinalIgnoreCase))
            {
                await PerformFileExportAsync(cancellationToken);
            }
        }

        private void ValidateConfiguration()
        {
            if (_config.ExportFormat.Equals("FILE", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(_config.FileSourcePath))
                    throw new InvalidOperationException("FILE export için FileSourcePath belirtilmeli");
                if (string.IsNullOrEmpty(_config.Source))
                    throw new InvalidOperationException("FILE export için Source belirtilmeli");
            }
            else
            {
                if (string.IsNullOrEmpty(_config.DatabaseKey))
                    throw new InvalidOperationException($"{_config.ExportFormat} export için DatabaseKey belirtilmeli");
                if (string.IsNullOrEmpty(_config.TableName))
                    throw new InvalidOperationException($"{_config.ExportFormat} export için TableName belirtilmeli");
            }
        }

        private async Task PerformFileExportAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("FILE export başlıyor - Kaynak: {Source}", _config.FileSourcePath);

            Directory.CreateDirectory(_config.ExportPath);

            var exportName = GetExportName();
            int chunkNumber = 1;
            int totalChunks = 0;
            long totalSize = 0;

            // Kaynak dizindeki dosyalar bitene kadar chunk'lar halinde export et
            while (true)
            {
                var zipFileName = $"{exportName}_{_config.Environment}_FILE_{_exportTimestamp}_{chunkNumber:D5}.zip";
                var zipPath = Path.Combine(_config.ExportPath, zipFileName);

                // Chunk oluştur
                await _formatService.WriteAsync(new List<ExportDataItem>(), zipPath, _config, cancellationToken);

                // ZIP dosyası oluşturulduysa hash'le ve kaydet
                if (File.Exists(zipPath))
                {
                    var fileInfo = new FileInfo(zipPath);
                    _fileHashes[zipFileName] = new ExportFileHashInfo
                    {
                        FileName = zipFileName,
                        Hash = await CalculateFileHashAsync(zipPath, cancellationToken),
                        FileSize = fileInfo.Length,
                        CreatedAt = DateTime.UtcNow
                    };

                    totalSize += fileInfo.Length;
                    totalChunks++;
                    
                    _logger.LogInformation("FILE chunk {Chunk} oluşturuldu: {File} ({Size:F2} MB)", 
                        chunkNumber, 
                        zipFileName,
                        fileInfo.Length / (1024.0 * 1024.0));

                    chunkNumber++;

                    // Kaynak dizinde daha fazla dosya var mı kontrol et
                    var remainingFiles = Directory.GetFiles(_config.FileSourcePath, "*.*", SearchOption.AllDirectories)
                        .Where(f => !f.Contains("_Archived"))
                        .ToList();

                    if (!remainingFiles.Any())
                    {
                        _logger.LogInformation("Kaynak dizinde işlenecek dosya kalmadı, FILE export tamamlandı");
                        break;
                    }

                    _logger.LogInformation("{Count} dosya daha var, sonraki chunk'a geçiliyor...", remainingFiles.Count);
                }
                else
                {
                    // ZIP oluşturulmadıysa (artık dosya yoksa) döngüden çık
                    _logger.LogInformation("Kaynak dizinde dosya bulunamadı, FILE export tamamlandı");
                    break;
                }
            }

            if (totalChunks > 0)
            {
                var dtc = CreateDTC(0, 0, 0, totalChunks);
                var dtcFileName = $"{exportName}_{_config.Environment}_FILE_{_exportTimestamp}.dtc";
                await SaveDTCAsync(dtc, dtcFileName, cancellationToken);

                _logger.LogInformation("FILE export tamamlandı: {ChunkCount} chunk, Toplam: {Size:F2} MB, DTC: {DTC}", 
                    totalChunks, 
                    totalSize / (1024.0 * 1024.0),
                    dtcFileName);
            }
            else
            {
                _logger.LogWarning("Hiç chunk oluşturulmadı, kaynak dizinde dosya bulunamadı");
            }
        }

        private string GetExportName()
        {
            return !string.IsNullOrEmpty(_config.TableName) 
                ? _config.TableName 
                : Path.GetFileName(_config.Source?.TrimEnd('\\', '/')) ?? "FileTransfer";
        }

        private async Task<string> CalculateFileHashAsync(string filePath, CancellationToken cancellationToken)
        {
            using var sha256 = SHA256.Create();
            using var stream = File.OpenRead(filePath);
            var hash = await sha256.ComputeHashAsync(stream, cancellationToken);
            return Convert.ToBase64String(hash);
        }

        protected override async Task<ICollection<ExportDataItem>> GetDataAsync(CancellationToken cancellationToken)
        {
            if (_config.ExportFormat.Equals("FILE", StringComparison.OrdinalIgnoreCase))
                return new List<ExportDataItem>();

            var data = await _databaseService.FetchDataAsync(_config, cancellationToken);
            _stats.TotalRecords = data.Count;
            return data;
        }

        protected override async Task<DoWorkResult> DoWorkAsync(
            ExportDataItem data,
            CancellationToken cancellationToken)
        {
            try
            {
                _currentChunk.Add(data);

                if (_currentChunk.Count >= _config.ChunkSize)
                {
                    await ProcessChunkAsync(cancellationToken);
                }

                _stats.ProcessedRecords++;
                return new DoWorkResult(true);
            }
            catch (Exception ex)
            {
                _stats.ExportFailedRecords++;
                
                _ExportFailedRecords.Add(new ExportFailedRecord
                {
                    RowNumber = data.RowNumber,
                    TableName = data.TableName,
                    Data = data.RowData,
                    ErrorReason = ex.Message,
                    FailureTime = DateTime.UtcNow
                });

                return new DoWorkResult(false, ex.Message);
            }
        }

        protected override async Task<DoWorkResult> FinishingAsync(
            ICollection<ExportDataItem> data,
            CancellationToken cancellationToken)
        {
            try
            {
                if (_currentChunk.Any())
                    await ProcessChunkAsync(cancellationToken);

                await FinalizeExportAsync(cancellationToken);
                _stats.EndTime = DateTime.Now;

                var sourceInfo = _config.ExportFormat.Equals("FILE", StringComparison.OrdinalIgnoreCase)
                    ? _config.Source : _config.TableName;

                _logger.LogInformation("✓ EXPORT: {Job} [{Format}] → {Success}/{Total} kayıt ({Duration:F1}sn){Failed}",
                    _config.JobName,
                    _config.ExportFormat,
                    _stats.ProcessedRecords,
                    _stats.TotalRecords,
                    _stats.Duration.TotalSeconds,
                    _stats.ExportFailedRecords > 0 ? $", {_stats.ExportFailedRecords} hata" : "");

                return new DoWorkResult(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "✗ Export hatası: {Job}", _config.JobName);
                return new DoWorkResult(false, ex.Message);
            }
        }

        protected override async Task CompleteAsync(CancellationToken cancellationToken)
        {
            foreach (var tempFile in _tempFiles.Where(File.Exists))
            {
                try { File.Delete(tempFile); }
                catch { }
            }

            await Task.CompletedTask;
        }

        protected override string GetKey(ExportDataItem data)
        {
            return $"{data.TableName}_{data.RowNumber}";
        }

        private IExportFormatService GetFormatService(string format)
        {
            var formatServices = _serviceProvider.GetRequiredService<IEnumerable<IExportFormatService>>();
            
            return format.ToUpper() switch
            {
                "JSON" => formatServices.First(s => s.FormatType == "JSON"),
                "CSV" => formatServices.First(s => s.FormatType == "CSV"),
                "FILE" => formatServices.First(s => s.FormatType == "FILE"),
                _ => throw new NotSupportedException($"Format desteklenmiyor: {format}")
            };
        }

        private async Task ProcessChunkAsync(CancellationToken cancellationToken)
        {
            if (!_currentChunk.Any()) return;

            _currentChunkIndex++;
            var exportName = GetExportName();
            var extension = _formatService.GetFileExtension();
            var fileName = $"{exportName}_{_config.Environment}_{_config.ExportFormat}_{_exportTimestamp}_{_currentChunkIndex:D5}{extension}";
            var tempFilePath = Path.Combine(Path.GetTempPath(), fileName);

            try
            {
                await _formatService.WriteAsync(_currentChunk, tempFilePath, _config, cancellationToken);

                var finalFilePath = _config.EnableEncryption
                    ? await CreateEncryptedZipAsync(tempFilePath, cancellationToken)
                    : tempFilePath;

                if (_config.EnableEncryption && File.Exists(tempFilePath))
                    File.Delete(tempFilePath);

                var fileInfo = new FileInfo(finalFilePath);
                var finalFileName = Path.GetFileName(finalFilePath);
                
                _fileHashes[finalFileName] = new ExportFileHashInfo
                {
                    FileName = finalFileName,
                    Hash = await CalculateFileHashAsync(finalFilePath, cancellationToken),
                    FileSize = fileInfo.Length,
                    CreatedAt = DateTime.UtcNow
                };

                _tempFiles.Add(finalFilePath);

                _logger.LogInformation(
                    "Chunk {ChunkIndex}: {FileName}, {RecordCount} kayıt, {Size:N2}MB",
                    _currentChunkIndex,
                    finalFileName,
                    _currentChunk.Count,
                    fileInfo.Length / (1024.0 * 1024.0));

                _currentChunk.Clear();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Chunk {ChunkIndex} oluşturulamadı", _currentChunkIndex);
                if (File.Exists(tempFilePath)) File.Delete(tempFilePath);
                throw;
            }
        }

        private async Task<string> CreateEncryptedZipAsync(
            string sourceFilePath,
            CancellationToken cancellationToken)
        {
            var zipFileName = $"{Path.GetFileNameWithoutExtension(sourceFilePath)}.zip";
            var zipPath = Path.Combine(Path.GetTempPath(), zipFileName);

            using (var zip = new Ionic.Zip.ZipFile())
            {
                if (!string.IsNullOrEmpty(_config.ZipPassword))
                {
                    zip.Password = _config.ZipPassword;
                    zip.Encryption = EncryptionAlgorithm.WinZipAes256;
                }

                zip.CompressionLevel = _config.CompressionLevel.ToLower() switch
                {
                    "best" => Ionic.Zlib.CompressionLevel.BestCompression,
                    "fast" => Ionic.Zlib.CompressionLevel.BestSpeed,
                    _ => Ionic.Zlib.CompressionLevel.Default
                };

                zip.AddFile(sourceFilePath, "");
                zip.Comment = $"Oluşturulma: {DateTime.UtcNow:O}, Kayıtlar: {_currentChunk.Count}, Format: {_config.ExportFormat}";
                zip.Save(zipPath);
            }

            return zipPath;
        }

        private async Task FinalizeExportAsync(CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(_config.ExportPath);

            foreach (var tempFile in _tempFiles.Where(File.Exists))
            {
                var targetPath = Path.Combine(_config.ExportPath, Path.GetFileName(tempFile));
                File.Move(tempFile, targetPath, true);
            }

            var dtc = CreateDTC(_stats.TotalRecords, _stats.ProcessedRecords, _stats.ExportFailedRecords, _currentChunkIndex);
            var exportName = GetExportName();
            var dtcFileName = $"{exportName}_{_config.Environment}_{_config.ExportFormat}_{_exportTimestamp}.dtc";
            await SaveDTCAsync(dtc, dtcFileName, cancellationToken);

            _logger.LogInformation("Export finalize edildi - DTC: {File}", dtcFileName);
        }

        private ExportDTC CreateDTC(int totalRecords, int processedRecords, int failedRecords, int chunkCount)
        {
            return new ExportDTC
            {
                TableName = _config.TableName ?? GetExportName(),
                DatabaseName = _config.DatabaseKey ?? _config.Source ?? "FileSource",
                ExportFormat = _config.ExportFormat,
                ExportStartTime = _stats.StartTime,
                ExportEndTime = DateTime.Now,
                TotalRecords = totalRecords,
                ProcessedRecords = processedRecords,
                ExportFailedRecords = failedRecords,
                ChunkCount = chunkCount,
                Files = _fileHashes.Values.ToList(),
                Environment = _config.Environment,
                WhereClause = _config.WhereClause,
                ChunkSize = _config.ChunkSize,
                EnableEncryption = _config.EnableEncryption,
                HasPassword = !string.IsNullOrEmpty(_config.ZipPassword),
                CompressionLevel = _config.CompressionLevel,
                ExportedColumns = _config.ColumnNames
            };
        }

        private async Task SaveDTCAsync(ExportDTC dtc, string fileName, CancellationToken cancellationToken)
        {
            var dtcPath = Path.Combine(_config.ExportPath, fileName);
            await File.WriteAllTextAsync(
                dtcPath,
                JsonSerializer.Serialize(dtc, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                }),
                System.Text.Encoding.UTF8,
                cancellationToken);
        }
    }
}

