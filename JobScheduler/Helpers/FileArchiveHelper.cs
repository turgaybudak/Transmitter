using Microsoft.Extensions.Logging;

namespace JobScheduler.Helpers;

/// Dosya arşivleme işlemleri için yardımcı sınıf
public static class FileArchiveHelper
{
    public static async Task<(List<string> archived, List<string> failed)> ArchiveFilesAsync(
        List<string> files,
        string archivePath,
        string subFolder,
        ILogger logger)
    {
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var sessionArchive = Path.Combine(archivePath, subFolder, timestamp);
        Directory.CreateDirectory(sessionArchive);

        var archived = new List<string>();
        var failed = new List<string>();

        foreach (var file in files)
        {
            try
            {
                if (!File.Exists(file))
                {
                    logger.LogWarning("Arşivlenecek dosya bulunamadı: {File}", file);
                    failed.Add(file);
                    continue;
                }

                var fileName = Path.GetFileName(file);
                var targetPath = Path.Combine(sessionArchive, fileName);

                File.Move(file, targetPath, true);
                archived.Add(fileName);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Dosya arşivlenemedi: {File}", file);
                failed.Add(file);
            }
        }

        if (archived.Any())
        {
            logger.LogInformation("{Count} dosya arşivlendi: {Folder}", archived.Count, Path.Combine(subFolder, timestamp));
        }

        await Task.CompletedTask;
        return (archived, failed);
    }

    public static async Task<bool> ArchiveSingleFileAsync(
        string filePath,
        string archivePath,
        string subFolder,
        ILogger logger,
        string? fileNamePrefix = null)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                logger.LogWarning("Arşivlenecek dosya bulunamadı: {File}", filePath);
                return false;
            }

            var fileName = Path.GetFileName(filePath);
            if (!string.IsNullOrEmpty(fileNamePrefix))
            {
                fileName = $"{fileNamePrefix}_{fileName}";
            }

            var targetFolder = Path.Combine(archivePath, subFolder);
            Directory.CreateDirectory(targetFolder);

            var targetPath = Path.Combine(targetFolder, fileName);
            File.Move(filePath, targetPath, true);

            logger.LogInformation("Dosya arşivlendi: {Folder}/{File}", subFolder, fileName);
            await Task.CompletedTask;
            return true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Dosya arşivlenemedi: {File}", filePath);
            return false;
        }
    }
}
