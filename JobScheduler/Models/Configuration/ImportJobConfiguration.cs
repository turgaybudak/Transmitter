using System;
using System.Collections.Generic;

namespace JobScheduler.Models.Configuration
{
    public class ImportJobConfiguration
    {
        public string JobName { get; set; } = string.Empty;

        public string? FromTable { get; set; } //DB import için
        public string? Source { get; set; } //FILE export/import için kaynak dizin
        
        /// <summary>
        /// Primary key kolonları - MERGE işlemi için kullanılır
        /// </summary>
        public List<string> PrimaryKeyColumns { get; set; } = new();

        public List<ImportTarget> Targets { get; set; } = new();
        
        public string ImportPath { get; set; } = string.Empty;
        public string CronExpression { get; set; } = string.Empty;
        public string RunMode { get; set; } = "Serial";
        public bool IsActive { get; set; } = true;
        
        /// <summary>
        /// .dtc dosyası oluşturulduktan sonra kaç dakika içinde tamamlanmalı
        /// </summary>
        public int TimeoutMinutes { get; set; } = 60;
        public bool ValidateHashes { get; set; } = true;
        public string? ArchivePath { get; set; }
        

        public int BatchSize { get; set; } = 1000;
        
        
        public string? ZipPassword { get; set; }
        public string? FileTargetPath { get; set; }
        
        // Performance & Deadlock Prevention
        public int QueryTimeoutSeconds { get; set; } = 600; // SQL query timeout (varsayılan: 10 dakika)
        public int ConnectionTimeoutSeconds { get; set; } = 30; // SQL connection timeout (varsayılan: 30 saniye)
        public bool EnableDeleteOnMerge { get; set; } = false; // MERGE DELETE operasyonunu aktifleştir (deadlock riski!)
        public string TransactionIsolationLevel { get; set; } = "ReadCommitted"; // ReadCommitted, ReadUncommitted, RepeatableRead, Serializable, Snapshot
    }
}
