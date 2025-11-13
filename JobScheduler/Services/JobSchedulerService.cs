using System.Text.Json;
using JobScheduler.Base;
using JobScheduler.Jobs;
using JobScheduler.Models.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Quartz;
using Quartz.Impl;

namespace JobScheduler.Services
{

    public class JobSchedulerService
    {
        private readonly ILogger<JobSchedulerService> _logger;
        private readonly JobConfigurations _jobConfigurations;
        private readonly IServiceProvider _serviceProvider;
        private IScheduler? _scheduler;

        public JobSchedulerService(
            ILogger<JobSchedulerService> logger,
            IOptions<JobConfigurations> jobConfigurations,
            IServiceProvider serviceProvider)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _jobConfigurations = jobConfigurations?.Value ?? throw new ArgumentNullException(nameof(jobConfigurations));
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        }

        public async Task StartAsync(CancellationToken cancellationToken = default)
        {
            var schedulerFactory = new StdSchedulerFactory();
            _scheduler = await schedulerFactory.GetScheduler(cancellationToken);
            _scheduler.JobFactory = new JobFactory(_serviceProvider);
            await _scheduler.Start(cancellationToken);

            var activeExportJobs = _jobConfigurations.ExportJobs?
                .Where(j => j.IsActive)
                .ToList() ?? new List<ExportJobConfiguration>();

            var activeImportJobs = _jobConfigurations.ImportJobs?
                .Where(j => j.IsActive)
                .ToList() ?? new List<ImportJobConfiguration>();

            if (!activeExportJobs.Any() && !activeImportJobs.Any())
            {
                _logger.LogWarning("Aktif job bulunamadı");
                return;
            }

            foreach (var jobConfig in activeExportJobs)
            {
                try
                {
                    var jobConfigJson = JsonSerializer.Serialize(jobConfig);
                    var isFileExport = jobConfig.ExportFormat.Equals("FILE", StringComparison.OrdinalIgnoreCase);
                    var sourceInfo = isFileExport ? jobConfig.Source : jobConfig.TableName;

                    var jobDetail = JobBuilder.Create<GenericExportJob>()
                        .WithIdentity(jobConfig.JobName, "ExportGroup")
                        .UsingJobData("JobConfig", jobConfigJson)
                        .Build();

                    var trigger = TriggerBuilder.Create()
                        .WithIdentity($"{jobConfig.JobName}_Trigger", "ExportGroup")
                        .WithCronSchedule(jobConfig.CronExpression)
                        .Build();

                    await _scheduler.ScheduleJob(jobDetail, trigger, cancellationToken);

                    _logger.LogInformation("✓ EXPORT JOB: {JobName} [{Format}] → {Source} | Cron: {Cron}",
                        jobConfig.JobName, jobConfig.ExportFormat, sourceInfo, jobConfig.CronExpression);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "✗ Export job hatası: {JobName}", jobConfig.JobName);
                }
            }

            _logger.LogInformation("✓ JobScheduler başlatıldı: {Export} export, {Import} import job",
                activeExportJobs.Count, activeImportJobs.Count);
        }

        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            if (_scheduler != null)
            {
                await _scheduler.Shutdown(cancellationToken);
                _logger.LogInformation("✓ JobScheduler durduruldu");
            }
        }

        public async Task<List<string>> GetRunningJobsAsync()
        {
            if (_scheduler == null)
                return new List<string>();

            var executingJobs = await _scheduler.GetCurrentlyExecutingJobs();
            return executingJobs
                .Select(j => j.JobDetail.Key.Name)
                .ToList();
        }

        public async Task TriggerJobManuallyAsync(string jobName, CancellationToken cancellationToken = default)
        {
            if (_scheduler == null)
            {
                _logger.LogWarning("Zamanlayıcı başlatılmamış!");
                return;
            }

            var jobKey = new JobKey(jobName, "ExportGroup");
            await _scheduler.TriggerJob(jobKey, cancellationToken);

            _logger.LogInformation("Job manuel olarak tetiklendi: {JobName}", jobName);
        }

        public IScheduler? GetScheduler() => _scheduler;
    }
}
