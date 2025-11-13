using Ionic.Zip;
using Microsoft.Extensions.Logging;

namespace JobScheduler.Helpers;

/// ZIP dosyası oluşturma ve çıkartma işlemleri için yardımcı sınıf
public static class ZipHelper
{
    public static ZipFile CreateZipWithPassword(string? password, string compressionLevel = "default")
    {
        var zip = new ZipFile();

        if (!string.IsNullOrEmpty(password))
        {
            zip.Password = password;
            zip.Encryption = EncryptionAlgorithm.WinZipAes256;
        }

        zip.CompressionLevel = compressionLevel.ToLower() switch
        {
            "best" => Ionic.Zlib.CompressionLevel.BestCompression,
            "fast" => Ionic.Zlib.CompressionLevel.BestSpeed,
            _ => Ionic.Zlib.CompressionLevel.Default
        };

        return zip;
    }

    public static void ExtractZipToDirectory(
        string zipPath,
        string targetDirectory,
        string? password,
        bool flattenFolders,
        ILogger logger,
        out int extractedCount)
    {
        extractedCount = 0;

        if (!File.Exists(zipPath))
        {
            throw new FileNotFoundException($"ZIP dosyası bulunamadı: {zipPath}");
        }

        using var zip = ZipFile.Read(zipPath);

        if (!string.IsNullOrEmpty(password))
        {
            zip.Password = password;
        }

        foreach (var entry in zip.Entries)
        {
            if (entry.IsDirectory)
                continue;

            try
            {
                var fileName = flattenFolders 
                    ? Path.GetFileName(entry.FileName) 
                    : entry.FileName;

                var targetFile = Path.Combine(targetDirectory, fileName);

                var targetDir = Path.GetDirectoryName(targetFile);
                if (!string.IsNullOrEmpty(targetDir))
                {
                    Directory.CreateDirectory(targetDir);
                }

                using var fileStream = File.Create(targetFile);
                entry.Extract(fileStream);

                extractedCount++;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "ZIP'ten dosya çıkartılamadı: {Entry}", entry.FileName);
            }
        }
    }
}
