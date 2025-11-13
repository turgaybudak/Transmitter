using System.Data;
using JobScheduler.Helpers;
using JobScheduler.Interfaces;
using JobScheduler.Models.Import;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace JobScheduler.Services.Import;

public class CsvImportService : IImportFormatService
{
    private readonly ILogger<CsvImportService> _logger;

    public string FormatType => "CSV";

    public CsvImportService(ILogger<CsvImportService> logger)
    {
        _logger = logger;
    }

    public async Task<List<Dictionary<string, object>>> ReadAsync(
        string filePath,
        CancellationToken cancellationToken)
    {
        var lines = await File.ReadAllLinesAsync(filePath, System.Text.Encoding.UTF8, cancellationToken);

        if (lines.Length < 2)
            return new List<Dictionary<string, object>>();

        var headers = DataReaderHelper.ParseCsvLine(lines[0]);
        var records = new List<Dictionary<string, object>>();

        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
                continue;

            var values = DataReaderHelper.ParseCsvLine(lines[i]);
            if (values.Count != headers.Count)
                continue;

            var record = new Dictionary<string, object>();
            for (int j = 0; j < headers.Count; j++)
                record[headers[j]] = values[j];
            
            records.Add(record);
        }

        return records;
    }

    public async Task<int> ImportAsync(
        string tableName,
        string filePath,
        string connectionString,
        int batchSize,
        List<string> primaryKeyColumns,
        CancellationToken cancellationToken)
    {
        var lines = await File.ReadAllLinesAsync(filePath, System.Text.Encoding.UTF8, cancellationToken);

        if (lines.Length < 2)
            return 0;

        var headers = DataReaderHelper.ParseCsvLine(lines[0]);
        var records = new List<Dictionary<string, object>>();

        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
                continue;

            var values = DataReaderHelper.ParseCsvLine(lines[i]);
            if (values.Count != headers.Count)
                continue;

            var record = new Dictionary<string, object>();
            for (int j = 0; j < headers.Count; j++)
                record[headers[j]] = values[j];
            
            records.Add(record);
        }

        var stats = await MergeAsync(tableName, records, headers, connectionString, 
            batchSize, primaryKeyColumns, cancellationToken);

        _logger.LogInformation("CSV import: {Table} - +{Ins} ~{Upd} -{Del}",
            tableName, stats.Inserted, stats.Updated, stats.Deleted);

        return stats.Inserted + stats.Updated;
    }

    public async Task<int> ImportBatchAsync(
        string tableName,
        List<string> filePaths,
        string connectionString,
        int batchSize,
        List<string> primaryKeyColumns,
        CancellationToken cancellationToken)
    {
        var allRecords = await ReadAllFilesAsync(filePaths, cancellationToken);

        if (allRecords.Count == 0)
            return 0;

        var headers = allRecords.First().Keys.ToList();
        var stats = await MergeAsync(tableName, allRecords, headers, connectionString, 
            batchSize, primaryKeyColumns, cancellationToken);

        _logger.LogInformation("CSV batch: {Table} - +{Ins} ~{Upd} -{Del}",
            tableName, stats.Inserted, stats.Updated, stats.Deleted);

        return stats.Inserted + stats.Updated;
    }

    public async Task<List<Dictionary<string, object>>> ReadAllFilesAsync(
        List<string> filePaths,
        CancellationToken cancellationToken)
    {
        var allRecords = new List<Dictionary<string, object>>();
        List<string>? headers = null;

        foreach (var filePath in filePaths)
        {
            var lines = await File.ReadAllLinesAsync(filePath, System.Text.Encoding.UTF8, cancellationToken);

            if (lines.Length < 2)
                continue;

            var fileHeaders = DataReaderHelper.ParseCsvLine(lines[0]);

            if (headers == null)
                headers = fileHeaders;
            else if (!headers.SequenceEqual(fileHeaders))
                throw new InvalidOperationException($"CSV header uyumsuz: {Path.GetFileName(filePath)}");

            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                    continue;

                var values = DataReaderHelper.ParseCsvLine(lines[i]);
                if (values.Count != headers.Count)
                    continue;

                var record = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                for (int j = 0; j < headers.Count; j++)
                    record[headers[j]] = values[j];

                allRecords.Add(record);
            }
        }

        return allRecords;
    }

    public async IAsyncEnumerable<List<Dictionary<string, object>>> ReadAllFilesStreamAsync(
        List<string> filePaths,
        int batchSize,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        List<string>? headers = null;
        var currentBatch = new List<Dictionary<string, object>>();

        foreach (var filePath in filePaths)
        {
            var lines = await File.ReadAllLinesAsync(filePath, System.Text.Encoding.UTF8, cancellationToken);

            if (lines.Length < 2)
                continue;

            var fileHeaders = DataReaderHelper.ParseCsvLine(lines[0]);

            if (headers == null)
                headers = fileHeaders;
            else if (!headers.SequenceEqual(fileHeaders))
                throw new InvalidOperationException($"CSV header uyumsuz: {Path.GetFileName(filePath)}");

            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i]))
                    continue;

                var values = DataReaderHelper.ParseCsvLine(lines[i]);
                if (values.Count != headers.Count)
                    continue;

                var record = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                for (int j = 0; j < headers.Count; j++)
                    record[headers[j]] = values[j];

                currentBatch.Add(record);

                if (currentBatch.Count >= batchSize)
                {
                    yield return currentBatch;
                    currentBatch = new List<Dictionary<string, object>>();
                }
            }
        }

        if (currentBatch.Count > 0)
            yield return currentBatch;
    }
    public async Task<int> MergeDataAsync(
        string tableName,
        List<Dictionary<string, object>> allRecords,
        string connectionString,
        int batchSize,
        List<string> primaryKeyColumns,
        CancellationToken cancellationToken)
    {
        if (allRecords.Count == 0)
            return 0;

        var headers = allRecords.First().Keys.ToList();
        var stats = await MergeAsync(tableName, allRecords, headers, connectionString, 
            batchSize, primaryKeyColumns, cancellationToken);

        return stats.Inserted + stats.Updated;
    }

    public async Task<bool> ValidateTableStructureAsync(
        string tableName,
        List<string> expectedColumns,
        string connectionString,
        CancellationToken cancellationToken)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        var actualColumns = await MergeHelper.GetTableColumnsAsync(tableName, connection, null, cancellationToken);
        var missingColumns = expectedColumns.Except(actualColumns, StringComparer.OrdinalIgnoreCase).ToList();

        if (missingColumns.Any())
        {
            _logger.LogError("Tablo uyumsuz - Eksik: {Columns}", string.Join(", ", missingColumns));
            return false;
        }

        return true;
    }

    private async Task<MergeStats> MergeAsync(
        string tableName,
        List<Dictionary<string, object>> records,
        List<string> headers,
        string connectionString,
        int batchSize,
        List<string> primaryKeyColumns,
        CancellationToken cancellationToken,
        bool enableDeleteOnMerge = false,
        string isolationLevel = "ReadCommitted",
        int commandTimeout = 600)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var stats = new MergeStats();

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);

        try
        {
            // 1. Target tablonun kolon tiplerini AL (temp table oluşturmadan ÖNCE)
            var columnTypes = await MergeHelper.GetColumnTypesAsync(tableName, connection, transaction, cancellationToken);

            // 2. DataTable oluştur (CSV'deki kolonlar)
            var dataTable = MergeHelper.CreateDataTableFromRecords(records, headers);

            var tempTableName = $"#TempImport_{Guid.NewGuid():N}";
            var createTempTableSql = await MergeHelper.GenerateCreateTempTableSqlAsync(
                tempTableName, tableName, headers, connection, transaction, cancellationToken);
            
            await using (var cmd = new SqlCommand(createTempTableSql, connection, transaction))
                await cmd.ExecuteNonQueryAsync(cancellationToken);

            using (var bulkCopy = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction))
            {
                bulkCopy.DestinationTableName = tempTableName;
                bulkCopy.BatchSize = batchSize;
                bulkCopy.BulkCopyTimeout = 300;

                foreach (var header in headers)
                    bulkCopy.ColumnMappings.Add(header, header);

                await bulkCopy.WriteToServerAsync(dataTable, cancellationToken);
            }

            var dbPrimaryKeys = await MergeHelper.GetPrimaryKeyColumnsAsync(
                tableName, connection, transaction, cancellationToken);

            var effectivePrimaryKeys = dbPrimaryKeys.Any() 
                ? (dbPrimaryKeys.Except(headers, StringComparer.OrdinalIgnoreCase).Any() ? headers : dbPrimaryKeys)
                : headers;

            var mergeSql = MergeHelper.GenerateMergeSqlWithHash(
                tableName, tempTableName, headers, effectivePrimaryKeys, columnTypes,
                enableDeleteOnMerge, isolationLevel);

            await using (var cmd = new SqlCommand(mergeSql, connection, transaction))
            {
                cmd.CommandTimeout = commandTimeout;
                await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);

                if (await reader.ReadAsync(cancellationToken))
                {
                    stats.Inserted = reader.GetInt32(0);
                    stats.Updated = reader.GetInt32(1);
                    stats.Deleted = reader.GetInt32(2);
                }
            }

            await transaction.CommitAsync(cancellationToken);

            stopwatch.Stop();

            var totalRows = stats.Inserted + stats.Updated + stats.Deleted;
            _logger.LogInformation("✓ MERGE: {Table} → Toplam {Total} satır (+{Ins} ~{Upd} -{Del}) [{Duration:F1}sn]",
                tableName, totalRows, stats.Inserted, stats.Updated, stats.Deleted, stopwatch.Elapsed.TotalSeconds);

            return stats;
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogError(ex, "MERGE hatası: {Table}", tableName);
            throw;
        }
    }
}


