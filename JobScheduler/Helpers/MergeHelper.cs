using System.Data;
using Microsoft.Data.SqlClient;

namespace JobScheduler.Helpers;


public static class MergeHelper
{

    public static async Task<List<string>> GetTableColumnsAsync(
        string tableName,
        SqlConnection connection,
        SqlTransaction? transaction,
        CancellationToken cancellationToken)
    {
        var query = @"
            SELECT COLUMN_NAME 
            FROM INFORMATION_SCHEMA.COLUMNS 
            WHERE TABLE_NAME = @TableName
            ORDER BY ORDINAL_POSITION";

        var columns = new List<string>();

        await using var cmd = new SqlCommand(query, connection, transaction);
        cmd.Parameters.AddWithValue("@TableName", tableName);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }

    public static async Task<Dictionary<string, ColumnInfo>> GetTableColumnDetailsAsync(
        string tableName,
        SqlConnection connection,
        SqlTransaction? transaction,
        CancellationToken cancellationToken)
    {
        var query = @"
            SELECT 
                c.COLUMN_NAME,
                c.DATA_TYPE,
                c.CHARACTER_MAXIMUM_LENGTH,
                c.NUMERIC_PRECISION,
                c.NUMERIC_SCALE,
                c.IS_NULLABLE
            FROM INFORMATION_SCHEMA.COLUMNS c
            WHERE c.TABLE_NAME = @TableName
            ORDER BY c.ORDINAL_POSITION";

        var columns = new Dictionary<string, ColumnInfo>(StringComparer.OrdinalIgnoreCase);

        await using var cmd = new SqlCommand(query, connection, transaction);
        cmd.Parameters.AddWithValue("@TableName", tableName);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var columnName = reader.GetString(0);
            var columnInfo = new ColumnInfo
            {
                ColumnName = columnName,
                DataType = reader.GetString(1),
                MaxLength = reader.IsDBNull(2) ? null : reader.GetInt32(2),
                Precision = reader.IsDBNull(3) ? null : reader.GetByte(3),
                Scale = reader.IsDBNull(4) ? null : reader.GetInt32(4),
                IsNullable = reader.GetString(5) == "YES"
            };
            columns[columnName] = columnInfo;
        }

