using System.Data;
using System.Text.Json;
using JobScheduler.Helpers;
using JobScheduler.Interfaces;
using JobScheduler.Models.Import;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace JobScheduler.Services.Import;

/// <summary>
/// JSON formatında import işlemleri için servis
/// </summary>
public class JsonImportService : IImportFormatService
{
    private readonly ILogger<JsonImportService> _logger;

    public string FormatType => "JSON";

    public JsonImportService(ILogger<JsonImportService> logger)
    {
        _logger = logger;
    }

    public async Task<List<Dictionary<string, object>>> ReadAsync(
        string filePath,
        CancellationToken cancellationToken)
    {
        var jsonContent = await File.ReadAllTextAsync(filePath, cancellationToken);
        var records = JsonSerializer.Deserialize<List<Dictionary<string, object>>>(
            jsonContent,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        return records ?? new List<Dictionary<string, object>>();
    }

    public async Task<int> ImportAsync(
        string tableName,
        string filePath,
        string connectionString,
        int batchSize,
        List<string> primaryKeyColumns,
        CancellationToken cancellationToken)
    {
        var records = await ReadAsync(filePath, cancellationToken);

        if (records.Count == 0)
            return 0;

        var stats = await MergeAsync(tableName, records, connectionString, 
            batchSize, primaryKeyColumns, cancellationToken);

        _logger.LogInformation("JSON import: {Table} - +{Ins} ~{Upd} -{Del}",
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

        var stats = await MergeAsync(tableName, allRecords, connectionString, 
            batchSize, primaryKeyColumns, cancellationToken);

        _logger.LogInformation("JSON batch: {Table} - +{Ins} ~{Upd} -{Del}",
            tableName, stats.Inserted, stats.Updated, stats.Deleted);

        return stats.Inserted + stats.Updated;
    }

    public async Task<List<Dictionary<string, object>>> ReadAllFilesAsync(
        List<string> filePaths,
        CancellationToken cancellationToken)
    {
        var allRecords = new List<Dictionary<string, object>>();

        foreach (var filePath in filePaths)
        {
            var records = await ReadAsync(filePath, cancellationToken);
            if (records.Count > 0)
                allRecords.AddRange(records);
        }

        return allRecords;
    }

    public async IAsyncEnumerable<List<Dictionary<string, object>>> ReadAllFilesStreamAsync(
        List<string> filePaths,
        int batchSize,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var filePath in filePaths)
        {
            var records = await ReadAsync(filePath, cancellationToken);

            if (records.Count == 0)
                continue;

            for (int i = 0; i < records.Count; i += batchSize)
            {
                var batch = records.Skip(i).Take(batchSize).ToList();
                yield return batch;
            }
        }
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

        var stats = await MergeAsync(tableName, allRecords, connectionString, 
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


    private DataTable CreateDataTable(List<Dictionary<string, object>> records)
    {
        var dataTable = new DataTable();

        if (records.Count == 0)
            return dataTable;

        var firstRecord = records[0];
        foreach (var key in firstRecord.Keys)
            dataTable.Columns.Add(key, typeof(object));

        foreach (var record in records)
        {
            var row = dataTable.NewRow();
            foreach (DataColumn column in dataTable.Columns)
            {
                if (record.TryGetValue(column.ColumnName, out var value))
                {
                    row[column.ColumnName] = value is JsonElement jsonElement 
                        ? DataReaderHelper.ConvertJsonElement(jsonElement)
                        : value ?? DBNull.Value;
                }
                else
                {
                    row[column.ColumnName] = DBNull.Value;
                }
            }
            dataTable.Rows.Add(row);
        }

        return dataTable;
    }

    private async Task<MergeStats> MergeAsync(
        string tableName,
        List<Dictionary<string, object>> records,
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
            var dataTable = CreateDataTable(records);
            var allColumns = dataTable.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToList();

            var tempTableName = $"#TempImport_{Guid.NewGuid():N}";
            var createTempTableSql = MergeHelper.GenerateCreateTempTableFromDataTable(tempTableName, dataTable);
            
            await using (var cmd = new SqlCommand(createTempTableSql, connection, transaction))
                await cmd.ExecuteNonQueryAsync(cancellationToken);

            using (var bulkCopy = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction))
            {
                bulkCopy.DestinationTableName = tempTableName;
                bulkCopy.BatchSize = batchSize;
                bulkCopy.BulkCopyTimeout = 300;

                foreach (DataColumn column in dataTable.Columns)
                    bulkCopy.ColumnMappings.Add(column.ColumnName, column.ColumnName);

                await bulkCopy.WriteToServerAsync(dataTable, cancellationToken);
            }

            var columnTypes = await MergeHelper.GetColumnTypesAsync(tableName, connection, transaction, cancellationToken);
            var dbPrimaryKeys = await MergeHelper.GetPrimaryKeyColumnsAsync(tableName, connection, transaction, cancellationToken);

            var effectivePrimaryKeys = dbPrimaryKeys.Any() 
                ? (dbPrimaryKeys.Except(allColumns, StringComparer.OrdinalIgnoreCase).Any() ? allColumns : dbPrimaryKeys)
                : allColumns;

            var mergeSql = MergeHelper.GenerateMergeSqlWithHash(
                tableName, tempTableName, allColumns, effectivePrimaryKeys, columnTypes,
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




