namespace JobScheduler.Interfaces
{

    public interface IImportFormatService
    {

        string FormatType { get; }

        Task<List<Dictionary<string, object>>> ReadAsync(
            string filePath,
            CancellationToken cancellationToken);

        Task<int> ImportAsync(
            string tableName,
            string filePath,
            string connectionString,
            int batchSize,
            List<string> primaryKeyColumns,
            CancellationToken cancellationToken);

        /// <summary>
        /// Birden fazla dosyayı tek seferde import eder (MERGE için)
        /// </summary>
        Task<int> ImportBatchAsync(
            string tableName,
            List<string> filePaths,
            string connectionString,
            int batchSize,
            List<string> primaryKeyColumns,
            CancellationToken cancellationToken);

        /// <summary>
        /// Tüm dosyaları okur ve birleştirir (data hazırlama)
        /// </summary>
        Task<List<Dictionary<string, object>>> ReadAllFilesAsync(
            List<string> filePaths,
            CancellationToken cancellationToken);

        /// <summary>
        /// Streaming API: Büyük dosyaları batch'ler halinde okur (Memory-efficient)
        /// Kullanım: await foreach (var batch in service.ReadAllFilesStreamAsync(...))
        /// </summary>
        IAsyncEnumerable<List<Dictionary<string, object>>> ReadAllFilesStreamAsync(
            List<string> filePaths,
            int batchSize,
            CancellationToken cancellationToken);

        /// <summary>
        /// Hazır datayı MERGE eder (okuma yapmaz)
        /// </summary>
        Task<int> MergeDataAsync(
            string tableName,
            List<Dictionary<string, object>> allRecords,
            string connectionString,
            int batchSize,
            List<string> primaryKeyColumns,
            CancellationToken cancellationToken);

        Task<bool> ValidateTableStructureAsync(
            string tableName,
            List<string> expectedColumns,
            string connectionString,
            CancellationToken cancellationToken);
    }
}
