using JobScheduler.Interfaces;
using JobScheduler.Models.Configuration;
using JobScheduler.Models.Export;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace JobScheduler.Services
{
    public class DatabaseService : IDatabaseService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<DatabaseService> _logger;

        public DatabaseService(IConfiguration configuration, ILogger<DatabaseService> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<ICollection<ExportDataItem>> FetchDataAsync(
            ExportJobConfiguration config,
            CancellationToken cancellationToken)
        {
            var connectionString = BuildConnectionString(
                _configuration.GetConnectionString(config.DatabaseKey) 
                    ?? throw new InvalidOperationException($"Bağlantı dizesi bulunamadı: {config.DatabaseKey}"),
                config.ConnectionTimeoutSeconds
            );

            var dataItems = new List<ExportDataItem>();

            using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);

            var query = BuildQuery(config);

            _logger.LogDebug("SQL Query: {Query}", query);

            using var command = new SqlCommand(query, connection);
            command.CommandTimeout = config.QueryTimeoutSeconds;
            
            // WHERE parametrelerini güvenli şekilde ekle
            if (config.WhereParameters != null)
            {
                foreach (var param in config.WhereParameters)
                {
                    command.Parameters.AddWithValue($"@{param.Key}", param.Value ?? DBNull.Value);
                }
                
                _logger.LogDebug("Parametreler eklendi: {Params}", 
                    string.Join(", ", config.WhereParameters.Select(p => $"@{p.Key}={p.Value}")));
            }
            
            _logger.LogDebug("Query timeout: {Timeout}sn, Connection timeout: {ConnTimeout}sn", 
                config.QueryTimeoutSeconds, config.ConnectionTimeoutSeconds);

            using var reader = await command.ExecuteReaderAsync(cancellationToken);

            int rowNumber = 1;
            while (await reader.ReadAsync(cancellationToken))
            {
                var rowData = new Dictionary<string, object?>();

                for (int i = 0; i < reader.FieldCount; i++)
                {
                    var columnName = reader.GetName(i);
                    var value = reader.IsDBNull(i) ? null : reader.GetValue(i);
                    
                    // VERİ TUTARLILIĞI: Tipleri normalize et
                    if (value != null)
                    {
                        // DateTime'ları UTC'ye çevir (timezone farkları için)
                        if (value is DateTime dt)
                        {
                            value = DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);
                        }
                        // Byte[] (binary) Base64'e çevir
                        else if (value is byte[] bytes)
                        {
                            value = Convert.ToBase64String(bytes);
                        }
                        // Diğer tipler olduğu gibi kalır (decimal, double, int, string, etc.)
                    }
                    
                    rowData[columnName] = value;
                }

                dataItems.Add(new ExportDataItem
                {
                    TableName = config.TableName,
                    RowData = rowData,
                    RowNumber = rowNumber++
                });
            }

            _logger.LogInformation(
                "{TableName} tablosundan {Count} kayıt okundu.",
                config.TableName,
                dataItems.Count
            );

            return dataItems;
        }

        private static string BuildQuery(ExportJobConfiguration config)
        {
            // SQL Injection Prevention: Kolon adlarını validate et
            var columns = config.ColumnNames != null && config.ColumnNames.Any()
                ? string.Join(", ", config.ColumnNames.Select(ValidateColumnName))
                : "*";

            // Tablo adını validate et
            var tableName = ValidateTableName(config.TableName);
            
            var query = $"SELECT {columns} FROM {tableName}";

            // WHERE parametrik olmalı (örn: "Status = @Status AND Date > @StartDate")
            if (!string.IsNullOrWhiteSpace(config.WhereClause))
            {
                // WHERE clause'da tehlikeli karakterleri kontrol et
                ValidateWhereClause(config.WhereClause);
                query += $" WHERE {config.WhereClause}";
            }

            return query;
        }

        private static string ValidateColumnName(string columnName)
        {
            // Sadece alfanumerik, alt çizgi ve nokta (schema.table için) karakterlerine izin ver
            if (!System.Text.RegularExpressions.Regex.IsMatch(columnName, @"^[\w\.\[\]]+$"))
                throw new InvalidOperationException($"Geçersiz kolon adı: {columnName}");
            
            return columnName;
        }

        private static string ValidateTableName(string tableName)
        {
            // Sadece alfanumerik, alt çizgi, nokta ve köşeli parantez karakterlerine izin ver
            if (!System.Text.RegularExpressions.Regex.IsMatch(tableName, @"^[\w\.\[\]]+$"))
                throw new InvalidOperationException($"Geçersiz tablo adı: {tableName}");
            
            return tableName;
        }

        private static void ValidateWhereClause(string whereClause)
        {
            // Tehlikeli SQL komutlarını kontrol et
            var dangerousKeywords = new[] { "DROP", "DELETE", "TRUNCATE", "ALTER", "CREATE", "EXEC", "EXECUTE", "--", "/*", "xp_" };
            
            foreach (var keyword in dangerousKeywords)
            {
                if (whereClause.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"WHERE clause'da izin verilmeyen anahtar kelime: {keyword}");
            }
        }

        private static string BuildConnectionString(string baseConnectionString, int connectionTimeout)
        {
            var builder = new SqlConnectionStringBuilder(baseConnectionString)
            {
                ConnectTimeout = connectionTimeout,
                // Deadlock prevention için optimal ayarlar
                Pooling = true,
                MinPoolSize = 0,
                MaxPoolSize = 100,
                MultipleActiveResultSets = false // MARS kapalı (deadlock riski azalır)
            };
            
            return builder.ConnectionString;
        }
    }
}
