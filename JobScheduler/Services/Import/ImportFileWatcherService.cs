using JobScheduler.Base;
using JobScheduler.Jobs;
using JobScheduler.Models.Configuration;
using JobScheduler.Models.Export;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Quartz;
using System.Text.Json;

namespace JobScheduler.Services.Import
{
    public class ImportFileWatcherService : BackgroundService
    {
        private readonly ILogger<ImportFileWatcherService> _logger;
        private readonly IConfiguration _configuration;
        private readonly ISchedulerFactory _schedulerFactory;
        private readonly IServiceProvider _serviceProvider;
        private readonly List<FileSystemWatcher> _watchers = new();
        private readonly JobConfigurations _jobConfigurations;
        private readonly SemaphoreSlim _metadataProcessingLock = new(1, 1);
        private readonly Dictionary<string, SemaphoreSlim> _jobLocks = new();
        private IScheduler? _scheduler;

        public ImportFileWatcherService(
            ILogger<ImportFileWatcherService> logger,
            IConfiguration configuration,
            ISchedulerFactory schedulerFactory,
            IServiceProvider serviceProvider,
            IOptions<JobConfigurations> jobConfigurations)
        {
            _logger = logger;
            _configuration = configuration;
            _schedulerFactory = schedulerFactory;
            _serviceProvider = serviceProvider;
            _jobConfigurations = jobConfigurations?.Value ?? throw new ArgumentNullException(nameof(jobConfigurations));
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _scheduler = await _schedulerFactory.GetScheduler(stoppingToken);
            _scheduler.JobFactory = new JobFactory(_serviceProvider);

            var activeImportJobs = _jobConfigurations.ImportJobs?.Where(j => j.IsActive).ToList();
            if (activeImportJobs == null || !activeImportJobs.Any())
                return;

            foreach (var job in activeImportJobs)
            {
                if (string.IsNullOrEmpty(job.ImportPath))
                    continue;

                if (!Directory.Exists(job.ImportPath))
                    Directory.CreateDirectory(job.ImportPath);

                var watcher = new FileSystemWatcher(job.ImportPath, "*.dtc")
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                    EnableRaisingEvents = true
                };

                watcher.Created += async (sender, e) => await OnMetadataFileDetected(e.FullPath, job, stoppingToken);
                _watchers.Add(watcher);
                
                var tableOrSource = !string.IsNullOrEmpty(job.Source) ? job.Source : job.FromTable;
                var typeLabel = !string.IsNullOrEmpty(job.Source) ? "Source" : "Table";
                _logger.LogInformation("✓ IMPORT WATCHER: {Job} [{Type}] → {Path}",
                    job.JobName, $"{typeLabel}:{tableOrSource}", job.ImportPath);

                var existingFiles = Directory.GetFiles(job.ImportPath, "*.dtc");
                foreach (var file in existingFiles)
                {
                    try { await OnMetadataFileDetected(file, job, CancellationToken.None); }
                    catch (Exception ex) { _logger.LogError(ex, "✗ DTC işleme hatası: {File}", Path.GetFileName(file)); }
                }
            }

            await Task.Delay(Timeout.Infinite, stoppingToken);
        }

