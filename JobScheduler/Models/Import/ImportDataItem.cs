using System;
using System.Collections.Generic;
using JobScheduler.Models.Export;

namespace JobScheduler.Models.Import
{
    public class ImportDataItem
    {
        public string DTCFilePath { get; set; } = string.Empty;
        public ExportDTC DTC { get; set; } = null!;
        public List<string> DataFiles { get; set; } = new();
        public bool IsComplete { get; set; }
        public bool IsValid { get; set; }
        public string? ValidationError { get; set; }
    }
}
