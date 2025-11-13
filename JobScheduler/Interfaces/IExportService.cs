using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using JobScheduler.Models.Configuration;
using JobScheduler.Models.Export;

namespace JobScheduler.Interfaces
{
    public interface IExportService
    {
        Task<bool> ExportItemAsync(
            ExportDataItem item,
            ExportJobConfiguration config,
            CancellationToken cancellationToken);

        Task FinalizeExportAsync(
            ICollection<ExportDataItem> items,
            ExportJobConfiguration config,
            CancellationToken cancellationToken);
    }
}