        private async Task OnMetadataFileDetected(string metadataFilePath, ImportJobConfiguration jobConfig, CancellationToken cancellationToken)
        {
            // FILE import için Source, DB import için FromTable kullan
            var tableOrSource = !string.IsNullOrEmpty(jobConfig.Source) ? jobConfig.Source : jobConfig.FromTable;
            var jobLockKey = $"{jobConfig.JobName}_{tableOrSource}";
            
            if (!_jobLocks.TryGetValue(jobLockKey, out var jobLock))
            {
                lock (_jobLocks)
                {
                    if (!_jobLocks.TryGetValue(jobLockKey, out jobLock))
                    {
                        jobLock = new SemaphoreSlim(1, 1);
                        _jobLocks[jobLockKey] = jobLock;
                    }
                }
            }

            if (!await jobLock.WaitAsync(0, cancellationToken))
            {
                _logger.LogWarning("Import islemi zaten devam ediyor, DTC atlaniyor: {File}, Job: {Job}", 
                    Path.GetFileName(metadataFilePath), jobConfig.JobName);
                return;
            }

            try
            {
                await Task.Delay(2000, cancellationToken); // Dosya yazilmasi tamamlansin

                if (!File.Exists(metadataFilePath))
                    return;

                // Dosya boşsa veya kilitliyse bekle
                var json = string.Empty;
                var retryCount = 0;
                while (retryCount < 5)
                {
                    try
                    {
                        json = await File.ReadAllTextAsync(metadataFilePath, cancellationToken);
                        if (!string.IsNullOrWhiteSpace(json))
                            break;
                        
                        _logger.LogDebug("DTC dosyası boş, bekleniyor: {File}", Path.GetFileName(metadataFilePath));
                        await Task.Delay(1000, cancellationToken);
                        retryCount++;
                    }
                    catch (IOException)
                    {
                        _logger.LogDebug("DTC dosyası kilitli, bekleniyor: {File}", Path.GetFileName(metadataFilePath));
                        await Task.Delay(1000, cancellationToken);
                        retryCount++;
                    }
                }

                if (string.IsNullOrWhiteSpace(json))
                {
                    _logger.LogError("DTC dosyası okunamadı veya boş, failed klasörüne taşınıyor: {File}", Path.GetFileName(metadataFilePath));
                    MoveToFailed(metadataFilePath, jobConfig);
                    return;
                }

                ExportDTC? metadata = null;
                try
                {
                    metadata = JsonSerializer.Deserialize<ExportDTC>(json);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "DTC parse hatası, failed klasörüne taşınıyor: {File}", Path.GetFileName(metadataFilePath));
                    MoveToFailed(metadataFilePath, jobConfig);
                    return;
                }

                if (metadata == null)
                {
                    _logger.LogError("DTC deserialize null döndü, failed klasörüne taşınıyor: {File}", Path.GetFileName(metadataFilePath));
                    MoveToFailed(metadataFilePath, jobConfig);
                    return;
                }

                // FILE format için FromTable kontrolü yapma, Source kontrolü yap
                var isFileImport = string.IsNullOrEmpty(jobConfig.FromTable) && !string.IsNullOrEmpty(jobConfig.Source);
                var tableMatch = isFileImport 
                    ? metadata.TableName.Equals(jobConfig.Source, StringComparison.OrdinalIgnoreCase)
                    : metadata.TableName.Equals(jobConfig.FromTable, StringComparison.OrdinalIgnoreCase);

                if (!tableMatch)
                    return;

                var allMetadataFiles = Directory.GetFiles(jobConfig.ImportPath, "*.dtc")
                    .Select(f => new { FilePath = f, Metadata = ReadMetadata(f) })
                    .Where(x => x.Metadata != null && 
                        (isFileImport 
                            ? x.Metadata.TableName.Equals(jobConfig.Source, StringComparison.OrdinalIgnoreCase)
                            : x.Metadata.TableName.Equals(jobConfig.FromTable, StringComparison.OrdinalIgnoreCase)))
                    .OrderByDescending(x => x.Metadata!.ExportEndTime)
                    .ToList();

                if (!allMetadataFiles.Any())
                    return;

                var latestMetadata = allMetadataFiles.First();

                foreach (var old in allMetadataFiles.Skip(1))
                {
                    ArchiveMetadataFiles(old.FilePath, old.Metadata!, jobConfig);
                }

                // CronExpression kontrol�
                if (_scheduler == null)
                    return;

                if (!string.IsNullOrEmpty(jobConfig.CronExpression))
                {
                    await ScheduleImportJobAsync(latestMetadata.FilePath, latestMetadata.Metadata!.ExportFormat ?? "JSON", jobConfig, cancellationToken);
                }
                else
                {
                    await TriggerImportJobImmediately(latestMetadata.FilePath, latestMetadata.Metadata!.ExportFormat ?? "JSON", jobConfig, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "DTC isleme hatasi: {File}", metadataFilePath);
            }
            finally
            {
                jobLock.Release();
            }
        }

        private ExportDTC? ReadMetadata(string filePath)
        {
            try
            {
                var json = File.ReadAllText(filePath);
                return JsonSerializer.Deserialize<ExportDTC>(json);
            }
            catch
            {
                return null;
            }
        }

