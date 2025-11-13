using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace JobScheduler.Models.Export
{
    /// <summary>
    /// DTC (Data Transfer Configuration) - Export işlemi metadata bilgileri
    /// </summary>
    public class ExportDTC
    {
        public string TableName { get; set; } 
        public string DatabaseName { get; set; } 
        public string Environment { get; set; } 
        public string ExportFormat { get; set; } 
        public DateTime ExportStartTime { get; set; }
        public DateTime ExportEndTime { get; set; }
        public int TotalRecords { get; set; }
        public int ProcessedRecords { get; set; }
        public int ExportFailedRecords { get; set; }
        public int ChunkCount { get; set; }
        public List<ExportFileHashInfo> Files { get; set; } = new();
        public string? WhereClause { get; set; }
        public List<string>? ExportedColumns { get; set; }

        [JsonIgnore]
        public TimeSpan Duration => ExportEndTime - ExportStartTime;

        public double SuccessRate => TotalRecords == 0 ? 0 :
            (double)ProcessedRecords / TotalRecords * 100;

        public string Summary => $"{TableName} için export tamamlandı: " +
            $"{ProcessedRecords}/{TotalRecords} kayıt işlendi " +
            $"(%{SuccessRate:F2} başarı oranı) {ChunkCount} parçada. " +
            $"Süre: {Duration.TotalMinutes:F1} dakika";

        public int ChunkSize { get; set; }
        public bool EnableEncryption { get; set; }
        public bool HasPassword { get; set; }
        public string CompressionLevel { get; set; } = "Best";
    }
}
