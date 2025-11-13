using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace JobScheduler.Models.Configuration
{
    public class ExportJobConfiguration
    {
        public string JobName { get; set; } 
        public string? DatabaseKey { get; set; } //DB export için
        public string? TableName { get; set; } //DB export için
        public string? Source { get; set; } //FILE export/import için kaynak dizin
        public string CronExpression { get; set; } 
        public string RunMode { get; set; } 
        public string ExportPath { get; set; } 
        public string Environment { get; set; } 
        public bool IsActive { get; set; } 
        
        // Format ayarları
        public string ExportFormat { get; set; } = "JSON"; // JSON, CSV, FILE
        public string? FileSourcePath { get; set; } // FILE export için: Export edilecek dosyaların bulunduğu kaynak dizin (örn: "C:\\SourceFiles")
        
        // Compression & Encryption
        public string CompressionLevel { get; set; } = "Best";
        public string ZipPassword { get; set; } 
        public bool EnableEncryption { get; set; }
        public int ChunkSize { get; set; } = 1000;
        
        // SQL Query
        public string? WhereClause { get; set; } // Opsiyonel SQL WHERE koşulu (parametrik format: "Status = @Status AND Date > @StartDate")
        public Dictionary<string, object>? WhereParameters { get; set; } // WHERE parametreleri (örn: {"Status": "Active", "StartDate": "2024-01-01"})
        public List<string>? ColumnNames { get; set; } // Opsiyonel: sadece belirli kolonlar
        
        // Performance & Timeout Settings
        public int QueryTimeoutSeconds { get; set; } = 600; // SQL query timeout (varsayılan: 10 dakika)
        public int ConnectionTimeoutSeconds { get; set; } = 30; // SQL connection timeout (varsayılan: 30 saniye)
    }
}
