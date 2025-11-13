using JobScheduler.Interfaces;
using JobScheduler.Models.Configuration;
using JobScheduler.Helpers;
using Microsoft.Extensions.Logging;

namespace JobScheduler.Services.Import
{
    public class FileImportService : IImportFormatService
    {
        private readonly ILogger<FileImportService> _logger;

        public string FormatType => "FILE";

        public FileImportService(ILogger<FileImportService> logger)
        {
            _logger = logger;
        }

        public async Task<List<Dictionary<string, object>>> ReadAllFilesAsync(
            List<string> filePaths,
            CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            return new List<Dictionary<string, object>>();
        }

        public async IAsyncEnumerable<List<Dictionary<string, object>>> ReadAllFilesStreamAsync(
            List<string> filePaths,
            int batchSize,
            CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield break;
        }

        public async Task<int> MergeDataAsync(
            string tableName,
            List<Dictionary<string, object>> allRecords,
            string connectionString,
            int batchSize,
            List<string> primaryKeyColumns,
            CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            return 0;
        }

        public async Task<List<Dictionary<string, object>>> ReadAsync(
            string filePath,
            CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            return new List<Dictionary<string, object>>();
        }

        public async Task<int> ImportAsync(
            string tableName,
            string filePath,
            string connectionString,
            int batchSize,
            List<string> primaryKeyColumns,
            CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            return 0;
        }

        public async Task<int> ImportBatchAsync(
            string tableName,
            List<string> filePaths,
            string connectionString,
            int batchSize,
            List<string> primaryKeyColumns,
            CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            return 0;
        }

        public async Task<bool> ValidateTableStructureAsync(
            string tableName,
            List<string> expectedColumns,
            string connectionString,
            CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            return true;
        }

        public async Task TransferFilesAsync(
            List<string> zipFiles,
            string targetDirectory,
            string? zipPassword,
            CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(targetDirectory);

            var totalExtracted = 0;
            var failedCount = 0;

            foreach (var zipFile in zipFiles)
            {
                try
                {
                    if (!zipFile.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        continue;

                    ZipHelper.ExtractZipToDirectory(
                        zipFile,
                        targetDirectory,
                        zipPassword,
                        flattenFolders: true,
                        _logger,
                        out int extractedCount);

                    totalExtracted += extractedCount;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "ZIP hatası: {File}", Path.GetFileName(zipFile));
                    failedCount++;
                }
            }

            _logger.LogInformation("FILE import: {Extracted} dosya çıkartıldı → {Target}", 
                totalExtracted, targetDirectory);

            if (failedCount > 0)
                _logger.LogError("{Count} ZIP başarısız", failedCount);

            await Task.CompletedTask;
        }
    }
}
