using Microsoft.Extensions.DependencyInjection;
using Quartz;
using Quartz.Spi;

namespace JobScheduler.Base
{
    /// <summary>
    /// Quartz job'larını DI container'dan resolve eden factory
    /// </summary>
    public class JobFactory : IJobFactory
    {
        private readonly IServiceProvider _serviceProvider;

        public JobFactory(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        }

        public IJob NewJob(TriggerFiredBundle bundle, IScheduler scheduler)
        {
            var scope = _serviceProvider.CreateScope();
            var job = scope.ServiceProvider.GetRequiredService(bundle.JobDetail.JobType) as IJob;
            
            if (job == null)
            {
                throw new InvalidOperationException($"Job tipi oluşturulamadı: {bundle.JobDetail.JobType.Name}");
            }

            return job;
        }

        public void ReturnJob(IJob job)
        {
            // Dispose işlemi gerekirse burada yapılır
            if (job is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }
}
