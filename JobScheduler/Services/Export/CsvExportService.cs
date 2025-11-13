using System.Text;
using JobScheduler.Interfaces;
using JobScheduler.Models.Configuration;
using JobScheduler.Models.Export;
using JobScheduler.Helpers;
using Microsoft.Extensions.Logging;

namespace JobScheduler.Services
{
    public class CsvExportService : IExportFormatService
    {
        private readonly ILogger<CsvExportService> _logger;

        public string FormatType => "CSV";

        public CsvExportService(ILogger<CsvExportService> logger)
        {
            _logger = logger;
        }

        public string GetFileExtension() => ".csv";

        public async Task WriteAsync(
            List<ExportDataItem> items,
            string outputPath,
            ExportJobConfiguration config,
            CancellationToken cancellationToken)
        {
            if (!items.Any())
                return;

            var sb = new StringBuilder();
            var firstItem = items.First();
            var headers = firstItem.RowData.Keys.ToList();
            
            sb.AppendLine(string.Join(",", headers.Select(DataReaderHelper.EscapeCsvValue)));

            foreach (var item in items)
            {
                var values = headers.Select(h =>
                {
                    var value = item.RowData.ContainsKey(h) ? item.RowData[h] : null;
                    string stringValue = value switch
                    {
                        null => string.Empty,
                        DateTime dt => dt.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                        decimal or double or float => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}", value),
                        bool b => b ? "true" : "false",
                        _ => value.ToString() ?? string.Empty
                    };
                    return DataReaderHelper.EscapeCsvValue(stringValue);
                });
                sb.AppendLine(string.Join(",", values));
            }

            await File.WriteAllTextAsync(outputPath, sb.ToString(), System.Text.Encoding.UTF8, cancellationToken);
        }
    }
}