        private void ArchiveMetadataFiles(string metadataFilePath, ExportDTC metadata, ImportJobConfiguration jobConfig)
        {
            try
            {
                if (string.IsNullOrEmpty(jobConfig.ArchivePath))
                    return;

                var archiveDir = Path.Combine(jobConfig.ArchivePath, "Duplicates");
                Directory.CreateDirectory(archiveDir);

                var fileName = Path.GetFileName(metadataFilePath);
                var archivePath = Path.Combine(archiveDir, fileName);

                if (File.Exists(archivePath))
                {
                    var timestamp = DateTime.Now.ToString("yyyyMMddHHmmss");
                    var nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);
                    var ext = Path.GetExtension(fileName);
                    archivePath = Path.Combine(archiveDir, $"{nameWithoutExt}_{timestamp}{ext}");
                }

                File.Move(metadataFilePath, archivePath);

                // Data dosyalarini da arsivle
                foreach (var fileInfo in metadata.Files ?? new List<ExportFileHashInfo>())
                {
                    var dataFilePath = Path.Combine(jobConfig.ImportPath, fileInfo.FileName);
                    if (File.Exists(dataFilePath))
                    {
                        var dataArchivePath = Path.Combine(archiveDir, fileInfo.FileName);
                        File.Move(dataFilePath, dataArchivePath, true);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Arsivleme hatasi: {File}", metadataFilePath);
            }
        }

        private async Task ScheduleImportJobAsync(string metadataFilePath, string exportFormat, ImportJobConfiguration jobConfig, CancellationToken cancellationToken)
        {
            try
            {
                var jobKey = new JobKey($"{jobConfig.JobName}_FileWatcher", "ImportGroup");
                
                if (await _scheduler!.CheckExists(jobKey, cancellationToken))
                {
                    // Job �alisiyor mu kontrol et
                    var runningJobs = await _scheduler.GetCurrentlyExecutingJobs(cancellationToken);
                    var isRunning = runningJobs.Any(j => j.JobDetail.Key.Equals(jobKey));

                    if (isRunning)
                    {
                        _logger.LogWarning("Cron job halen �alisiyor, yeni metadata bekletiliyor: {JobKey}, Metadata: {File}", 
                            jobKey, Path.GetFileName(metadataFilePath));
                        return; // Job �alisiyorsa yeni metadata'yi isleme
                    }

                    await _scheduler.DeleteJob(jobKey, cancellationToken);
                }

                var jobConfigJson = JsonSerializer.Serialize(jobConfig);
                var job = JobBuilder.Create<Jobs.GenericImportJob>()
                    .WithIdentity(jobKey)
                    .UsingJobData("JobConfig", jobConfigJson)
                    .UsingJobData("MetadataFile", metadataFilePath)
                    .UsingJobData("ExportFormat", exportFormat)
                    .Build();

                var trigger = TriggerBuilder.Create()
                    .WithIdentity($"{jobConfig.JobName}_Trigger", "ImportGroup")
                    .WithCronSchedule(jobConfig.CronExpression)
                    .Build();

                await _scheduler.ScheduleJob(job, trigger, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Schedule hatasi: {JobName}", jobConfig.JobName);
            }
        }

        private async Task TriggerImportJobImmediately(string metadataFilePath, string exportFormat, ImportJobConfiguration jobConfig, CancellationToken cancellationToken)
        {
            try
            {
                var jobKey = new JobKey($"{jobConfig.JobName}_Immediate", "ImportGroup");

                // Eger job zaten varsa kontrol et
                if (await _scheduler!.CheckExists(jobKey, cancellationToken))
                {
                    // Job �alisiyor mu kontrol et
                    var runningJobs = await _scheduler.GetCurrentlyExecutingJobs(cancellationToken);
                    var isRunning = runningJobs.Any(j => j.JobDetail.Key.Equals(jobKey));

                    if (isRunning)
                    {
                        _logger.LogWarning("Job halen �alisiyor, yeni metadata bekletiliyor: {JobKey}, Metadata: {File}", 
                            jobKey, Path.GetFileName(metadataFilePath));
                        return; // Job �alisiyorsa yeni metadata'yi isleme
                    }

                    await _scheduler.DeleteJob(jobKey, cancellationToken);
                }

                var jobConfigJson = JsonSerializer.Serialize(jobConfig);
                var job = JobBuilder.Create<Jobs.GenericImportJob>()
                    .WithIdentity(jobKey)
                    .UsingJobData("JobConfig", jobConfigJson)
                    .UsingJobData("MetadataFile", metadataFilePath)
                    .UsingJobData("ExportFormat", exportFormat)
                    .Build();

                var trigger = TriggerBuilder.Create()
                    .WithIdentity($"{jobConfig.JobName}_Trigger_Immediate", "ImportGroup")
                    .StartNow()
                    .Build();

                await _scheduler!.ScheduleJob(job, trigger, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Trigger hatasi: {JobName}", jobConfig.JobName);
            }
        }

        private void MoveToFailed(string dtcFilePath, ImportJobConfiguration jobConfig)
        {
            try
            {
                if (!File.Exists(dtcFilePath))
                    return;

                // Archive altındaki Failed klasörüne taşı
                var failedPath = string.IsNullOrEmpty(jobConfig.ArchivePath)
                    ? Path.Combine(jobConfig.ImportPath, "Archive", "Failed")
                    : Path.Combine(jobConfig.ArchivePath, "Failed");
                    
                Directory.CreateDirectory(failedPath);

                var fileName = Path.GetFileName(dtcFilePath);
                var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                var targetPath = Path.Combine(failedPath, $"{timestamp}_{fileName}");

                File.Move(dtcFilePath, targetPath, true);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "DTC failed'a taşınamadı: {File}", dtcFilePath);
            }
        }

        public override void Dispose()
        {
            foreach (var watcher in _watchers)
            {
                watcher.EnableRaisingEvents = false;
                watcher.Dispose();
            }
            _watchers.Clear();
            
            // Semaphore'lari dispose et
            _metadataProcessingLock?.Dispose();
            foreach (var jobLock in _jobLocks.Values)
            {
                jobLock?.Dispose();
            }
            _jobLocks.Clear();
            
            base.Dispose();
        }
    }
}