        return columns;
    }

    public static async Task<string> GenerateCreateTempTableSqlAsync(
        string tempTableName,
        string targetTableName,
        List<string> columnsToInclude,
        SqlConnection connection,
        SqlTransaction? transaction,
        CancellationToken cancellationToken)
    {
        var allColumns = await GetTableColumnDetailsAsync(targetTableName, connection, transaction, cancellationToken);
        
        var columnDefinitions = new List<string>();
        
        foreach (var kvp in allColumns)
        {
            // Sadece istenen kolonları ekle
            if (columnsToInclude.Contains(kvp.Key, StringComparer.OrdinalIgnoreCase))
            {
                columnDefinitions.Add(kvp.Value.GetSqlDefinition());
            }
        }

        if (!columnDefinitions.Any())
            throw new InvalidOperationException($"Temp table için hiç kolon bulunamadı: {targetTableName}");

        return $"CREATE TABLE {tempTableName} (\n    {string.Join(",\n    ", columnDefinitions)}\n)";
    }

    public static System.Data.DataTable CreateDataTableFromRecords(
        List<Dictionary<string, object>> records, 
        List<string> headers)
    {
        var dataTable = new System.Data.DataTable();

        // Kolonları STRING olarak ekle - temp table zaten doğru tipte oluşturuldu
        foreach (var header in headers)
        {
            dataTable.Columns.Add(header, typeof(string));
        }

        // Kayıtları ekle - her şey string olarak gelir
        foreach (var record in records)
        {
            var row = dataTable.NewRow();
            foreach (var header in headers)
            {
                if (record.TryGetValue(header, out var value))
                {
                    var stringValue = value?.ToString();

                    // Boş string'leri DBNull olarak kaydet
                    row[header] = string.IsNullOrWhiteSpace(stringValue) 
                        ? DBNull.Value 
                        : stringValue;
                }
                else
                {
                    row[header] = DBNull.Value;
                }
            }
            dataTable.Rows.Add(row);
        }

        return dataTable;
    }

    public class ColumnInfo
    {
        public string ColumnName { get; set; } = string.Empty;
        public string DataType { get; set; } = string.Empty;
        public int? MaxLength { get; set; }
        public byte? Precision { get; set; }
        public int? Scale { get; set; }
        public bool IsNullable { get; set; }

        public string GetSqlDefinition()
        {
            var dataTypeUpper = DataType.ToUpper();
            var columnDef = $"[{ColumnName}] {dataTypeUpper}";

            var typesWithLength = new[] { "CHAR", "VARCHAR", "NCHAR", "NVARCHAR", "BINARY", "VARBINARY" };
            var typesWithPrecision = new[] { "DECIMAL", "NUMERIC" };

            if (typesWithLength.Contains(dataTypeUpper))
            {
                if (MaxLength.HasValue && MaxLength.Value > 0)
                {
                    columnDef += MaxLength.Value == -1 ? "(MAX)" : $"({MaxLength.Value})";
                }
            }
            else if (typesWithPrecision.Contains(dataTypeUpper))
            {
                if (Precision.HasValue && Precision.Value > 0)
                {
                    columnDef += Scale.HasValue && Scale.Value > 0 
                        ? $"({Precision.Value},{Scale.Value})" 
                        : $"({Precision.Value})";
                }
            }

            columnDef += IsNullable ? " NULL" : " NOT NULL";
            return columnDef;
        }
    }

    public static async Task<List<string>> GetPrimaryKeyColumnsAsync(
        string tableName,
        SqlConnection connection,
        SqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        var query = @"
            SELECT COLUMN_NAME
            FROM INFORMATION_SCHEMA.KEY_COLUMN_USAGE
            WHERE OBJECTPROPERTY(OBJECT_ID(CONSTRAINT_SCHEMA + '.' + CONSTRAINT_NAME), 'IsPrimaryKey') = 1
            AND TABLE_NAME = @TableName
            ORDER BY ORDINAL_POSITION";

        var primaryKeys = new List<string>();

        await using var cmd = new SqlCommand(query, connection, transaction);
        cmd.Parameters.AddWithValue("@TableName", tableName);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            primaryKeys.Add(reader.GetString(0));
        }

        return primaryKeys;
    }

    /// Tablonun kolon tiplerini veritabanından alır (DATETIME kolonları tespit etmek için)
    public static async Task<Dictionary<string, string>> GetColumnTypesAsync(
        string tableName,
        SqlConnection connection,
        SqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        var query = @"
            SELECT COLUMN_NAME, DATA_TYPE
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_NAME = @TableName";

        var columnTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        await using var cmd = new SqlCommand(query, connection, transaction);
        cmd.Parameters.AddWithValue("@TableName", tableName);

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var columnName = reader.GetString(0);
            var dataType = reader.GetString(1);
            columnTypes[columnName] = dataType;
        }

        return columnTypes;
    }

    /// Kolon tipine göre hash hesaplama için SQL expression oluşturur
    public static string GenerateHashExpression(string columnName, string tableAlias, Dictionary<string, string> columnTypes)
    {
        // Kolon tipini kontrol et
        if (columnTypes.TryGetValue(columnName, out var dataType) && 
            (dataType == "datetime" || dataType == "datetime2" || dataType == "date" || dataType == "smalldatetime"))
        {
            // DateTime kolonsa ISO 8601 format kullan (24 saat, style 126)
            return $"ISNULL(CONVERT(NVARCHAR(MAX), {tableAlias}.[{columnName}], 126), '')";
        }
        else
        {
            // DateTime değilse normal CAST
            return $"ISNULL(CAST({tableAlias}.[{columnName}] AS NVARCHAR(MAX)), '')";
        }
    }

    /// Hash tabanlı MERGE SQL sorgusu oluşturur
    public static string GenerateMergeSqlWithHash(
        string targetTable, 
        string sourceTable, 
        List<string> allColumns, 
        List<string> primaryKeyColumns, 
        Dictionary<string, string> columnTypes,
        bool enableDelete = false,
        string isolationLevel = "ReadCommitted")
    {
        // ON koşulu: t.Col1 = s.Col1 AND t.Col2 = s.Col2 (PK kolonları)
        var onCondition = string.Join(" AND ", primaryKeyColumns.Select(pk => $"t.[{pk}] = s.[{pk}]"));

        // Hash hesaplama: SADECE PK DIŞI kolonlar (alfabetik sırada!)
        var nonPkColumns = allColumns.Except(primaryKeyColumns, StringComparer.OrdinalIgnoreCase).ToList();
        var sortedNonPkColumns = nonPkColumns.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();
        
        // UPDATE SET: Col1 = s.Col1, Col2 = s.Col2 (PK hariç)
        var updateColumns = nonPkColumns;
        
        // Hash hesaplama stratejisi:
        // Eğer PK dışı kolon yoksa (tüm kolonlar PK), hash kontrolü yapma
        string matchedCondition;
        if (sortedNonPkColumns.Any())
        {
            // PK dışı kolonların hash'ini al ve karşılaştır
            // DateTime kolonlar için CONVERT style 126 kullan (ISO 8601: yyyy-MM-ddTHH:mm:ss, 24 saat format)
            var targetHashParts = string.Join(" + '|' + ", 
                sortedNonPkColumns.Select(c => GenerateHashExpression(c, "t", columnTypes)));
            
            var sourceHashParts = string.Join(" + '|' + ", 
                sortedNonPkColumns.Select(c => GenerateHashExpression(c, "s", columnTypes)));
            
            matchedCondition = $"HASHBYTES('SHA2_256', {targetHashParts}) <> HASHBYTES('SHA2_256', {sourceHashParts})";
        }
        else
        {
            // Tüm kolonlar PK ise, asla UPDATE yapma (sadece INSERT/DELETE)
            matchedCondition = "1 = 0"; // Her zaman false
        }
        
        // UPDATE SET boşsa (tüm kolonlar PK) dummy update
        string updateSet = updateColumns.Any() 
            ? string.Join(", ", updateColumns.Select(col => $"t.[{col}] = s.[{col}]"))
            : "t.[" + allColumns.First() + "] = t.[" + allColumns.First() + "]"; // Dummy update

        // INSERT kolonları ve değerleri
        var insertColumns = string.Join(", ", allColumns.Select(col => $"[{col}]"));
        var insertValues = string.Join(", ", allColumns.Select(col => $"s.[{col}]"));

        // DELETE clause (opsiyonel - deadlock riski!)
        var deleteClause = enableDelete 
            ? "WHEN NOT MATCHED BY SOURCE THEN DELETE" 
            : "";

        // Transaction isolation level mapping
        var isolationLevelSql = isolationLevel.ToUpper() switch
        {
            "READUNCOMMITTED" => "READ UNCOMMITTED",
            "READCOMMITTED" => "READ COMMITTED",
            "REPEATABLEREAD" => "REPEATABLE READ",
            "SERIALIZABLE" => "SERIALIZABLE",
            "SNAPSHOT" => "SNAPSHOT",
            _ => "READ COMMITTED"
        };

        return $@"
            -- Transaction isolation level ayarla (deadlock prevention)
            SET TRANSACTION ISOLATION LEVEL {isolationLevelSql};
            
            DECLARE @MergeOutput TABLE (Action NVARCHAR(10));

            -- Table hint ekle: deadlock riskini azaltır
            MERGE [{targetTable}] WITH (ROWLOCK, READPAST) AS t
            USING {sourceTable} AS s
            ON {onCondition}
            WHEN MATCHED AND {matchedCondition} THEN
                UPDATE SET {updateSet}
            WHEN NOT MATCHED BY TARGET THEN
                INSERT ({insertColumns})
                VALUES ({insertValues})
            {deleteClause}
            OUTPUT $action INTO @MergeOutput;

            SELECT 
                ISNULL(SUM(CASE WHEN Action = 'INSERT' THEN 1 ELSE 0 END), 0) AS Inserted,
                ISNULL(SUM(CASE WHEN Action = 'UPDATE' THEN 1 ELSE 0 END), 0) AS Updated,
                ISNULL(SUM(CASE WHEN Action = 'DELETE' THEN 1 ELSE 0 END), 0) AS Deleted
            FROM @MergeOutput;";
    }

    /// DataTable yapısından geçici tablo oluşturma SQL'i oluşturur
    public static string GenerateCreateTempTableFromDataTable(string tempTableName, System.Data.DataTable dataTable)
    {
        var columnDefinitions = new List<string>();
        
        foreach (System.Data.DataColumn column in dataTable.Columns)
        {
            // DataTable'daki tipi SQL tipine çevir
            var sqlType = GetSqlType(column.DataType);
            columnDefinitions.Add($"[{column.ColumnName}] {sqlType}");
        }

        return $"CREATE TABLE {tempTableName} ({string.Join(", ", columnDefinitions)})";
    }

    /// .NET tipini SQL Server tipine çevirir
    public static string GetSqlType(Type dotNetType)
    {
        // String types
        if (dotNetType == typeof(string)) return "NVARCHAR(MAX)";
        if (dotNetType == typeof(char)) return "NCHAR(1)";
        
        // Integer types
        if (dotNetType == typeof(byte)) return "TINYINT";
        if (dotNetType == typeof(sbyte)) return "SMALLINT";
        if (dotNetType == typeof(short)) return "SMALLINT";
        if (dotNetType == typeof(ushort)) return "INT";
        if (dotNetType == typeof(int)) return "INT";
        if (dotNetType == typeof(uint)) return "BIGINT";
        if (dotNetType == typeof(long)) return "BIGINT";
        if (dotNetType == typeof(ulong)) return "DECIMAL(20,0)";
        
        // Decimal types
        if (dotNetType == typeof(decimal)) return "DECIMAL(18,2)";
        if (dotNetType == typeof(float)) return "REAL";
        if (dotNetType == typeof(double)) return "FLOAT";
        
        // Boolean
        if (dotNetType == typeof(bool)) return "BIT";
        
        // Date/Time types
        if (dotNetType == typeof(DateTime)) return "DATETIME2";
        if (dotNetType == typeof(DateTimeOffset)) return "DATETIMEOFFSET";
        if (dotNetType == typeof(TimeSpan)) return "TIME";
        
        // GUID
        if (dotNetType == typeof(Guid)) return "UNIQUEIDENTIFIER";
        
        // Binary types
        if (dotNetType == typeof(byte[])) return "VARBINARY(MAX)";
        
        // Object (generic)
        if (dotNetType == typeof(object)) return "NVARCHAR(MAX)";
        
        // Default fallback
        return "NVARCHAR(MAX)";
    }
}

