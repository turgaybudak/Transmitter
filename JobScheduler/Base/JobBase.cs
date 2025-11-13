

using Microsoft.Extensions.Logging;
using Quartz;

namespace JobScheduler.Base
{
    public enum RunMode
    {
        Serial,
        Parallel
    }

    public record DoWorkResult(bool IsSuccess, string? ErrorMessage = null);

    public abstract class JobBase<TJob, TData> : IJob where TJob : JobBase<TJob, TData>
    {
        protected readonly ILogger<TJob> _logger;
        private IJobExecutionContext? _currentContext;

        public RunMode RunMode { get; protected set; } = RunMode.Serial;

        protected JobBase(ILogger<TJob> logger)
        {
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        protected IJobExecutionContext? GetCurrentContext() => _currentContext;

        public async Task Execute(IJobExecutionContext context)
        {
            ArgumentNullException.ThrowIfNull(context);
            
            _currentContext = context;

            if (RunMode == RunMode.Serial && await IsAnotherInstanceRunningAsync(context))
            {
                _logger.LogInformation(
                    "Job zaten çalışıyor, atlanıyor. [Çalışma Modu: {RunMode}, Job Tipi: {JobType}]",
                    RunMode,
                    context.JobDetail.JobType.Name
                );
                return;
            }

            try
            {
                await InitializeAsync(context.CancellationToken);

                var data = await GetDataAsync(context.CancellationToken);

                if (data == null || !data.Any())
                {
                    _logger.LogInformation("İşlenecek veri bulunamadı.");
                    return;
                }

                await ProcessDataAsync(data, context.CancellationToken);
                await FinishingAsync(data, context.CancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Job çalıştırılırken hata oluştu.");
                throw;
            }
            finally
            {
                await CompleteAsync(context.CancellationToken);
            }
        }

        private async Task ProcessDataAsync(ICollection<TData> data, CancellationToken cancellationToken)
        {
            if (RunMode == RunMode.Parallel)
            {
                await ProcessParallelAsync(data, cancellationToken);
            }
            else
            {
                await ProcessSerialAsync(data, cancellationToken);
            }
        }

        private async Task ProcessParallelAsync(ICollection<TData> data, CancellationToken cancellationToken)
        {
            var options = new ParallelOptions
            {
                CancellationToken = cancellationToken,
                MaxDegreeOfParallelism = Environment.ProcessorCount
            };

            try
            {
                await Parallel.ForEachAsync(data, options, async (item, ct) =>
                {
                    await ProcessSingleItemAsync(item, ct);
                });
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Paralel işlem iptal edildi.");
                throw;
            }
        }

        private async Task ProcessSerialAsync(ICollection<TData> data, CancellationToken cancellationToken)
        {
            int order = 1;
            int total = data.Count;

            foreach (var item in data)
            {
                cancellationToken.ThrowIfCancellationRequested();

                await ProcessSingleItemAsync(item, cancellationToken);

                order++;
            }
        }

        private async Task ProcessSingleItemAsync(TData item, CancellationToken cancellationToken)
        {
            try
            {
                var result = await DoWorkAsync(item, cancellationToken);

                if (!result.IsSuccess)
                {
                    _logger.LogWarning(
                        "İş başarısız. Anahtar: {Key}, Hata: {Error}",
                        GetKey(item),
                        result.ErrorMessage
                    );
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "İş sırasında hata oluştu. Anahtar: {Key}",
                    GetKey(item)
                );
            }
        }

        private async Task<bool> IsAnotherInstanceRunningAsync(IJobExecutionContext context)
        {
            var executingJobs = await context.Scheduler.GetCurrentlyExecutingJobs(context.CancellationToken);
            var sameTypeJobs = executingJobs
                .Where(j => j.JobDetail.Key == context.JobDetail.Key)
                .Count();

            return sameTypeJobs > 1;
        }

        // Soyut metodlar - override edilmesi zorunludur
        protected abstract Task<ICollection<TData>> GetDataAsync(CancellationToken cancellationToken);

        protected abstract Task<DoWorkResult> DoWorkAsync(TData data, CancellationToken cancellationToken);

        protected abstract string GetKey(TData data);

        // Sanal metodlar - isteğe bağlı override
        protected virtual Task InitializeAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }

        protected virtual Task<DoWorkResult> FinishingAsync(ICollection<TData> data, CancellationToken cancellationToken)
        {
            return Task.FromResult(new DoWorkResult(true));
        }

        protected virtual Task CompleteAsync(CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}