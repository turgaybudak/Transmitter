using JobScheduler.Models.Configuration;
using JobScheduler.Models.Export;

namespace JobScheduler.Interfaces
{

    public interface IExportFormatService
    {

        string FormatType { get; }

        Task WriteAsync(
            List<ExportDataItem> items,
            string outputPath,
            ExportJobConfiguration config,
            CancellationToken cancellationToken);

        string GetFileExtension();
    }
}
