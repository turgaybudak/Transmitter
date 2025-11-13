using JobScheduler.Interfaces;
using JobScheduler.Models.Configuration;
using JobScheduler.Models.Export;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;
using System.Security.Cryptography;
using System.Text.Json;
using Ionic.Zip;
using Microsoft.Data.SqlClient;
using JobScheduler.Services.Import;

namespace JobScheduler.Jobs
{
    [DisallowConcurrentExecution]
    public class GenericImportJob : IJob
    {
        private readonly ILogger<GenericImportJob> _logger;
        private readonly IServiceProvider _serviceProvider;
        private readonly IConfiguration _configuration;

        public GenericImportJob(
            ILogger<GenericImportJob> logger,
            IServiceProvider serviceProvider,
            IConfiguration configuration)
        {
            _logger = logger;
            _serviceProvider = serviceProvider;
            _configuration = configuration;
        }

        public async Task Execute(IJobExecutionContext context)
        {
            var startTime = DateTime.Now;
            string? dtcFile = null;
            ExportDTC? dtc = null;
            ImportJobConfiguration? jobConfig = null;
            bool isSuccess = false;
            int totalRecords = 0;
            
            try
            {
                var configJson = context.JobDetail.JobDataMap.GetString("JobConfig");
                if (string.IsNullOrEmpty(configJson))
                {
                    _logger.LogError("JobConfig bulunamadı");
                    return;
                }
                
                jobConfig = JsonSerializer.Deserialize<ImportJobConfiguration>(configJson!)
                    ?? throw new InvalidOperationException("Job config deserialize edilemedi");

                if (context.Trigger?.JobDataMap != null && context.Trigger.JobDataMap.ContainsKey("MetadataFile"))
                    dtcFile = context.Trigger.JobDataMap.GetString("MetadataFile");
                else if (context.MergedJobDataMap != null && context.MergedJobDataMap.ContainsKey("MetadataFile"))
                    dtcFile = context.MergedJobDataMap.GetString("MetadataFile");

                if (string.IsNullOrEmpty(dtcFile) || !File.Exists(dtcFile))
                {
                    _logger.LogWarning("DTC bulunamadı");
                    return;
                }

                dtc = await ReadDTCAsync(dtcFile, jobConfig);
                string exportFormat = dtc.ExportFormat?.ToUpper() ?? "JSON";

                var formatServices = _serviceProvider.GetRequiredService<IEnumerable<IImportFormatService>>();
                var formatService = formatServices.FirstOrDefault(s => 
                    s.FormatType.Equals(exportFormat, StringComparison.OrdinalIgnoreCase));

                if (formatService == null)
                    throw new NotSupportedException($"Format desteklenmiyor: {exportFormat}");

                var (extractedFiles, allRecords) = await PrepareDataAsync(dtcFile, dtc, formatService, jobConfig);
                totalRecords = dtc.TotalRecords;

                try
                {
                    foreach (var target in jobConfig.Targets)
                    {
                        await ImportToTargetAsync(target, allRecords, extractedFiles, jobConfig, formatService);
                    }

                    isSuccess = true;
                }
                finally
                {
                    foreach (var file in extractedFiles)
                    {
                        if (file.Contains(Path.GetTempPath()) && File.Exists(file))
                        {
                            try
                            {
                                File.Delete(file);
                                var dir = Path.GetDirectoryName(file);
                                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir) && dir.Contains(Path.GetTempPath()))
                                {
                                    Directory.Delete(dir, true);
                                }
                            }
                            catch (Exception ex)
                            {
                                _logger.LogWarning(ex, "Temp dosya temizlenemedi: {File}", file);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Import hatasi: {Duration}sn", (DateTime.Now - startTime).TotalSeconds);
                throw;
            }
            finally
            {
                if (!string.IsNullOrEmpty(dtcFile) && dtc != null && jobConfig != null)
                {
                    try
                    {
                        if (isSuccess)
                        {
                            await HandlePostImportAsync(dtcFile, dtc, jobConfig);
                        }
                        else
                        {
                            await ArchiveFailedImportAsync(dtcFile, dtc, jobConfig);
                        }
                    }
                    catch (Exception archiveEx)
                    {
                        _logger.LogError(archiveEx, "Arsivleme hatasi");
                    }
                }
            }
        }

        private async Task<ExportDTC> ReadDTCAsync(string dtcFile, ImportJobConfiguration jobConfig)
        {
            var json = await File.ReadAllTextAsync(dtcFile);
            var dtc = JsonSerializer.Deserialize<ExportDTC>(json)
                ?? throw new InvalidOperationException("DTC deserialize edilemedi");

            if (!string.IsNullOrEmpty(jobConfig.FromTable) && 
                !dtc.TableName.Equals(jobConfig.FromTable, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"DTC tablo adi uyumsuz! Beklenen: {jobConfig.FromTable}, Gelen: {dtc.TableName}");
            }

            return dtc;
        }

        private async Task<(List<string> ExtractedFiles, List<Dictionary<string, object>> AllRecords)> PrepareDataAsync(
            string dtcFile,
            ExportDTC dtc,
            IImportFormatService formatService,
            ImportJobConfiguration jobConfig)
        {
            var dtcDir = Path.GetDirectoryName(dtcFile)!;
            var extractedFiles = new List<string>();

            var missingFiles = new List<string>();
            foreach (var fileInfo in dtc.Files)
            {
                var dataFilePath = Path.Combine(dtcDir, fileInfo.FileName);
                if (!File.Exists(dataFilePath))
                {
                    missingFiles.Add(fileInfo.FileName);
                }
            }

            if (missingFiles.Any())
            {
                _logger.LogWarning("Eksik dosyalar: {Files}", string.Join(", ", missingFiles));
                await ArchiveIncompleteImportAsync(dtcFile, dtc, jobConfig);
                throw new FileNotFoundException($"Eksik dosyalar: {string.Join(", ", missingFiles)}");
            }

            foreach (var fileInfo in dtc.Files)
            {
                var dataFilePath = Path.Combine(dtcDir, fileInfo.FileName);

                if (jobConfig.ValidateHashes)
                    await ValidateHashAsync(dataFilePath, fileInfo);

                var extractedFile = await ExtractFileAsync(dataFilePath, dtc, jobConfig);
                extractedFiles.Add(extractedFile);
            }

            if (formatService.FormatType.Equals("FILE", StringComparison.OrdinalIgnoreCase))
                return (extractedFiles, new List<Dictionary<string, object>>());

            var allRecords = await formatService.ReadAllFilesAsync(extractedFiles, CancellationToken.None);
            return (extractedFiles, allRecords);
        }

        private async Task ImportToTargetAsync(
            ImportTarget target,
            List<Dictionary<string, object>> allRecords,
            List<string> extractedFiles,
            ImportJobConfiguration jobConfig,
            IImportFormatService formatService)
        {
            if (formatService.FormatType.Equals("FILE", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(target.TargetPath))
                    throw new InvalidOperationException("FILE import için Target.TargetPath belirtilmeli");

                var fileService = formatService as FileImportService;
                if (fileService != null)
                    await fileService.TransferFilesAsync(extractedFiles, target.TargetPath, jobConfig.ZipPassword, CancellationToken.None);
                return;
            }

            if (string.IsNullOrEmpty(target.DatabaseKey) || string.IsNullOrEmpty(target.TableName))
                throw new InvalidOperationException("DB import için Target.DatabaseKey ve Target.TableName belirtilmeli");

            var baseConnectionString = _configuration.GetConnectionString(target.DatabaseKey)
                ?? throw new InvalidOperationException($"Connection string bulunamadi: {target.DatabaseKey}");

            var connectionString = BuildConnectionString(baseConnectionString, jobConfig);

            await formatService.MergeDataAsync(
                target.TableName,
                allRecords,
                connectionString,
                jobConfig.BatchSize,
                jobConfig.PrimaryKeyColumns,
                CancellationToken.None);
        }

        private static string BuildConnectionString(string baseConnectionString, ImportJobConfiguration config)
        {
            var builder = new SqlConnectionStringBuilder(baseConnectionString)
            {
                ConnectTimeout = config.ConnectionTimeoutSeconds,
                Pooling = true,
                MinPoolSize = 0,
                MaxPoolSize = 100,
                MultipleActiveResultSets = false //Deadlock önleme
            };
            
            var appName = $"Transmitter;DeleteOnMerge={config.EnableDeleteOnMerge};IsolationLevel={config.TransactionIsolationLevel};CommandTimeout={config.QueryTimeoutSeconds}";
            builder.ApplicationName = appName;
            
            return builder.ConnectionString;
        }

        private async Task ValidateHashAsync(string filePath, ExportFileHashInfo fileInfo)
        {
            using var sha256 = SHA256.Create();
            using var stream = File.OpenRead(filePath);
            var hash = await sha256.ComputeHashAsync(stream);
            var calculatedHash = Convert.ToBase64String(hash);

            if (!calculatedHash.Equals(fileInfo.Hash, StringComparison.Ordinal))
                throw new InvalidOperationException($"Hash validation basarisiz: {fileInfo.FileName}");
        }

        private async Task<string> ExtractFileAsync(string filePath, ExportDTC metadata, ImportJobConfiguration jobConfig)
        {
            if (!filePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                return filePath;

            // FILE format için ZIP'i olduğu gibi döndür (FileImportService kendi açar)
            if (metadata.ExportFormat?.Equals("FILE", StringComparison.OrdinalIgnoreCase) == true)
            {
                return filePath;
            }

            var extractPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(extractPath);

            try
            {
                using (var zip = ZipFile.Read(filePath))
                {
                    if (metadata.HasPassword && !string.IsNullOrEmpty(jobConfig.ZipPassword))
                    {
                        zip.Password = jobConfig.ZipPassword;
                    }

                    zip.ExtractAll(extractPath, ExtractExistingFileAction.OverwriteSilently);
                }

                var extractedFile = Directory.GetFiles(extractPath).FirstOrDefault()
                    ?? throw new FileNotFoundException("ZIP içinden dosya çıkarılamadı");

                return extractedFile;
            }
            catch
            {
                if (Directory.Exists(extractPath))
                    Directory.Delete(extractPath, true);
                throw;
            }
        }

        private async Task HandlePostImportAsync(
            string metadataFile,
            ExportDTC metadata,
            ImportJobConfiguration jobConfig)
        {
            var metadataDir = Path.GetDirectoryName(metadataFile)!;
            var filesToHandle = new List<string> { metadataFile };

            foreach (var fileInfo in metadata.Files)
            {
                var dataFile = Path.Combine(metadataDir, fileInfo.FileName);
                if (File.Exists(dataFile))
                    filesToHandle.Add(dataFile);
            }

            if (!string.IsNullOrEmpty(jobConfig.ArchivePath))
            {
                var successArchivePath = Path.Combine(jobConfig.ArchivePath, "Success");
                Directory.CreateDirectory(successArchivePath);

                var archivedFiles = new List<string>();
                var failedFiles = new List<string>();
                
                foreach (var file in filesToHandle)
                {
                    try
                    {
                        var archivePath = Path.Combine(successArchivePath, Path.GetFileName(file));
                        File.Move(file, archivePath, true);
                        archivedFiles.Add(Path.GetFileName(file));
                    }
                    catch (Exception ex)
                    {
                        failedFiles.Add($"{Path.GetFileName(file)} ({ex.Message})");
                    }
                }

                if (archivedFiles.Any())
                {
                    _logger.LogInformation("Dosyalar arsivlendi (Success): {Files}", string.Join(", ", archivedFiles));
                }
                
                if (failedFiles.Any())
                {
                    _logger.LogWarning("Arsivlenemedi: {Files}", string.Join(", ", failedFiles));
                }
            }

            await Task.CompletedTask;
        }

        private async Task ArchiveIncompleteImportAsync(
            string metadataFile,
            ExportDTC metadata,
            ImportJobConfiguration jobConfig)
        {
            if (string.IsNullOrEmpty(jobConfig.ArchivePath))
            {
                _logger.LogWarning("ArchivePath tanimlanmamis, dosyalar kalacak");
                return;
            }

            // Arsiv klas�r� altinda "Incomplete" alt klas�r� olustur
            var incompleteArchivePath = Path.Combine(jobConfig.ArchivePath, "Incomplete");
            Directory.CreateDirectory(incompleteArchivePath);

            var metadataDir = Path.GetDirectoryName(metadataFile)!;
            var filesToArchive = new List<string> { metadataFile };

            // Mevcut olan data dosyalarini da ekle
            foreach (var fileInfo in metadata.Files)
            {
                var dataFile = Path.Combine(metadataDir, fileInfo.FileName);
                if (File.Exists(dataFile))
                    filesToArchive.Add(dataFile);
            }



            var archivedFiles = new List<string>();
            var failedFiles = new List<string>();

            // T�m dosyalari Incomplete klas�r�ne tasi
            foreach (var file in filesToArchive)
            {
                try
                {
                    var archivePath = Path.Combine(incompleteArchivePath, Path.GetFileName(file));
                    File.Move(file, archivePath, true);
                    archivedFiles.Add(Path.GetFileName(file));
                }
                catch (Exception ex)
                {
                    failedFiles.Add($"{Path.GetFileName(file)} ({ex.Message})");
                }
            }

            if (archivedFiles.Any())
            {
                _logger.LogInformation("Dosyalar arsivlendi (Incomplete): {Files}", string.Join(", ", archivedFiles));
            }
            
            if (failedFiles.Any())
            {
                _logger.LogError("Arsivlenemedi (Incomplete): {Files}", string.Join(", ", failedFiles));
            }

            await Task.CompletedTask;
        }

        private async Task ArchiveFailedImportAsync(
            string metadataFile,
            ExportDTC metadata,
            ImportJobConfiguration jobConfig)
        {
            if (string.IsNullOrEmpty(jobConfig.ArchivePath))
            {
                _logger.LogWarning("ArchivePath tanimlanmamis, dosyalar kalacak");
                return;
            }

            // Arsiv klas�r� altinda "Failed" alt klas�r� olustur
            var failedArchivePath = Path.Combine(jobConfig.ArchivePath, "Failed");
            Directory.CreateDirectory(failedArchivePath);

            var metadataDir = Path.GetDirectoryName(metadataFile)!;
            var filesToArchive = new List<string> { metadataFile };

            // Mevcut olan data dosyalarini da ekle
            foreach (var fileInfo in metadata.Files)
            {
                var dataFile = Path.Combine(metadataDir, fileInfo.FileName);
                if (File.Exists(dataFile))
                    filesToArchive.Add(dataFile);
            }



            var archivedFiles = new List<string>();
            var failedFilesArchive = new List<string>();

            // T�m dosyalari Failed klas�r�ne tasi
            foreach (var file in filesToArchive)
            {
                try
                {
                    var archivePath = Path.Combine(failedArchivePath, Path.GetFileName(file));
                    File.Move(file, archivePath, true);
                    archivedFiles.Add(Path.GetFileName(file));
                }
                catch (Exception ex)
                {
                    failedFilesArchive.Add($"{Path.GetFileName(file)} ({ex.Message})");
                }
            }

            if (archivedFiles.Any())
            {
                _logger.LogInformation("Dosyalar arsivlendi (Failed): {Files}", string.Join(", ", archivedFiles));
            }
            
            if (failedFilesArchive.Any())
            {
                _logger.LogError("Arsivlenemedi (Failed): {Files}", string.Join(", ", failedFilesArchive));
            }

            await Task.CompletedTask;
        }
    }
}

