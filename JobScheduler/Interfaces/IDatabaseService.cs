using JobScheduler.Models.Configuration;
using JobScheduler.Models.Export;

namespace JobScheduler.Interfaces
{
    public interface IDatabaseService
    {
        Task<ICollection<ExportDataItem>> FetchDataAsync(
            ExportJobConfiguration config,
            CancellationToken cancellationToken);
    }
}
