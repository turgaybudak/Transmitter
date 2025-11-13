using JobScheduler.Interfaces;
using JobScheduler.Models;
using JobScheduler.Models.Configuration;
using JobScheduler.Models.Export;
using JobScheduler.Helpers;
using Microsoft.Extensions.Logging;

namespace JobScheduler.Services
{
    public class FileExportService : IExportFormatService
    {
        private readonly ILogger<FileExportService> _logger;

        public string FormatType => "FILE";

        public FileExportService(ILogger<FileExportService> logger)
        {
            _logger = logger;
        }

        public string GetFileExtension() => ".zip";

        public async Task WriteAsync(
            List<ExportDataItem> items,
            string outputPath,
            ExportJobConfiguration config,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(config.FileSourcePath))
            {
                throw new InvalidOperationException("FILE export için FileSourcePath belirtilmelidir!");
            }

            if (!Directory.Exists(config.FileSourcePath))
            {
                throw new DirectoryNotFoundException($"Kaynak dizin bulunamadı: {config.FileSourcePath}");
            }

            var maxChunkSizeMB = config.ChunkSize > 0 ? config.ChunkSize / 1024.0 : 50.0;
            var maxChunkSizeBytes = (long)(maxChunkSizeMB * 1024 * 1024);

            var allFiles = Directory.GetFiles(config.FileSourcePath, "*.*", SearchOption.TopDirectoryOnly)
                .Select(f => new FileInfo(f))
                .OrderBy(f => f.CreationTimeUtc)
                .ToList();
            
            if (!allFiles.Any())
            {
                using var emptyZip = ZipHelper.CreateZipWithPassword(config.ZipPassword, config.CompressionLevel);
                emptyZip.Save(outputPath);
                return;
            }

            _logger.LogInformation("FILE export: {Count} dosya, chunk: {Size:F2}MB", allFiles.Count, maxChunkSizeMB);

            var archivePath = Path.Combine(config.FileSourcePath, "_Archived");
            Directory.CreateDirectory(archivePath);

            using var zip = ZipHelper.CreateZipWithPassword(config.ZipPassword, config.CompressionLevel);

            long currentChunkSize = 0;
            int filesInChunk = 0;
            var filesToArchive = new List<string>();

            foreach (var fileInfo in allFiles)
            {
                try
                {
                    if (currentChunkSize + fileInfo.Length > maxChunkSizeBytes && filesInChunk > 0)
                        break;

                    zip.AddFile(fileInfo.FullName, "");
                    filesToArchive.Add(fileInfo.FullName);
                    currentChunkSize += fileInfo.Length;
                    filesInChunk++;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "ZIP'e eklenemedi: {File}", fileInfo.Name);
                }
            }

            if (filesInChunk > 0)
            {
                zip.Comment = $"FILE Export - {filesInChunk} dosya - {DateTime.UtcNow:O}";
                zip.Save(outputPath);

                var zipSize = new FileInfo(outputPath).Length / (1024.0 * 1024.0);
                _logger.LogInformation("ZIP oluşturuldu: {File} - {Count} dosya, {Size:F2}MB", 
                    Path.GetFileName(outputPath), filesInChunk, zipSize);

                var archiveBasePath = Path.Combine(config.FileSourcePath, "_Archived");
                await FileArchiveHelper.ArchiveFilesAsync(
                    filesToArchive,
                    archiveBasePath ?? config.FileSourcePath,
                    "",
                    _logger);
            }

            await Task.CompletedTask;
        }
    }
}
