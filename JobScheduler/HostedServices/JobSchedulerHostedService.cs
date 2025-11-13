using JobScheduler.Services;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace JobScheduler.HostedServices
{

    public class JobSchedulerHostedService : IHostedService
    {
        private readonly ILogger<JobSchedulerHostedService> _logger;
        private readonly JobSchedulerService _jobSchedulerService;

        public JobSchedulerHostedService(
            ILogger<JobSchedulerHostedService> logger,
            JobSchedulerService jobSchedulerService)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _jobSchedulerService = jobSchedulerService ?? throw new ArgumentNullException(nameof(jobSchedulerService));
        }

        public async Task StartAsync(CancellationToken cancellationToken)
        {
            try
            {
                await _jobSchedulerService.StartAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "JobScheduler başlatma hatası");
                throw;
            }
        }

        public async Task StopAsync(CancellationToken cancellationToken)
        {
            try
            {
                await _jobSchedulerService.StopAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "JobScheduler durdurma hatası");
            }
        }
    }
}
