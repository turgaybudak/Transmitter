using System.Text.Json;
using JobScheduler.Interfaces;
using JobScheduler.Models;
using JobScheduler.Models.Configuration;
using JobScheduler.Models.Export;
using Microsoft.Extensions.Logging;

namespace JobScheduler.Services
{
    public class JsonExportService : IExportFormatService
    {
        private readonly ILogger<JsonExportService> _logger;

        public string FormatType => "JSON";

        public JsonExportService(ILogger<JsonExportService> logger)
        {
            _logger = logger;
        }

        public string GetFileExtension() => ".json";

        public async Task WriteAsync(
            List<ExportDataItem> items,
            string outputPath,
            ExportJobConfiguration config,
            CancellationToken cancellationToken)
        {
            var dataRows = items.Select(item => item.RowData).ToList();
            var jsonOptions = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            var jsonString = JsonSerializer.Serialize(dataRows, jsonOptions);
            await File.WriteAllTextAsync(outputPath, jsonString, System.Text.Encoding.UTF8, cancellationToken);
        }
    }
}
